// Velora 6.3 - Beam.Receive.cs: the laptop RECEIVING a file from a phone: chunks streamed to a .part file, the check, the rename.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class BeamEngine
    {
        /// <summary>The chunk size this engine asks the phone to use (8 MB; the tests use small ones to stay quick).</summary>
        public int Chunk = ChunkSize;

        private static bool IsHash(string s)
        {
            if (s == null || s.Length != 64) return false;
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        private static long MaxBytesPerSecond(int gentle) { return gentle == 1 ? 10L * 1024 * 1024 : gentle == 2 ? 4L * 1024 * 1024 : 0; }

        /// <summary>
        /// One chunk of one file: <paramref name="body"/> holds exactly <paramref name="length"/> bytes that belong at <paramref name="offset"/>.
        /// The bytes go straight to disk while they arrive (so the progress bar moves smoothly and memory stays small). The chunk counts only when
        /// its SHA-256 equals <paramref name="hashHex"/>; otherwise it is thrown away. <paramref name="chainHex"/> (last chunk only): the phone's checksum of all the chunk checksums.
        /// </summary>
        public BeamResult WriteChunk(string id, string device, int fileIndex, long offset, long length, string hashHex, string chainHex, Stream body)
        {
            if (!Enabled) { BeamResult off = Off(); off.Close = true; return off; }
            BeamBatch b = Find(id, device);
            if (b == null || b.Dir != "up") return Closing(BeamResult.Fail(404, "No such transfer."));
            BeamFile f;
            lock (sync)
            {
                if (b.State == "queued") return Closing(NotYourTurn(b));                    // 6.8: it waits for the lane: the phone asks again in a moment
                if (b.State != "running")
                {
                    BeamResult r = BeamResult.Fail(409, b.State == "paused" ? "The transfer is paused." : b.State == "cancelled" ? "The transfer was cancelled." : "The transfer is not running (" + b.State + ").");
                    r.Json = "{\"error\":" + Http.Json(r.Error) + ",\"state\":" + Http.Json(b.State) + "}";
                    return Closing(r);
                }
                if (fileIndex < 0 || fileIndex >= b.Files.Count) return Closing(BeamResult.Fail(400, "No such file."));
                f = b.Files[fileIndex];
                if (f.State != "pending" && f.State != "sending") return Closing(Have(409, "This file is already finished or skipped.", f));
                if (f.Busy) return Closing(Have(409, "A part of this file is already arriving.", f));
                if (length <= 0 || offset < 0 || offset + length > f.Size) return Closing(BeamResult.Fail(400, "That part does not fit the file."));
                if (length != Math.Min(Chunk, f.Size - offset) || length > MaxChunk) return Closing(BeamResult.Fail(400, "Parts must be " + Chunk + " bytes (the last one may be shorter)."));
                if (!IsHash(hashHex)) return Closing(BeamResult.Fail(400, "The part's checksum is missing."));
                // the heart of resume and of "no duplicates": a part counts only when it starts exactly where the stored bytes end
                if (offset != f.Have) return Closing(Have(409, "That part does not start where the stored bytes end.", f));
                f.Busy = true; f.State = "sending"; f.Inflight = 0;
            }
            string part = PartPath(b, f);
            long ok = -1;
            try
            {
                long free = FreeSpace(b.Inbox);
                if (free >= 0 && free < length + 64L * 1024 * 1024) { DiskFull(b); return Closing(Fail507()); }
                Directory.CreateDirectory(PartDir(b.Inbox));
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read))
                {
                    byte[] buf = new byte[64 * 1024];
                    long got = 0;
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    long limit = MaxBytesPerSecond(EffectiveGentle(b.Device));
                    if (fs.Length < offset)
                    {
                        // the stored bytes are gone (the file was cleaned up): start this file again
                        lock (sync) { f.Have = 0; f.Chunks.Clear(); f.State = "pending"; }
                        return Closing(Have(409, "The stored part of this file is gone. It will be sent again.", f));
                    }
                    fs.SetLength(offset);                               // drops anything a cut connection left behind the stored bytes
                    fs.Seek(offset, SeekOrigin.Begin);
                    while (got < length)
                    {
                        if (b.State != "running") { fs.SetLength(offset); return Closing(BeamResult.Fail(409, b.State == "paused" ? "The transfer was paused." : "The transfer was stopped.")); }
                        int want = (int)Math.Min(buf.Length, length - got), n;
                        try { n = body.Read(buf, 0, want); }
                        catch (System.Exception) { n = -1; }
                        if (n <= 0)
                        {
                            // the connection broke (hotspot cut, phone gone): the part is thrown away, the transfer is "interrupted", the phone retries
                            try { fs.SetLength(offset); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                            MarkInterrupted(b, "The connection to the phone was lost. It continues by itself when the phone is back.");
                            return Closing(BeamResult.Fail(499, "The connection was lost."));
                        }
                        sha.TransformBlock(buf, 0, n, null, 0);
                        try { fs.Write(buf, 0, n); }
                        catch (IOException wx)
                        {
                            if (IsDiskFull(wx)) { try { fs.SetLength(offset); } catch (System.Exception dx) { Diag.Note("Beam", dx); } DiskFull(b); return Closing(Fail507()); }
                            try { fs.SetLength(offset); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                            MarkInterrupted(b, "Writing to the Inbox failed: " + wx.Message);
                            return Closing(BeamResult.Fail(500, "Velora could not write the file: " + wx.Message));
                        }
                        got += n;
                        Interlocked.Exchange(ref f.Inflight, got);
                        b.Meter.Add(n);
                        if (limit > 0)
                        {
                            double ahead = got / (double)limit - watch.Elapsed.TotalSeconds;
                            if (ahead > 0.02) Thread.Sleep((int)Math.Min(1000, ahead * 1000));
                        }
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    string have = HexOf(sha.Hash);
                    if (!Http.SameSecret(have, hashHex.ToLowerInvariant()))
                    {
                        fs.SetLength(offset);
                        return Closing(BeamResult.Fail(422, "That part arrived damaged. Send it again."));
                    }
                    fs.Flush(true);                                     // really on the disk before anyone is told it is stored
                    ok = offset + length;
                }
                lock (sync)
                {
                    f.Have = ok; f.Chunks.Add(hashHex.ToLowerInvariant());
                    if (IsHash(chainHex)) f.Expect = chainHex.ToLowerInvariant();
                    b.Updated = DateTime.UtcNow;
                }
            }
            finally
            {
                Interlocked.Exchange(ref f.Inflight, 0);
                if (ok < 0 || ok < f.Size) f.Busy = false;
            }
            Save(b);
            if (ok >= f.Size)
            {
                lock (sync) f.State = "verifying";                      // Busy stays set until the check is over
                BeamFile vf = f;
                ThreadPool.QueueUserWorkItem(_ => Verify(b, vf));
            }
            return BeamResult.Ok("{\"ok\":true,\"have\":" + f.Have + ",\"state\":" + Http.Json(f.State) + "}");
        }

        private static BeamResult Closing(BeamResult r) { r.Close = true; return r; }

        private static BeamResult Have(int code, string error, BeamFile f)
        {
            return new BeamResult { Code = code, Error = error, Json = "{\"error\":" + Http.Json(error) + ",\"have\":" + f.Have + ",\"state\":" + Http.Json(f.State) + "}" };
        }

        private static BeamResult Fail507() { BeamResult r = BeamResult.Fail(507, "The laptop's drive is full. Free some space, then continue."); r.Json = "{\"error\":" + Http.Json(r.Error) + ",\"diskfull\":true}"; return r; }

        private static bool IsDiskFull(IOException ex) { int code = ex.HResult & 0xFFFF; return code == 112 || code == 39; }

        private void DiskFull(BeamBatch b)
        {
            lock (sync) { if (b.State == "running") { b.State = "paused"; b.Message = "The laptop's drive is full. Free some space, then continue."; b.Updated = DateTime.UtcNow; } }
            Save(b); UpdateAwake(); Fire();          // (Fire looks at the lane: the next waiting batch gets its turn)
        }

        /// <summary>Starts the check again for files whose last byte is in but whose check was cut short (a restart, for example).</summary>
        private void KickVerify(BeamBatch b)
        {
            foreach (BeamFile f in b.Files)
            {
                bool go = false;
                lock (sync) { if ((f.State == "sending" || f.State == "verifying") && f.Size > 0 && f.Have >= f.Size && !f.Busy) { f.Busy = true; f.State = "verifying"; go = true; } }
                if (go) { BeamFile vf = f; ThreadPool.QueueUserWorkItem(_ => Verify(b, vf)); }
            }
        }

        /// <summary>
        /// The check: read the .part file back, compare EVERY chunk with the checksum the phone sent, work out the whole file's SHA-256 and the chain
        /// checksum, then move the file into the Inbox (or the Held folder for a program). A chunk that does not match is cut off and asked for again.
        /// </summary>
        /// <summary>For the tests only: called with the .part path just before the check starts (a test uses it to damage the file on the disk).</summary>
        public Action<string> BeforeCheck = null;

        private void Verify(BeamBatch b, BeamFile f)
        {
            string part = PartPath(b, f);
            try
            {
                Action<string> hook = BeforeCheck; if (hook != null) hook(part);
                int chunks = f.Chunks.Count;
                long expectedChunks = (f.Size + Chunk - 1) / Chunk;        // long math: a 10 GB file's chunk count does not fit an int-only computation
                if (chunks != expectedChunks || f.Have != f.Size)
                {
                    // the stored chunk list does not match this file's own size - never guess at a file that was never fully checked
                    RollBack(b, f, 0, "The stored record of this file did not match its size. It is being sent again.");
                    return;
                }
                byte[] buf = new byte[256 * 1024];
                byte[] wholeHash, chainHash;
                using (SHA256 whole = SHA256.Create())
                using (SHA256 chain = SHA256.Create())
                using (FileStream fs = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    for (int i = 0; i < chunks; i++)
                    {
                        if (b.State == "cancelled") return;
                        long start = (long)i * Chunk, len = Math.Min(Chunk, f.Size - start);
                        bool bad = fs.Length < start + len;
                        string have = "";
                        byte[] digest = null;
                        using (SHA256 one = SHA256.Create())
                        {
                            if (!bad)
                            {
                                fs.Seek(start, SeekOrigin.Begin);
                                long left = len;
                                while (left > 0)
                                {
                                    int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                                    if (n <= 0) { bad = true; break; }
                                    one.TransformBlock(buf, 0, n, null, 0); whole.TransformBlock(buf, 0, n, null, 0);
                                    left -= n; f.Checked = start + (len - left);
                                }
                            }
                            if (!bad) { one.TransformFinalBlock(buf, 0, 0); have = HexOf(one.Hash); digest = one.Hash; }
                        }
                        if (bad || have != f.Chunks[i])
                        {
                            // this part of the file is not what the phone sent: cut the file back to here and ask for it again
                            fs.Close();
                            RollBack(b, f, i, "A part of the file did not match what the phone sent (checked on the laptop). It is being sent again.");
                            return;
                        }
                        chain.TransformBlock(digest, 0, digest.Length, null, 0);
                    }
                    whole.TransformFinalBlock(new byte[0], 0, 0); chain.TransformFinalBlock(new byte[0], 0, 0);
                    wholeHash = whole.Hash; chainHash = chain.Hash;
                }
                f.Sha = HexOf(wholeHash);
                if (f.Expect.Length > 0 && f.Expect != HexOf(chainHash))
                {
                    lock (sync) { f.State = "failed"; f.Error = "The file's checksum did not match the phone's."; f.Busy = false; }
                    try { File.Delete(part); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                    Save(b); CheckFinished(b); Fire();
                    return;
                }
                if (b.State == "cancelled") return;
                Place(b, f);
            }
            catch (System.Exception ex)
            {
                Diag.Note("Beam", ex);
                lock (sync) { f.State = "failed"; f.Error = "The file could not be checked: " + ex.Message; f.Busy = false; }
                Save(b); CheckFinished(b); Fire();
            }
        }

        /// <summary>The stored part is wrong from chunk <paramref name="chunk"/> on: forget it, cut the .part file, ask the phone to send from there.</summary>
        private void RollBack(BeamBatch b, BeamFile f, int chunk, string why)
        {
            string part = PartPath(b, f);
            try { using (FileStream fs = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) fs.SetLength(Math.Min(fs.Length, (long)chunk * Chunk)); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            lock (sync)
            {
                f.Have = (long)chunk * Chunk; if (f.Chunks.Count > chunk) f.Chunks.RemoveRange(chunk, f.Chunks.Count - chunk);
                f.State = "sending"; f.Error = why; f.Checked = 0; f.Busy = false; b.Updated = DateTime.UtcNow;
            }
            Save(b); Fire();
        }

        /// <summary>Moves a checked .part file to its final name (never over another file) and marks it done (or held, for a program).</summary>
        private void Place(BeamBatch b, BeamFile f)
        {
            string part = PartPath(b, f);
            // 7.6.3 (Preserve Subfolders): a file sent as part of a whole folder tries to keep its own place first (SubfolderFor) -
            // never trusted as is, so the moment any part of it cannot be, it falls back to being sorted by kind, same as always.
            string dest = f.Held ? Path.Combine(b.Inbox, BeamNames.HeldFolder) : f.IsNote ? b.Inbox :
                (f.Rel.Length > 0 ? SubfolderFor(b.Inbox, f.Rel) : null) ?? FolderFor(b.Inbox, f.Name);
            string finalPath = null;
            Directory.CreateDirectory(dest);
            string name = f.Name;
            for (int n = 1; n < 1000 && finalPath == null; n++)
            {
                string candidate = Path.Combine(dest, n == 1 ? name : BeamNames.Numbered(name, n));
                if (File.Exists(candidate) || Directory.Exists(candidate)) continue;
                try { File.Move(part, candidate); finalPath = candidate; }          // a move never overwrites: if someone just made that name, the next number is tried
                catch (IOException) { if (!File.Exists(part)) throw; }
            }
            if (finalPath == null) throw new IOException("Could not find a free name for the file.");
            if (f.Mtime > 0)
            {
                try { File.SetLastWriteTimeUtc(finalPath, new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(f.Mtime)); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            }
            lock (sync) { f.Saved = Path.GetFileName(finalPath); f.Folder = f.Held ? "" : RelOf(b.Inbox, dest); f.State = f.Held ? "held" : "done"; f.Busy = false; f.Error = ""; b.Updated = DateTime.UtcNow; }
            CheckFinished(b); Save(b); Fire();          // 6.8: the batch is finished (and the lane freed) before the slower state-file write
        }

        /// <summary>dest's own path under inbox ("" when dest IS the inbox), however many levels deep - Preserve Subfolders (7.6.3)
        /// needs a real subfolder's full path remembered, not only its last part (FolderFor's plain kind folders are one level,
        /// where this is the same as before).</summary>
        private static string RelOf(string inbox, string dest)
        {
            string full = Path.GetFullPath(dest).TrimEnd('\\'), baseFull = Path.GetFullPath(inbox).TrimEnd('\\');
            if (string.Equals(full, baseFull, StringComparison.OrdinalIgnoreCase)) return "";
            if (!full.StartsWith(baseFull + "\\", StringComparison.OrdinalIgnoreCase)) return Path.GetFileName(dest);  // defensive: should never happen
            return full.Substring(baseFull.Length + 1);
        }

        /// <summary>7.6.3: the text of a Quick Note already placed in the Inbox (laptop only; a note is never offered to a phone, so there
        /// is no phone-side equivalent). The text itself is returned to the caller and never written to any log.</summary>
        public BeamResult ReadNote(string id, int index)
        {
            BeamBatch b = Find(id, null);
            if (b == null || index < 0 || index >= b.Files.Count) return BeamResult.Fail(404, "No such note.");
            BeamFile f = b.Files[index];
            if (!f.IsNote) return BeamResult.Fail(400, "That is not a note.");
            if (f.State != "done" || f.Saved.Length == 0) return BeamResult.Fail(409, "This note has not fully arrived yet.");
            string path = Path.Combine(f.Folder.Length > 0 ? Path.Combine(b.Inbox, f.Folder) : b.Inbox, f.Saved);
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return BeamResult.Fail(404, "This note's file is no longer there.");
                if (fi.Length > NoteMaxSize) return BeamResult.Fail(409, "This file is too long to show as a note.");    // it was never this big when it arrived; something else wrote to it since
                string text = File.ReadAllText(path, Encoding.UTF8);
                return BeamResult.Ok("{\"ok\":true,\"text\":" + Http.Json(text) + "}");
            }
            catch (System.Exception ex) { Diag.Note("Beam", ex); return BeamResult.Fail(500, "The note could not be read."); }
        }

        private void CompleteEmpty(BeamBatch b, BeamFile f)
        {
            try
            {
                lock (sync) { f.Busy = true; f.State = "verifying"; }
                File.WriteAllBytes(PartPath(b, f), new byte[0]);
                f.Sha = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
                Place(b, f);
            }
            catch (System.Exception ex)
            {
                Diag.Note("Beam", ex);
                lock (sync) { f.State = "failed"; f.Error = "The empty file could not be saved: " + ex.Message; f.Busy = false; }
            }
        }

        // ---------------- held program files (the owner's extra OK) ----------------
        /// <summary>The names kept aside in the Held folder.</summary>
        public List<string[]> HeldFiles()
        {
            List<string[]> list = new List<string[]>();
            string inb = Inbox;
            if (inb.Length == 0) return list;
            try
            {
                string d = Path.Combine(inb, BeamNames.HeldFolder);
                if (Directory.Exists(d))
                    foreach (string p in Directory.GetFiles(d)) { FileInfo fi = new FileInfo(p); list.Add(new string[] { fi.Name, fi.Length.ToString() }); }
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
            return list;
        }

        private string HeldPath(string name)
        {
            string inb = Inbox;
            if (inb.Length == 0 || string.IsNullOrEmpty(name) || name.IndexOfAny(new char[] { '\\', '/', ':' }) >= 0 || name == "." || name == "..") return null;
            string p = Path.Combine(Path.Combine(inb, BeamNames.HeldFolder), name);
            return File.Exists(p) ? p : null;
        }

        /// <summary>The owner OKs a held file (laptop only): it moves into the Inbox under a free name.</summary>
        public BeamResult ReleaseHeld(string name)
        {
            string p = HeldPath(name);
            if (p == null) return BeamResult.Fail(404, "That held file is not there any more.");
            try
            {
                string to = BeamNames.Unique(FolderFor(Inbox, Path.GetFileName(p)), Path.GetFileName(p));
                File.Move(p, to);
                try { string d = Path.GetDirectoryName(p); if (Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                Fire();
                return BeamResult.Ok("{\"ok\":true,\"name\":" + Http.Json(Path.GetFileName(to)) + "}");
            }
            catch (System.Exception ex) { return BeamResult.Fail(500, "Could not move it: " + ex.Message); }
        }

        /// <summary>The owner throws a held file away (laptop only; it goes to the Recycle Bin's place: plain delete here, it was never opened).</summary>
        public BeamResult DiscardHeld(string name)
        {
            string p = HeldPath(name);
            if (p == null) return BeamResult.Fail(404, "That held file is not there any more.");
            try
            {
                File.Delete(p);
                try { string d = Path.GetDirectoryName(p); if (Directory.GetFileSystemEntries(d).Length == 0) Directory.Delete(d); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                Fire();
                return BeamResult.Ok("{\"ok\":true}");
            }
            catch (System.Exception ex) { return BeamResult.Fail(500, "Could not delete it: " + ex.Message); }
        }
    }
}
