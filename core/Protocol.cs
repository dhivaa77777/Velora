// SecureFolder - Protocol.cs
// The agent (your account) and the helper (SYSTEM) talk over a local named pipe, one request per connection.
// Line format:  COMMAND <TAB> base64(arg1) <TAB> base64(arg2) ...
// Reply:        OK  <TAB> base64(field1) ...      or      ERR <TAB> base64(message)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace SecureFolder
{
    internal static class Protocol
    {
        public static string PipeName
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE");   // used only for testing, and only with Config.TestOverridesAllowed
                return string.IsNullOrEmpty(over) || !Config.TestOverridesAllowed ? "SecureFolder.Helper.v3" : over;
            }
        }

        public static string Encode(string head, IList<string> fields)
        {
            StringBuilder sb = new StringBuilder(head);
            foreach (string f in fields) sb.Append('\t').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(f ?? "")));
            return sb.ToString();
        }

        public static string[] Decode(string line, out string head)
        {
            string[] parts = (line ?? "").Split('\t');
            head = parts[0];
            string[] r = new string[parts.Length - 1];
            for (int i = 1; i < parts.Length; i++) r[i - 1] = Encoding.UTF8.GetString(Convert.FromBase64String(parts[i]));
            return r;
        }
    }

    internal sealed class HelperError : Exception
    {
        public HelperError(string msg) : base(msg) { }
    }

    internal sealed class HelperUnavailable : Exception
    {
        public HelperUnavailable() : base("The Velora helper is not running. Restart the PC, or reinstall Velora.") { }
    }

    /// <summary>Agent-side client for the helper.</summary>
    internal static class Helper
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeServerSessionId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint session);

        private static bool TestMode { get { return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE")) && Config.TestOverridesAllowed; } }

        /// <summary>Sends a command; returns the reply fields. Throws HelperError (the helper said no) or HelperUnavailable.</summary>
        public static string[] Call(string cmd, params string[] args)
        {
            try
            {
                using (NamedPipeClientStream p = new NamedPipeClientStream(".", Protocol.PipeName, HelperService.ClientRights,
                    PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Impersonation, HandleInheritability.None))
                {
                    p.Connect(4000);
                    // Only talk to the genuine helper: it runs as SYSTEM in session 0, where a program started by an
                    // ordinary account can never run. A look-alike pipe would never receive a password.
                    if (!TestMode)
                    {
                        // Asked of the pipe itself (an ordinary account may not query a SYSTEM process directly).
                        uint session;
                        if (!GetNamedPipeServerSessionId(p.SafePipeHandle, out session) || session != 0)
                            throw new HelperUnavailable();
                    }
                    StreamWriter w = new StreamWriter(p, new UTF8Encoding(false));
                    StreamReader r = new StreamReader(p, new UTF8Encoding(false));
                    w.WriteLine(Protocol.Encode(cmd, args));
                    w.Flush();
                    string line = r.ReadLine();
                    if (line == null) throw new HelperUnavailable();
                    string head;
                    string[] fields = Protocol.Decode(line, out head);
                    if (head == "OK") return fields;
                    throw new HelperError(fields.Length > 0 ? fields[0] : "Request refused.");
                }
            }
            catch (TimeoutException) { throw new HelperUnavailable(); }
            catch (IOException) { throw new HelperUnavailable(); }
            catch (UnauthorizedAccessException) { throw new HelperUnavailable(); }
        }

        /// <summary>Like Call, but returns null on success or the error text (for password windows).</summary>
        public static string Try(string cmd, params string[] args)
        {
            try { Call(cmd, args); return null; }
            catch (HelperError e) { return e.Message; }
            catch (HelperUnavailable e) { return e.Message; }
        }

        public static bool Available
        {
            get { try { Call("PING"); return true; } catch { return false; } }
        }
    }

    /// <summary>What the agent knows about a protected folder (no secrets).</summary>
    internal sealed class FolderInfo
    {
        public int Index;
        public string FolderPath, Question;
        public bool RecoveryEnabled, Unlocked, Missing;
        public long TamperTicks;
        public bool Hardened, Encrypted, HideLocked;
        public int IdleMinutes = -1;              // -1 = default, 0 = never
        public int AlertCount;                    // wrong attempts since last opened
        public int Failures;                      // wrong attempts in a row right now
        public long LockedUntilTicks;             // locked out until (UTC ticks) after 3 wrong attempts
        public long LastOpenedTicks;              // when it was last opened (UTC ticks, 0 = never)
        public long AlertLastTicks;
        public string Securing = "";              // "done/total" while the hardened lock / encryption is still working
        public bool PinMode, RecoveryCode;        // Velora: one approval PIN; recovery is a recovery code
        public string PwLabel(PwKind k) { return Kinds.Label(k, PinMode); }
        public string Name { get { return Path.GetFileName(FolderPath); } }

        public static bool PcLock = true;         // lock Windows on every 3rd wrong attempt (global setting)

        public static List<FolderInfo> ListAll(out int idleMinutes, out string hotkey)
        {
            string[] f = Helper.Call("LIST");
            idleMinutes = int.Parse(f[0]);
            int n = int.Parse(f[1]);
            hotkey = f[2];
            PcLock = f[3] == "1";
            const int per = 13;
            List<FolderInfo> list = new List<FolderInfo>();
            for (int i = 0; i < n; i++)
            {
                int b = 4 + i * per;
                FolderInfo x = new FolderInfo();
                x.Index = i;
                x.FolderPath = f[b];
                x.RecoveryEnabled = f[b + 1] == "1";
                x.Question = f[b + 2];
                x.Unlocked = f[b + 3] == "1";
                x.TamperTicks = long.Parse(f[b + 4]);
                x.Missing = f[b + 5] == "1";
                x.Hardened = f[b + 6] == "1";
                x.Encrypted = f[b + 7] == "1";
                x.HideLocked = f[b + 8] == "1";
                x.IdleMinutes = int.Parse(f[b + 9]);
                string[] al = f[b + 10].Split(':');
                x.AlertCount = int.Parse(al[0]); x.AlertLastTicks = long.Parse(al[1]); if (al.Length > 2) x.Failures = int.Parse(al[2]); if (al.Length > 3) x.LockedUntilTicks = long.Parse(al[3]); if (al.Length > 4) x.LastOpenedTicks = long.Parse(al[4]);
                x.Securing = f[b + 11];
                x.PinMode = f[b + 12].IndexOf('p') >= 0; x.RecoveryCode = f[b + 12].IndexOf('c') >= 0;
                list.Add(x);
            }
            return list;
        }

        public static List<FolderInfo> ListAll(out int idleMinutes)
        {
            string hk;
            return ListAll(out idleMinutes, out hk);
        }

        /// <summary>Calls the helper on a worker thread while keeping windows responsive (long unlocks, decrypting).</summary>
        public static string[] CallPumped(string cmd, params string[] args)
        {
            string[] result = null; Exception error = null;
            System.Threading.Thread t = new System.Threading.Thread(() => { try { result = Helper.Call(cmd, args); } catch (Exception e) { error = e; } });
            t.IsBackground = true;
            t.Start();
            while (!t.Join(50)) System.Windows.Forms.Application.DoEvents();
            if (error != null) throw error;
            return result;
        }

        public string Idx { get { return Index.ToString(); } }
    }
}
