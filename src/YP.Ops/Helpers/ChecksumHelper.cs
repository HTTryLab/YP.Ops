using System;
using System.IO;
using System.Security.Cryptography;

namespace YP.Ops.Helpers
{
    /// <summary>制品校验和工具。</summary>
    public static class ChecksumHelper
    {
        public static string ComputeSha256(string filePath)
        {
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(stream);
                return BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant();
            }
        }

        public static bool Verify(string filePath, string expected)
        {
            if (string.IsNullOrEmpty(expected)) return true;
            if (!File.Exists(filePath)) return false;
            return string.Equals(ComputeSha256(filePath), expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
