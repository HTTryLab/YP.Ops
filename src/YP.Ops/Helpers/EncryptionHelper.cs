using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace YP.Ops.Helpers
{
    /// <summary>
    /// 轻量对称加密：AES-256-CBC + PBKDF2(SHA256, 10000)，格式 YPOPS1|salt(16)|iv(16)|cipher。
    /// 口令由调用方提供，本库不负责密钥托管。
    /// </summary>
    public static class EncryptionHelper
    {
        private static readonly byte[] Header = Encoding.ASCII.GetBytes("YPOPS1");
        private const int SaltSize = 16;
        private const int Iterations = 10000;

        public static void EncryptFile(string source, string destination, string password)
        {
            if (string.IsNullOrEmpty(password)) throw new ArgumentException("加密口令不能为空", nameof(password));

            using (var aes = Aes.Create())
            {
                aes.KeySize = 256;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.GenerateIV();

                var salt = new byte[SaltSize];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
                aes.Key = DeriveKey(password, salt);

                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    output.Write(Header, 0, Header.Length);
                    output.Write(salt, 0, salt.Length);
                    output.Write(aes.IV, 0, aes.IV.Length);
                    using (var encryptor = aes.CreateEncryptor())
                    using (var crypto = new CryptoStream(output, encryptor, CryptoStreamMode.Write))
                    {
                        input.CopyTo(crypto);
                    }
                }
            }
        }

        public static void DecryptFile(string source, string destination, string password)
        {
            if (string.IsNullOrEmpty(password)) throw new ArgumentException("解密口令不能为空", nameof(password));

            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var header = new byte[Header.Length];
                if (input.Read(header, 0, header.Length) != header.Length || !BytesEqual(header, Header))
                {
                    throw new InvalidDataException("制品不是 YP.Ops 加密格式");
                }

                var salt = new byte[SaltSize];
                ReadExactly(input, salt);
                using (var aes = Aes.Create())
                {
                    var iv = new byte[aes.BlockSize / 8];
                    ReadExactly(input, iv);
                    aes.KeySize = 256;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.IV = iv;
                    aes.Key = DeriveKey(password, salt);

                    using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var decryptor = aes.CreateDecryptor())
                    using (var crypto = new CryptoStream(input, decryptor, CryptoStreamMode.Read))
                    {
                        crypto.CopyTo(output);
                    }
                }
            }
        }

        private static byte[] DeriveKey(string password, byte[] salt)
        {
            // 所有目标框架使用同一份 PBKDF2-HMAC-SHA256 实现，保证制品跨运行时可解密。
            return Pbkdf2Sha256(Encoding.UTF8.GetBytes(password), salt, Iterations, 32);
        }

        private static byte[] Pbkdf2Sha256(byte[] password, byte[] salt, int iterations, int length)
        {
            const int hashLength = 32;
            var blockCount = (length + hashLength - 1) / hashLength;
            var output = new byte[blockCount * hashLength];
            var saltBlock = new byte[salt.Length + 4];
            Array.Copy(salt, saltBlock, salt.Length);

            using (var hmac = new HMACSHA256(password))
            {
                for (var block = 1; block <= blockCount; block++)
                {
                    saltBlock[salt.Length] = (byte)(block >> 24);
                    saltBlock[salt.Length + 1] = (byte)(block >> 16);
                    saltBlock[salt.Length + 2] = (byte)(block >> 8);
                    saltBlock[salt.Length + 3] = (byte)block;

                    var u = hmac.ComputeHash(saltBlock);
                    var t = new byte[hashLength];
                    Array.Copy(u, t, hashLength);

                    for (var i = 1; i < iterations; i++)
                    {
                        u = hmac.ComputeHash(u);
                        for (var j = 0; j < hashLength; j++) t[j] ^= u[j];
                    }

                    Array.Copy(t, 0, output, (block - 1) * hashLength, hashLength);
                }
            }

            if (length == output.Length) return output;
            var trimmed = new byte[length];
            Array.Copy(output, trimmed, length);
            return trimmed;
        }

        private static void ReadExactly(Stream stream, byte[] buffer)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var read = stream.Read(buffer, offset, buffer.Length - offset);
                if (read == 0) throw new EndOfStreamException("加密制品已损坏");
                offset += read;
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }
}
