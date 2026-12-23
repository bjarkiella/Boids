using System;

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
                Console.Error.WriteLine(AgentOptions.Usage);
                return 2;
            }

            using var game = new Game1(options);
            game.Run();
            return 0;
        }
    }
}
