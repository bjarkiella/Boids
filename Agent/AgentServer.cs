using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Boids.Agent
{
    // The agent-mode socket: TCP on 127.0.0.1 only, one client at a time, one JSON request per line and one reply line each.
    // Its threads only read, parse and write. Valid requests go to the game thread through enqueue, and the client
    // waits for each reply before its next request is read.
    internal sealed class AgentServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Action<AgentCall> _enqueue;
        private readonly ManualResetEventSlim _idle = new(true);
        private TcpClient _client;
        private volatile bool _stopping;

        // Binds the port straight away, so a port in use fails at launch
        internal AgentServer(int port, Action<AgentCall> enqueue)
        {
            _enqueue = enqueue;
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start(AgentConstants.AcceptBacklog);
            new Thread(AcceptLoop) { IsBackground = true, Name = "agent-accept" }.Start();
        }

        private void AcceptLoop()
        {
            while (!_stopping)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception) when (_stopping)
                {
                    return;
                }
                catch (SocketException ex)
                {
                    // Usually one aborted handshake; the pause keeps a lasting failure (no free descriptors) from spinning
                    Console.Error.WriteLine($"Agent socket accept failed: {ex.Message}");
                    Thread.Sleep(AgentConstants.AcceptRetryDelay);
                    continue;
                }

                if (Interlocked.CompareExchange(ref _client, client, null) != null)
                {
                    Refuse(client);
                    continue;
                }
                new Thread(() => Serve(client)) { IsBackground = true, Name = "agent-client" }.Start();
            }
        }

        private static void Refuse(TcpClient client)
        {
            using (client)
            {
                try
                {
                    WriteError(client.GetStream(), "another agent client is connected; one client at a time");
                }
                catch (Exception ex) when (ex is SocketException or System.IO.IOException) { }
            }
        }

        private void Serve(TcpClient client)
        {
            try
            {
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                BoundedLineReader reader = new(stream, AgentConstants.MaxLineBytes);
                // A browser page can POST to 127.0.0.1 and smuggle request lines in its body, after the HTTP request
                // line. A first line that is not a valid request therefore closes the connection before more is read.
                bool first = true;
                while (!_stopping && reader.ReadLine() is { } line)
                {
                    if (line.TooLong)
                    {
                        WriteError(stream, $"request line longer than {AgentConstants.MaxLineBytes} bytes");
                        if (first) return;
                        continue;
                    }
                    if (string.IsNullOrWhiteSpace(line.Text)) continue;

                    AgentRequest request;
                    try
                    {
                        request = AgentProtocol.Parse(line.Text);
                    }
                    catch (AgentProtocolException ex)
                    {
                        WriteError(stream, first ? $"{ex.Message}; closing, as the first line must be a valid request" : ex.Message);
                        if (first) return;
                        continue;
                    }
                    first = false;

                    AgentCall call = new(request);
                    _idle.Reset();
                    try
                    {
                        _enqueue(call);
                        Write(stream, call.Response.GetAwaiter().GetResult());
                    }
                    finally
                    {
                        _idle.Set();
                    }
                }
            }
            catch (Exception ex) when (ex is SocketException or System.IO.IOException or ObjectDisposedException)
            {
                // The client went away; the next one may connect
            }
            finally
            {
                // Free the slot before closing, so a client that reconnects on seeing the close is not refused
                Interlocked.CompareExchange(ref _client, null, client);
                client.Dispose();
            }
        }

        private static void WriteError(NetworkStream stream, string message) =>
            Write(stream, AgentProtocol.Serialize(AgentSession.Error(message)));

        private static void Write(NetworkStream stream, string line)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        // Lets a reply the game thread has already given (to quit, or to the click on Exit) reach the client first
        public void Dispose()
        {
            _stopping = true;
            _listener.Stop();
            _idle.Wait(AgentConstants.FlushGrace);
            Interlocked.Exchange(ref _client, null)?.Dispose();
        }
    }
}
