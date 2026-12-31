// SecureFolder - Crypto.cs
// Password hashing (PBKDF2-SHA256), authenticated encryption (AES-256-CBC + HMAC-SHA256),
// constant-time comparison, and DPAPI helpers.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal static class Crypto
    {
        public const int DefaultIterations = 600000;   // Velora: 4x SecureFolder's 150k (OWASP 2023 figure for PBKDF2-SHA256); ~0.3 s per check
        public const int LegacyIterations = 150000;    // what SecureFolder used: such secrets are re-hashed the next time they are entered
        public const int SaltSize = 16;

        public static byte[] RandomBytes(int count)
        {
            byte[] b = new byte[count];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return b;
        }

        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        private static extern int BCryptOpenAlgorithmProvider(out IntPtr h, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string alg,
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string impl, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")] private static extern int BCryptCloseAlgorithmProvider(IntPtr h, int flags);
        [System.Runtime.InteropServices.DllImport("bcrypt.dll")]
        private static extern int BCryptDeriveKeyPBKDF2(IntPtr h, byte[] pw, int pwLen, byte[] salt, int saltLen, ulong iterations, byte[] key, int keyLen, int flags);
        private static volatile bool nativeFailed;    // read and written from many threads with no lock - must not be cached per-thread

        /// <summary>
        /// Derives 64 bytes: [0..31] = verifier, [32..63] = encryption key material.
        /// Standard PBKDF2-HMAC-SHA256. Computed by Windows' own crypto library (about 10x faster than the .NET one,
        /// with exactly the same result), so every check is quick for you while the iteration count - and with it
        /// the cost of guessing - stays the same.
        /// </summary>
        public static byte[] Derive(string secret, byte[] salt, int iterations)
        {
            byte[] pw = Encoding.UTF8.GetBytes(secret);
            try
            {
                if (!nativeFailed)
                {
                    IntPtr h = IntPtr.Zero;
                    try
                    {
                        if (BCryptOpenAlgorithmProvider(out h, "SHA256", null, 8 /* BCRYPT_ALG_HANDLE_HMAC_FLAG */) == 0)
                        {
                            byte[] key = new byte[64];
                            if (BCryptDeriveKeyPBKDF2(h, pw, pw.Length, salt, salt.Length, (ulong)iterations, key, key.Length, 0) == 0) return key;
                        }
                        nativeFailed = true;
                    }
                    catch { nativeFailed = true; }
                    finally { if (h != IntPtr.Zero) BCryptCloseAlgorithmProvider(h, 0); }
                }
                using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(pw, salt, iterations, HashAlgorithmName.SHA256))
                    return kdf.GetBytes(64);
            }
            finally { Array.Clear(pw, 0, pw.Length); }
        }

        public static byte[] Slice(byte[] src, int offset, int count)
        {
            byte[] r = new byte[count];
            Buffer.BlockCopy(src, offset, r, 0, count);
            return r;
        }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>Normalises a security answer so "  Chennai " and "chennai" match.</summary>
        public static string NormalizeAnswer(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            bool space = false;
            foreach (char c in s.Trim().ToLowerInvariant())
            {
                if (char.IsWhiteSpace(c)) { if (!space) sb.Append(' '); space = true; }
                else { sb.Append(c); space = false; }
            }
            return sb.ToString();
        }

        // ---------- recovery code (Velora): 128 random bits, shown once ----------
        private const string Code32 = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";   // Crockford base32: no I, L, O, U

        /// <summary>A new recovery code: 26 characters (130 bits, 128 of them random) in groups, e.g. 7Q2KD-...</summary>
        public static string NewRecoveryCode()
        {
            byte[] r = RandomBytes(17); r[16] &= 0x03;                       // 128 random bits + 2 zero bits = 26 x 5 bits
            StringBuilder sb = new StringBuilder();
            int bits = 0, acc = 0, n = 0;
            for (int i = 0; i < r.Length && n < 26; i++)
            {
                acc = (acc << 8) | r[i]; bits += 8;
                while (bits >= 5 && n < 26) { bits -= 5; sb.Append(Code32[(acc >> bits) & 31]); n++; if (n % 5 == 0 && n < 26) sb.Append('-'); }
            }
            Array.Clear(r, 0, r.Length);
            return sb.ToString();
        }

        /// <summary>A typed recovery code in its one canonical form: case, spaces and dashes ignored; O->0, I/L->1.</summary>
        public static string NormalizeCode(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c0 in (s ?? "").ToUpperInvariant())
            {
                char c = c0 == 'O' ? '0' : (c0 == 'I' || c0 == 'L') ? '1' : c0;
                if (Code32.IndexOf(c) >= 0) sb.Append(c);
            }
            return sb.ToString();
        }

        public static byte[] SubKeyPublic(byte[] key, byte tag) { return SubKey(key, tag); }

        private static byte[] SubKey(byte[] key, byte tag)
        {
            byte[] buf = new byte[key.Length + 1];
            Buffer.BlockCopy(key, 0, buf, 0, key.Length);
            buf[key.Length] = tag;
            using (SHA256 sha = SHA256.Create()) return sha.ComputeHash(buf);
        }

        /// <summary>Encrypt-then-MAC. Output: IV(16) | ciphertext | HMAC(32).</summary>
        public static byte[] Seal(byte[] plaintext, byte[] keyMaterial)
        {
            byte[] encKey = SubKey(keyMaterial, 1), macKey = SubKey(keyMaterial, 2);
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey; aes.GenerateIV();
                byte[] ct;
                using (ICryptoTransform t = aes.CreateEncryptor()) ct = t.TransformFinalBlock(plaintext, 0, plaintext.Length);
                byte[] body = new byte[16 + ct.Length];
                Buffer.BlockCopy(aes.IV, 0, body, 0, 16);
                Buffer.BlockCopy(ct, 0, body, 16, ct.Length);
                byte[] mac;
                using (HMACSHA256 h = new HMACSHA256(macKey)) mac = h.ComputeHash(body);
                byte[] result = new byte[body.Length + 32];
                Buffer.BlockCopy(body, 0, result, 0, body.Length);
                Buffer.BlockCopy(mac, 0, result, body.Length, 32);
                return result;
            }
        }

        public static byte[] Open(byte[] sealedData, byte[] keyMaterial)
        {
            return OpenWith(sealedData, SubKey(keyMaterial, 1), SubKey(keyMaterial, 2));
        }

        /// <summary>The two working keys of a key (derive once, then <see cref="OpenWith"/> for thousands of records).</summary>
        public static void SubKeys(byte[] keyMaterial, out byte[] encKey, out byte[] macKey)
        {
            encKey = SubKey(keyMaterial, 1); macKey = SubKey(keyMaterial, 2);
        }

        /// <summary>Same as <see cref="Open"/> with the working keys already derived (safe to call from several threads).</summary>
        public static byte[] OpenWith(byte[] sealedData, byte[] encKey, byte[] macKey)
        {
            if (sealedData == null || sealedData.Length < 16 + 16 + 32) throw new CryptographicException("Corrupt data.");
            int bodyLen = sealedData.Length - 32;
            byte[] expected;
            using (HMACSHA256 h = new HMACSHA256(macKey)) expected = h.ComputeHash(sealedData, 0, bodyLen);
            if (!FixedTimeEquals(expected, Slice(sealedData, bodyLen, 32))) throw new CryptographicException("Authentication failed.");
            using (Aes aes = Aes.Create())
            {
                aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey; aes.IV = Slice(sealedData, 0, 16);
                using (ICryptoTransform t = aes.CreateDecryptor()) return t.TransformFinalBlock(sealedData, 16, bodyLen - 16);
            }
        }

        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("SecureFolder.v1.entropy");

        // Machine scope: the SYSTEM helper (and nobody's user profile) owns these files; access is
        // additionally restricted by the folder permissions of C:\ProgramData\SecureFolder and the vault.
        public static byte[] Protect(byte[] data)
        {
            return ProtectedData.Protect(data, DpapiEntropy, DataProtectionScope.LocalMachine);
        }

        public static byte[] Unprotect(byte[] data)
        {
            return ProtectedData.Unprotect(data, DpapiEntropy, DataProtectionScope.LocalMachine);
        }

        private static readonly object writeSync = new object();

        /// <summary>
        /// Writes a file safely (new content first, then swapped in). Retries briefly if something - antivirus, the
        /// indexer - is holding the old file for a moment, so a save never fails just because of timing.
        /// </summary>
        public static void WriteAllBytesAtomic(string path, byte[] data)
        {
            lock (writeSync)
            {
                string tmp = path + ".tmp";
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        // A leftover from an interrupted swap may carry the target's hidden/system attributes, which
                        // makes Windows refuse to overwrite it ("access denied") - clear it first.
                        if (File.Exists(tmp)) { File.SetAttributes(tmp, FileAttributes.Normal); File.Delete(tmp); }
                        File.WriteAllBytes(tmp, data);
                        if (File.Exists(path)) File.Replace(tmp, path, null, true);
                        else File.Move(tmp, path);
                        return;
                    }
                    catch (IOException)
                    {
                        if (attempt >= 20) throw;
                        System.Threading.Thread.Sleep(50 + attempt * 25);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        if (attempt >= 20) throw;
                        System.Threading.Thread.Sleep(50 + attempt * 25);
                    }
                }
            }
        }
    }
}
