using System;
using System.Net.Sockets;

using Boids.Agent;

namespace Boids
{
    public static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            AgentOptions options;
            try
            {
                options = AgentOptions.Parse(args);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine($"Boids: {ex.Message}");
                Console.Error.WriteLine(AgentConstants.Usage);
                return 2;
            }

            Game1 game;
            try
            {
                game = new Game1(options);
            }
            catch (SocketException ex)
            {
                Console.Error.WriteLine($"Boids: cannot listen on 127.0.0.1:{options.Port}: {ex.Message}");
                return 3;
            }

            using (game)
                game.Run();
            return 0;
        }
    }
}
