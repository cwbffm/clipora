using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ClclModerno
{
    // Versioned, authenticated and portable. The header, salt, IV and ciphertext are all covered by the MAC.
    internal static class BackupProtection
    {
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("CLIPORA-LOCK-1\n");
        const int SaltSize = 16, IvSize = 16, TagSize = 32, Iterations = 600000;
        internal const int MaxBytes = 40 * 1024 * 1024;
        static int HeaderSize { get { return Magic.Length + SaltSize + IvSize; } }

        internal static bool IsEncrypted(byte[] bytes)
        {
            if (bytes.Length < Magic.Length) return false;
            for (int i = 0; i < Magic.Length; i++)
                if (bytes[i] != Magic[i]) return false;
            return true;
        }

        internal static bool IsEncryptedFile(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new BinaryReader(stream))
                return IsEncrypted(reader.ReadBytes(Magic.Length));
        }

        internal static byte[] Encrypt(byte[] plain, string password)
        {
            if (string.IsNullOrEmpty(password)) throw new ArgumentException("A senha não pode ser vazia.", "password");
            if (plain.Length > MaxBytes - HeaderSize - TagSize - 16) throw new InvalidDataException("Backup muito grande.");
            var salt = new byte[SaltSize];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
            using (var aes = Aes.Create())
            using (var kdf = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256))
            {
                aes.Key = kdf.GetBytes(32);
                aes.GenerateIV();
                using (var encryptor = aes.CreateEncryptor())
                using (var mac = new HMACSHA256(kdf.GetBytes(32)))
                {
                    var encrypted = encryptor.TransformFinalBlock(plain, 0, plain.Length);
                    var result = new byte[HeaderSize + encrypted.Length + TagSize];
                    Buffer.BlockCopy(Magic, 0, result, 0, Magic.Length);
                    Buffer.BlockCopy(salt, 0, result, Magic.Length, SaltSize);
                    Buffer.BlockCopy(aes.IV, 0, result, Magic.Length + SaltSize, IvSize);
                    Buffer.BlockCopy(encrypted, 0, result, HeaderSize, encrypted.Length);
                    Buffer.BlockCopy(mac.ComputeHash(result, 0, result.Length - TagSize), 0, result, result.Length - TagSize, TagSize);
                    return result;
                }
            }
        }

        internal static byte[] Decrypt(byte[] data, string password)
        {
            int payload = data.Length - HeaderSize - TagSize;
            if (!IsEncrypted(data) || payload <= 0 || payload % 16 != 0 || data.Length > MaxBytes || string.IsNullOrEmpty(password))
                throw new InvalidDataException(I18n.T("Senha incorreta ou backup danificado."));
            var salt = new byte[SaltSize];
            var iv = new byte[IvSize];
            Buffer.BlockCopy(data, Magic.Length, salt, 0, SaltSize);
            Buffer.BlockCopy(data, Magic.Length + SaltSize, iv, 0, IvSize);
            using (var aes = Aes.Create())
            using (var kdf = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256))
            {
                aes.Key = kdf.GetBytes(32);
                aes.IV = iv;
                using (var mac = new HMACSHA256(kdf.GetBytes(32)))
                {
                    var expected = mac.ComputeHash(data, 0, data.Length - TagSize);
                    int diff = 0;
                    for (int i = 0; i < TagSize; i++) diff |= expected[i] ^ data[data.Length - TagSize + i];
                    if (diff != 0) throw new InvalidDataException(I18n.T("Senha incorreta ou backup danificado."));
                }
                using (var decryptor = aes.CreateDecryptor())
                    return decryptor.TransformFinalBlock(data, HeaderSize, payload);
            }
        }
    }
}
