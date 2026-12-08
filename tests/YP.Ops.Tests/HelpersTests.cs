using System;
using System.IO;
using System.Reflection;
using Xunit;
using YP.Ops.Helpers;

namespace YP.Ops.Tests
{
    public class HelpersTests
    {
        [Theory]
        [InlineData("app.log", "*.log", true)]
        [InlineData("APP.LOG", "*.log", true)]
        [InlineData("app.txt", "*.log", false)]
        [InlineData("logs/app.log", "logs/*", true)]
        [InlineData("data/2026/report.csv", "*.csv", true)]
        public void GlobMatch_Works(string value, string pattern, bool expected)
        {
            Assert.Equal(expected, PathHelper.GlobMatch(value, pattern));
        }

        [Fact]
        public void Encryption_RoundTrip()
        {
            var root = TempDirectory.Create();
            var plain = Path.Combine(root, "plain.txt");
            var encrypted = Path.Combine(root, "plain.enc");
            var decrypted = Path.Combine(root, "decrypted.txt");
            File.WriteAllText(plain, "hello encryption");

            EncryptionHelper.EncryptFile(plain, encrypted, "secret");
            Assert.NotEqual(File.ReadAllBytes(plain), File.ReadAllBytes(encrypted));

            EncryptionHelper.DecryptFile(encrypted, decrypted, "secret");
            Assert.Equal("hello encryption", File.ReadAllText(decrypted));
        }

        [Theory]
        [InlineData(1, "120fb6cffcf8b32c43e7225256c4f837a86548c92ccc35480805987cb70be17b")]
        [InlineData(2, "ae4d0c95af6b46d32d0adff928f06dd02a303f8ef3c251dfd6e2d85a95474c43")]
        public void Pbkdf2Sha256_Matches_Rfc6070_Vector(int iterations, string expectedHex)
        {
            var method = typeof(EncryptionHelper).GetMethod("Pbkdf2Sha256", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.NotNull(method);

            var password = System.Text.Encoding.UTF8.GetBytes("password");
            var salt = System.Text.Encoding.UTF8.GetBytes("salt");
            var actual = (byte[])method.Invoke(null, new object[] { password, salt, iterations, 32 });
            var actualHex = BitConverter.ToString(actual).Replace("-", string.Empty).ToLowerInvariant();
            Assert.Equal(expectedHex, actualHex);
        }

        [Fact]
        public void Checksum_Detects_Change()
        {
            var root = TempDirectory.Create();
            var file = Path.Combine(root, "data.bin");
            File.WriteAllText(file, "abc");
            var original = ChecksumHelper.ComputeSha256(file);
            File.WriteAllText(file, "abd");
            Assert.False(ChecksumHelper.Verify(file, original));
        }
    }
}
