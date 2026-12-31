// SecureFolder - Vault.Crypto.cs
// Part of class Vault (split from Vault.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class Vault
    {
        // ---------- encryption (AES-256-CBC + HMAC-SHA256, encrypt-then-MAC, per-file random IV) ----------
        private static bool IsEncrypted(string path)
        {
            try
            {
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (f.Length < Magic.Length + 16 + 32) return false;
                    byte[] h = new byte[Magic.Length];
                    f.Read(h, 0, h.Length);
                    bool one = true;
                    for (int i = 0; i < h.Length; i++) if (h[i] != Magic[i]) { one = false; break; }
                    if (one) return true;
                    return SameBytes(h, Magic2) && f.Length >= V2Head + 32 + 16 + 32;       // 6.1 (Phase F): the newer format counts as encrypted too
                }
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { throw; }          // a real I/O problem (locked, in use): never guessed at as "not encrypted" - the caller decides
            catch { return false; }
        }

        private sealed class MacTee : Stream
        {
            private readonly Stream inner; private readonly HashAlgorithmTee mac;
            public MacTee(Stream inner, HashAlgorithmTee mac) { this.inner = inner; this.mac = mac; }
            public override void Write(byte[] b, int o, int n) { mac.Add(b, o, n); inner.Write(b, o, n); }
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { inner.Flush(); }
            public override int Read(byte[] b, int o, int n) { throw new NotSupportedException(); }
            public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
        }

        private sealed class HashAlgorithmTee
        {
            private readonly System.Security.Cryptography.HMACSHA256 h;
            public HashAlgorithmTee(byte[] key) { h = new System.Security.Cryptography.HMACSHA256(key); }
            public void Add(byte[] b, int o, int n) { h.TransformBlock(b, o, n, null, 0); }
            public byte[] Finish() { h.TransformFinalBlock(new byte[0], 0, 0); byte[] r = h.Hash; h.Dispose(); return r; }
        }

        private static void Keys(byte[] dek, out byte[] enc, out byte[] mac)
        {
            enc = Crypto.SubKeyPublic(dek, 1); mac = Crypto.SubKeyPublic(dek, 2);
        }

        private static void Replace(string tmp, string path, FileInfo original)
        {
            FileAttributes attrs = original.Attributes;
            DateTime c = original.CreationTimeUtc, w = original.LastWriteTimeUtc, a = original.LastAccessTimeUtc;
            if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
            File.Replace(tmp, path, null, true);
            File.SetCreationTimeUtc(path, c); File.SetLastWriteTimeUtc(path, w); File.SetLastAccessTimeUtc(path, a);
            File.SetAttributes(path, attrs);
        }

        private static void EncryptFile(string path, byte[] dek)
        {
            FileInfo fi = new FileInfo(path);
            string tmp = path + ".sfenc-tmp";
            byte[] enc, macKey; Keys(dek, out enc, out macKey);
            HashAlgorithmTee mac = new HashAlgorithmTee(macKey);
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (System.Security.Cryptography.Aes aes = System.Security.Cryptography.Aes.Create())
            {
                aes.KeySize = 256; aes.Mode = System.Security.Cryptography.CipherMode.CBC; aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
                aes.Key = enc; aes.GenerateIV();
                output.Write(Magic, 0, Magic.Length); mac.Add(Magic, 0, Magic.Length);
                output.Write(aes.IV, 0, 16); mac.Add(aes.IV, 0, 16);
                MacTee tee = new MacTee(output, mac);
                using (System.Security.Cryptography.CryptoStream cs = new System.Security.Cryptography.CryptoStream(tee, aes.CreateEncryptor(), System.Security.Cryptography.CryptoStreamMode.Write))
                {
                    input.CopyTo(cs, 1 << 16);
                    cs.FlushFinalBlock();
                    byte[] tag = mac.Finish();
                    output.Write(tag, 0, tag.Length);
                    output.Flush(true);
                }
            }
            Replace(tmp, path, fi);
        }

        /// <summary>True when the file's authentication tag checks out with this key (reads only, changes nothing).</summary>
        private static bool KeyMatches(string path, byte[] dek)
        {
            if (FormatOf(path) == 2) return KeyMatches2(path, dek);       // 6.1 (Phase F)
            try
            {
                byte[] enc, macKey; Keys(dek, out enc, out macKey);
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (System.Security.Cryptography.HMACSHA256 h = new System.Security.Cryptography.HMACSHA256(macKey))
                {
                    byte[] buf = new byte[1 << 16], tag = new byte[32];
                    long left = f.Length - 32;
                    while (left > 0) { int n = f.Read(buf, 0, (int)Math.Min(buf.Length, left)); if (n <= 0) return false; h.TransformBlock(buf, 0, n, null, 0); left -= n; }
                    h.TransformFinalBlock(new byte[0], 0, 0);
                    if (f.Read(tag, 0, 32) != 32) return false;
                    return Crypto.FixedTimeEquals(h.Hash, tag);
                }
            }
            catch { return false; }
        }

        private static void DecryptFile(string path, byte[] dek)
        {
            if (FormatOf(path) == 2) { DecryptFile2(path, dek); return; }   // 6.1 (Phase F): the newer format is verified piece by piece
            FileInfo fi = new FileInfo(path);
            string tmp = path + ".sfenc-tmp";
            byte[] enc, macKey; Keys(dek, out enc, out macKey);
            long len = fi.Length;
            byte[] iv = new byte[16], tag = new byte[32];
            // Pass 1: verify the tag over everything except the tag (any tampering or wrong key -> refuse).
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (System.Security.Cryptography.HMACSHA256 h = new System.Security.Cryptography.HMACSHA256(macKey))
            {
                byte[] buf = new byte[1 << 16];
                long left = len - 32;
                while (left > 0)
                {
                    int n = f.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (n <= 0) throw new IOException("Truncated encrypted file.");
                    h.TransformBlock(buf, 0, n, null, 0); left -= n;
                }
                h.TransformFinalBlock(new byte[0], 0, 0);
                f.Read(tag, 0, 32);
                if (!Crypto.FixedTimeEquals(h.Hash, tag)) throw new System.Security.Cryptography.CryptographicException("The encrypted file " + path + " was changed or the key is wrong.");
                f.Position = Magic.Length; f.Read(iv, 0, 16);
            }
            // Pass 2: decrypt.
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (System.Security.Cryptography.Aes aes = System.Security.Cryptography.Aes.Create())
            {
                aes.KeySize = 256; aes.Mode = System.Security.Cryptography.CipherMode.CBC; aes.Padding = System.Security.Cryptography.PaddingMode.PKCS7;
                aes.Key = enc; aes.IV = iv;
                input.Position = Magic.Length + 16;
                using (System.Security.Cryptography.CryptoStream cs = new System.Security.Cryptography.CryptoStream(output, aes.CreateDecryptor(), System.Security.Cryptography.CryptoStreamMode.Write))
                {
                    byte[] buf = new byte[1 << 16];
                    long left = len - 32 - Magic.Length - 16;
                    while (left > 0)
                    {
                        int n = input.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (n <= 0) break;
                        cs.Write(buf, 0, n); left -= n;
                    }
                    cs.FlushFinalBlock();
                }
            }
            Replace(tmp, path, fi);
        }

        /// <summary>Decrypts every encrypted file inside the vault. Throws if some are encrypted and there is no key.</summary>
        private void Decrypt(byte[] dek)
        {
            List<string> items = Contents();
            // Velora: prove the key on the encrypted files first. A wrong key used to mark EVERY file "damaged" and put the
            // still-encrypted copies back in the folder; now it is refused before anything is touched (the vault stays as it was).
            if (dek != null)
            {
                int tried = 0; bool anyEncrypted = false, keyOk = false;
                foreach (string p in items)
                {
                    if (tried >= 5) break;
                    try
                    {
                        if ((File.GetAttributes(p) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                        if (p.EndsWith(".damaged", StringComparison.OrdinalIgnoreCase) || !IsEncrypted(p)) continue;
                    }
                    catch { continue; }       // any problem (locked, in use, gone): skip it for this quick sample, try another of the first five
                    anyEncrypted = true; tried++;
                    if (KeyMatches(p, dek)) { keyOk = true; break; }
                }
                if (anyEncrypted && !keyOk) throw new System.Security.Cryptography.CryptographicException("WRONG_KEY: this key does not open this folder's files - nothing was changed.");
            }
            // every file is independent: with the key they are decrypted in parallel (a big encrypted folder opened one file
            // at a time was the slowest way to open it)
            object damagedLock = new object();
            Action<string> one = p =>
            {
                try
                {
                    FileAttributes a = File.GetAttributes(p);
                    if ((a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return;
                    if (p.EndsWith(".sfenc-tmp", StringComparison.OrdinalIgnoreCase)) { File.Delete(p); return; }   // leftover of an interrupted job
                    if (p.EndsWith(".damaged", StringComparison.OrdinalIgnoreCase)) return;                          // already set aside earlier
                }
                catch { return; }
                try
                {
                    if (!IsEncrypted(p)) return;
                    if (dek == null) throw new InvalidOperationException("ENCRYPTED: this folder's files are encrypted - its Open password is needed to restore them.");
                    DecryptFile(p, dek);
                }
                catch (System.Security.Cryptography.CryptographicException)
                {
                    // Damaged or tampered: keep it (still encrypted) under a clear name instead of blocking every other file.
                    try { File.Move(p, p + ".damaged"); } catch (System.Exception dx) { Diag.Note("Vault.Crypto", dx); }
                    lock (damagedLock) Damaged.Add(Path.GetFileName(p));
                }
                catch (IOException ex)
                {
                    // Not damaged or tampered - a disk/file problem (locked, in use, a permission error). The file stays
                    // encrypted exactly as it was (never renamed, never guessed at) so it can simply be tried again later.
                    Diag.Note("Vault.Crypto", ex);
                    lock (damagedLock) Stuck.Add(Path.GetFileName(p));
                }
            };
            if (dek == null) { foreach (string p in items) one(p); return; }          // (looks for encrypted files and refuses: in order, as before)
            System.Threading.Tasks.ParallelOptions po = new System.Threading.Tasks.ParallelOptions();
            po.MaxDegreeOfParallelism = Math.Max(2, Math.Min(6, Environment.ProcessorCount));
            System.Threading.Tasks.Parallel.ForEach(items, po, one);
        }


        /// <summary>Hides the folder itself (Hidden + System) while locked, or shows it again.</summary>
        public void SetHidden(bool hide)
        {
            lock (sync)
            {
                using (Guard())
                {
                    FileAttributes a = File.GetAttributes(root);
                    FileAttributes want = hide ? (a | FileAttributes.Hidden | FileAttributes.System) : (a & ~(FileAttributes.Hidden | FileAttributes.System));
                    if (want != a) File.SetAttributes(root, want);
                }
            }
        }

        /// <summary>Total size and number of files (for the encryption-mode size limit).</summary>
        public void Measure(out long bytes, out int files)
        {
            bytes = 0; files = 0;
            Queue<string> q = new Queue<string>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                string d = q.Dequeue();
                try
                {
                    foreach (string e in Directory.EnumerateFileSystemEntries(d))
                    {
                        string n = Path.GetFileName(e);
                        if (d == root && (n.Equals(VaultName, StringComparison.OrdinalIgnoreCase) || n.Equals(".sfpending", StringComparison.OrdinalIgnoreCase))) continue;
                        FileAttributes a = File.GetAttributes(e);
                        if ((a & FileAttributes.Directory) != 0) { if ((a & FileAttributes.ReparsePoint) == 0) q.Enqueue(e); }
                        else { files++; bytes += new FileInfo(e).Length; }
                    }
                }
                catch (System.Exception dx) { Diag.Note("Vault.Crypto", dx); }
            }
        }

        private static string UniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }
    }
}
