using System;
using System.IO;

namespace YP.Ops.Tests
{
    public static class TempDirectory
    {
        public static string Create()
        {
            var path = Path.Combine(Path.GetTempPath(), "ypops-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
