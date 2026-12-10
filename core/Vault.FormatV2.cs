// SecureFolder - Vault.FormatV2.cs (6.1, Phase F, WP-40)
// Part of class Vault. The NEWER file format for folders with "Encrypt the files while locked". It is OPT-IN PER FOLDER (a switch in the folder's options,
// native window), never automatic, and the OLD format ("SFENC1") stays readable forever: reading looks at the first 8 bytes of each file and
// handles either. Which format a file gets is decided only when the folder is locked; a folder in the old format is converted, file by file,
// the next time it is locked after the switch is on - and each new file is CHECKED BEFORE IT REPLACES THE ORIGINAL (see EncryptFile2).
//
//   v1 (kept):  "SFENC1" | IV | AES-256-CBC of the whole file | ONE HMAC over everything. One flipped bit makes the whole file "damaged".
//   v2 (new):   header (40 bytes) | header tag (32) | chunk 0 | tag 0 | chunk 1 | tag 1 | ...
//     header    "SFENC2\0\0" (8) | file id, random per file (16) | chunk size (int32, 65536) | plaintext length (int64) | 4 zero bytes
//     header tag  HMAC-SHA256(mac key, "SFENC2-head" | header)
//     chunk i   AES-256-CBC of up to 64 KB (PKCS7), IV = first 16 bytes of HMAC(mac key, "SFENC2-iv" | file id | i)
//     tag i     HMAC-SHA256(mac key, "SFENC2-chunk" | HEADER | i | "is last" byte | chunk)
//   Every tag covers the whole header (file id, length) and the chunk's own number and "last" flag, so a chunk cannot be moved to another place,
//   to another file, dropped from the end or repeated; the header tag proves the key in one small read (no pass over the whole file); every
//   chunk is verified BEFORE it is decrypted, so a damaged file is refused at the damaged piece without writing anything. The keys are the
//   same two sub-keys of the folder's master key as in v1 (Keys()); the folder's key model, password and recovery code do not change.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class Vault
    {
        private static readonly byte[] Magic2 = Encoding.ASCII.GetBytes("SFENC2\0\0");
        private const int V2Chunk = 65536, V2Head = 40;
        private const string Format2Marker = ".format2";             // inside .sfvault: names starting with "." are never treated as the owner's items
        private static readonly byte[] TagHead = Encoding.ASCII.GetBytes("SFENC2-head"), TagIv = Encoding.ASCII.GetBytes("SFENC2-iv"), TagChunk = Encoding.ASCII.GetBytes("SFENC2-chunk");

        /// <summary>True when this folder is set to write the newer format the next time it is locked.</summary>
        public bool Format2On
        {
            get { try { return File.Exists(Path.Combine(vault, Format2Marker)); } catch (System.Exception dx) { Diag.Note("Vault.V2", dx); return false; } }
        }

        /// <summary>Switches the newer format on or off for this folder (it must be open). Files already locked in either format stay readable.</summary>
        public void SetFormat2(bool on)
        {
            lock (sync)
            {
                using (Guard())
                {
                    if (!Directory.Exists(vault)) throw new InvalidOperationException("The folder must be open to change its file format.");
                    string m = Path.Combine(vault, Format2Marker);
                    if (on) File.WriteAllText(m, "v2\n");
                    else if (File.Exists(m)) File.Delete(m);
                }
            }
        }

        /// <summary>0 = not an encrypted file, 1 = the old format, 2 = the newer format (by the first 8 bytes and the minimum length).</summary>
        private static int FormatOf(string path)
        {
            try
            {
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (f.Length < 8) return 0;
                    byte[] h = new byte[8];
                    if (f.Read(h, 0, 8) != 8) return 0;
                    if (SameBytes(h, Magic)) return f.Length >= Magic.Length + 16 + 32 ? 1 : 0;
                    if (SameBytes(h, Magic2)) return f.Length >= V2Head + 32 + 16 + 32 ? 2 : 0;
                    return 0;
                }
            }
            catch (System.Exception dx) { Diag.Note("Vault.V2", dx); return 0; }
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static byte[] Hmac2(byte[] key, byte[] a, byte[] b, byte[] c, byte[] d, byte[] e)
        {
            using (HMACSHA256 h = new HMACSHA256(key))
            {
                byte[][] parts = new byte[][] { a, b, c, d, e };
                foreach (byte[] p in parts) if (p != null && p.Length > 0) h.TransformBlock(p, 0, p.Length, null, 0);
                h.TransformFinalBlock(new byte[0], 0, 0);
                return h.Hash;
            }
        }

        private static byte[] HeaderTag2(byte[] mac, byte[] head) { return Hmac2(mac, TagHead, head, null, null, null); }

        private static byte[] ChunkIv2(byte[] mac, byte[] fileId, long i)
        {
            byte[] full = Hmac2(mac, TagIv, fileId, BitConverter.GetBytes(i), null, null);
            byte[] iv = new byte[16]; Array.Copy(full, iv, 16); return iv;
        }

        private static byte[] ChunkTag2(byte[] mac, byte[] head, long i, bool last, byte[] ct)
        {
            return Hmac2(mac, TagChunk, head, BitConverter.GetBytes(i), new byte[] { (byte)(last ? 1 : 0) }, ct);
        }

        private static long ChunksOf(long plain) { return Math.Max(1, (plain + V2Chunk - 1) / V2Chunk); }
        private static int CtLen(int plainLen) { return (plainLen / 16 + 1) * 16; }

        private static void ReadFull2(Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count) { int n = s.Read(buf, got, count - got); if (n <= 0) throw new CryptographicException("The encrypted file is cut short."); got += n; }
        }

        /// <summary>Reads and checks the header of a v2 file; returns the header and sets the plaintext length. Throws CryptographicException if the key is wrong or the header was changed.</summary>
        private static byte[] ReadHeader2(FileStream f, byte[] mac, out long plain)
        {
            byte[] head = new byte[V2Head], tag = new byte[32];
            if (f.Length < V2Head + 32) throw new CryptographicException("The encrypted file is cut short.");
            ReadFull2(f, head, V2Head); ReadFull2(f, tag, 32);
            if (!Crypto.FixedTimeEquals(HeaderTag2(mac, head), tag)) throw new CryptographicException("The encrypted file was changed or the key is wrong.");
            int cs = BitConverter.ToInt32(head, 24); plain = BitConverter.ToInt64(head, 28);
            if (cs != V2Chunk || plain < 0) throw new CryptographicException("The encrypted file uses a layout this version does not know.");
            long n = ChunksOf(plain);
            long lastPlain = plain - (n - 1) * V2Chunk;
            long expect = V2Head + 32 + (n - 1) * (CtLen(V2Chunk) + 32) + CtLen((int)lastPlain) + 32;
            if (f.Length != expect) throw new CryptographicException("The encrypted file is cut short or has extra bytes.");
            return head;
        }

        /// <summary>True when the file's header tag checks out with this key (one small read; changes nothing).</summary>
        private static bool KeyMatches2(string path, byte[] dek)
        {
            try
            {
                byte[] enc, mac; Keys(dek, out enc, out mac);
                using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    byte[] head = new byte[V2Head], tag = new byte[32];
                    if (f.Length < V2Head + 32) return false;
                    ReadFull2(f, head, V2Head); ReadFull2(f, tag, 32);
                    return Crypto.FixedTimeEquals(HeaderTag2(mac, head), tag);
                }
            }
            catch (System.Exception dx) { Diag.Note("Vault.V2", dx); return false; }
        }

        /// <summary>Checks every tag of a v2 file and writes the plaintext to <paramref name="output"/> (and/or into <paramref name="sha"/>), one verified chunk at a time.</summary>
        private static void Read2(string path, byte[] dek, Stream output, SHA256 sha)
        {
            byte[] enc, mac; Keys(dek, out enc, out mac);
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Aes aes = Aes.Create())
            {
                long plain; byte[] head = ReadHeader2(f, mac, out plain);
                byte[] fileId = new byte[16]; Array.Copy(head, 8, fileId, 0, 16);
                aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = enc;
                long n = ChunksOf(plain);
                byte[] ct = new byte[CtLen(V2Chunk)], tag = new byte[32];
                for (long i = 0; i < n; i++)
                {
                    int pl = (int)Math.Min(V2Chunk, plain - i * V2Chunk), cl = CtLen(pl);
                    ReadFull2(f, ct, cl); ReadFull2(f, tag, 32);
                    byte[] piece = new byte[cl]; Array.Copy(ct, piece, cl);
                    if (!Crypto.FixedTimeEquals(ChunkTag2(mac, head, i, i == n - 1, piece), tag)) throw new CryptographicException("A piece of the encrypted file was changed.");
                    aes.IV = ChunkIv2(mac, fileId, i);
                    byte[] plainBytes;
                    using (ICryptoTransform t = aes.CreateDecryptor()) plainBytes = t.TransformFinalBlock(piece, 0, cl);
                    if (plainBytes.Length != pl) throw new CryptographicException("A piece of the encrypted file has the wrong length.");
                    if (sha != null) sha.TransformBlock(plainBytes, 0, plainBytes.Length, null, 0);
                    if (output != null) output.Write(plainBytes, 0, plainBytes.Length);
                }
            }
        }

        /// <summary>Encrypts one file in the newer format. The new file is written next to the original, then READ BACK AND CHECKED (every tag, and the
        /// decrypted bytes must hash to the same value as the original); only then does it replace the original. If anything is wrong the new file
        /// is deleted and the original is left exactly as it was.</summary>
        private static void EncryptFile2(string path, byte[] dek)
        {
            FileInfo fi = new FileInfo(path);
            string tmp = path + ".sfenc-tmp";
            byte[] enc, mac; Keys(dek, out enc, out mac);
            long plain = fi.Length;
            byte[] fileId = Crypto.RandomBytes(16);
            byte[] head = new byte[V2Head];
            Array.Copy(Magic2, 0, head, 0, 8); Array.Copy(fileId, 0, head, 8, 16);
            BitConverter.GetBytes((int)V2Chunk).CopyTo(head, 24); BitConverter.GetBytes(plain).CopyTo(head, 28);
            byte[] srcHash;
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (FileStream output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (Aes aes = Aes.Create())
                {
                    aes.KeySize = 256; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7; aes.Key = enc;
                    output.Write(head, 0, V2Head);
                    byte[] ht = HeaderTag2(mac, head); output.Write(ht, 0, 32);
                    long n = ChunksOf(plain);
                    byte[] buf = new byte[V2Chunk];
                    for (long i = 0; i < n; i++)
                    {
                        int want = (int)Math.Min(V2Chunk, plain - i * V2Chunk);
                        int got = 0;
                        while (got < want) { int r = input.Read(buf, got, want - got); if (r <= 0) throw new IOException("The file changed while it was being encrypted."); got += r; }
                        sha.TransformBlock(buf, 0, want, null, 0);
                        aes.IV = ChunkIv2(mac, fileId, i);
                        byte[] ct;
                        using (ICryptoTransform t = aes.CreateEncryptor()) ct = t.TransformFinalBlock(buf, 0, want);
                        output.Write(ct, 0, ct.Length);
                        byte[] tag = ChunkTag2(mac, head, i, i == n - 1, ct); output.Write(tag, 0, 32);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0); srcHash = sha.Hash;
                    output.Flush(true);
                }
                using (SHA256 back = SHA256.Create())
                {
                    Read2(tmp, dek, null, back);
                    back.TransformFinalBlock(new byte[0], 0, 0);
                    if (!Crypto.FixedTimeEquals(back.Hash, srcHash)) throw new CryptographicException("SELF-CHECK: the new encrypted file did not read back the same - the original was not touched.");
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (System.Exception dx) { Diag.Note("Vault.V2", dx); }
                throw;
            }
            Replace(tmp, path, fi);
        }

        private static void DecryptFile2(string path, byte[] dek)
        {
            FileInfo fi = new FileInfo(path);
            string tmp = path + ".sfenc-tmp";
            try
            {
                using (FileStream output = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    Read2(path, dek, output, null);
                    output.Flush(true);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (System.Exception dx) { Diag.Note("Vault.V2", dx); }
                throw;
            }
            Replace(tmp, path, fi);
        }
    }
}
