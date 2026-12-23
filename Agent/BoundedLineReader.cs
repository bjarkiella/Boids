using System.IO;
using System.Text;

namespace Boids.Agent
{
    internal readonly record struct RequestLine(string Text, bool TooLong);

    // Reads newline-delimited UTF-8 lines and never buffers more than maxBytes of one line.
    // A longer line comes back as TooLong once its newline arrives; the bytes in between are dropped.
    internal sealed class BoundedLineReader(Stream stream, int maxBytes)
    {
        private readonly byte[] _chunk = new byte[AgentConstants.ReadChunkBytes];
        private readonly MemoryStream _line = new();
        private int _chunkLength;
        private int _chunkPosition;

        // Null at end of stream. A trailing \r is stripped; a last line without a newline is dropped.
        internal RequestLine? ReadLine()
        {
            bool tooLong = false;
            _line.SetLength(0);
            while (true)
            {
                if (_chunkPosition == _chunkLength)
                {
                    _chunkLength = stream.Read(_chunk, 0, _chunk.Length);
                    _chunkPosition = 0;
                    if (_chunkLength == 0) return null;
                }

                int start = _chunkPosition;
                int newline = System.Array.IndexOf(_chunk, (byte)'\n', start, _chunkLength - start);
                int end = newline < 0 ? _chunkLength : newline;
                _chunkPosition = newline < 0 ? _chunkLength : newline + 1;

                if (!tooLong)
                {
                    if (_line.Length + (end - start) > maxBytes)
                    {
                        tooLong = true;
                        _line.SetLength(0);
                    }
                    else
                    {
                        _line.Write(_chunk, start, end - start);
                    }
                }

                if (newline < 0) continue;
                if (tooLong) return new RequestLine(null, true);

                int length = (int)_line.Length;
                byte[] buffer = _line.GetBuffer();
                if (length > 0 && buffer[length - 1] == (byte)'\r') length--;
                return new RequestLine(Encoding.UTF8.GetString(buffer, 0, length), false);
            }
        }
    }
}
