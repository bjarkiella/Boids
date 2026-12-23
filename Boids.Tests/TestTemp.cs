using System;
using System.IO;

namespace Boids.Tests
{
    // Fresh directories under one temp root, which each test run empties first, so runs never pile up files
    internal static class TestTemp
    {
        private static readonly Lazy<string> _root = new(() =>
        {
            string root = Path.Combine(Path.GetTempPath(), "boids-tests");
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            return Directory.CreateDirectory(root).FullName;
        });

        internal static string Root => _root.Value;

        internal static string NewDir() => Directory.CreateDirectory(Path.Combine(Root, Guid.NewGuid().ToString("N"))).FullName;
    }
}
