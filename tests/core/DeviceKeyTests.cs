// Velora 6.8.9 - tests/core/DeviceKeyTests.cs: device keys (L7) and the pairing notice (L8), step D of docs/HOME-WIFI-PLAN.md.
// A phone that has a key needs its long cookie AND a fresh proof (a signature over a number the laptop just made); a phone without a key works
// exactly as before; a copied cookie alone opens nothing; replacing a key needs the owner's Yes. Keys here are made-up test keys; the phone door's
// real request handler is spoken to over loopback. Nothing leaves this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class DeviceKeyTests
    {
        private static readonly byte[] Head = { 0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x02, 0x01, 0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04 };

        /// <summary>A test phone key: what the phone's page would make (P-256), the public half the way WebCrypto exports it.</summary>
        private sealed class Key : IDisposable
        {
            public ECDsa Pair = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            public string Spki
            {
                get
                {
                    ECParameters p = Pair.ExportParameters(false);
                    byte[] b = new byte[Head.Length + 64];
                    Array.Copy(Head, b, Head.Length); Array.Copy(p.Q.X, 0, b, Head.Length, 32); Array.Copy(p.Q.Y, 0, b, Head.Length + 32, 32);
                    return Convert.ToBase64String(b);
                }
            }
            public string Sign(string id, string nonce) { return Convert.ToBase64String(Pair.SignData(PhoneAccess.ProofBytes(id, nonce), HashAlgorithmName.SHA256)); }
            public void Dispose() { Pair.Dispose(); }
        }

        private static PhoneAccess Access(string dir, List<string> notes)
        {
            PhoneAccess a = new PhoneAccess(dir); a.Enabled = true;
            a.Confirm = (n, m) => true;
            if (notes != null) { a.KeyNote = t => { lock (notes) notes.Add(t); }; a.PairNote = t => { lock (notes) notes.Add("PAIR: " + t); }; }
            return a;
        }

        private static string Pair(PhoneAccess a, string name, string spki, out string proof)
        {
            string match; string link = a.StartPairing("127.0.0.1", out match);
            return a.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], name, spki, out proof);
        }

        private static string Id(string cookieValue) { return cookieValue.Split('.')[0]; }
        private static string Jar(string cookie, string proof) { return "sfphone=" + cookie + (proof != null ? "; sfproof=" + proof : ""); }
        private static string Who(PhoneAccess a, string jar) { string c; return a.DeviceFromRequest(jar, out c); }

        public static void Test_PublicKeys_OnlyP256_AreAccepted()
        {
            using (Key k = new Key())
            {
                ECParameters p;
                Runner.True(PhoneAccess.ValidSpki(k.Spki, out p), "a real P-256 key");
                Runner.True(!PhoneAccess.ValidSpki(null, out p) && !PhoneAccess.ValidSpki("", out p) && !PhoneAccess.ValidSpki("not base64 !!", out p), "nothing / text");
                Runner.True(!PhoneAccess.ValidSpki(Convert.ToBase64String(new byte[91]), out p), "91 zero bytes");
                byte[] b = Convert.FromBase64String(k.Spki); b[Head.Length + 5] ^= 0x55; b[Head.Length + 40] ^= 0x33;
                Runner.True(!PhoneAccess.ValidSpki(Convert.ToBase64String(b), out p), "a point that is not on the curve");
                byte[] c = Convert.FromBase64String(k.Spki); c[4] = 0x07;
                Runner.True(!PhoneAccess.ValidSpki(Convert.ToBase64String(c), out p), "another key kind");
                using (RSA rsa = RSA.Create(2048)) Runner.True(!PhoneAccess.ValidSpki(Convert.ToBase64String(rsa.ExportParameters(false).Modulus), out p), "an RSA key");
                Runner.True(!PhoneAccess.ValidSpki(new string('A', 5000), out p), "too long");
            }
        }

        public static void Test_APhoneWithoutAKey_WorksExactlyAsBefore()
        {
            PhoneAccess a = Access(Runner.NewFolder("dk-old"), null);
            string proof; string cookie = Pair(a, "Old phone", null, out proof);
            Runner.True(proof == null && !a.DeviceHasKey(Id(cookie)), "paired without a key: no proof, no key");
            string cd; string who = a.DeviceFromRequest(Jar(cookie, null), out cd);
            Runner.True(who == Id(cookie) && cd == Id(cookie), "its cookie alone opens the door, as before");
            Runner.Equal(Id(cookie), a.DeviceFromCookie(Jar(cookie, null)), "the plain cookie reader still works");
            Runner.True(Who(a, "sfphone=" + Id(cookie) + ".wrong") == null, "a wrong cookie opens nothing");
            // its line in devices.dat is exactly the six fields it always had
            Runner.Equal(6, ReadList(a).Split('\n')[0].Split('\t').Length, "no 7th field for a phone without a key");
        }

        public static void Test_PairingWithAKey_CookieAloneIsNotEnough_ProofOpensTheDoor()
        {
            PhoneAccess a = Access(Runner.NewFolder("dk-new"), null);
            using (Key k = new Key())
            {
                string proof; string cookie = Pair(a, "New phone", k.Spki, out proof);
                string id = Id(cookie);
                Runner.True(a.DeviceHasKey(id) && proof != null, "paired with a key; the owner's Yes covered it; a proof came with the cookie");
                string cd;
                Runner.True(a.DeviceFromRequest(Jar(cookie, null), out cd) == null && cd == id, "a COPIED cookie alone: no access, but the laptop knows which phone it names (so the page is told to prove itself)");
                Runner.Equal(id, Who(a, Jar(cookie, proof)), "cookie + proof: in");
                Runner.True(Who(a, Jar(cookie, "00" + proof.Substring(2))) == null, "a made-up proof: no");
                string proof2; string other = Pair(a, "Other phone", new Key().Spki, out proof2);
                Runner.True(Who(a, Jar(cookie, proof2)) == null, "another phone's proof does not open this phone");
                Runner.True(Who(a, Jar(other, proof)) == null, "and this phone's proof does not open that one");
                Runner.True(Who(a, "sfproof=" + proof) == null, "a proof without the long cookie: no");
                Runner.Equal(7, ReadList(a).Split('\n')[0].Split('\t').Length, "the key is the 7th field, only for a phone that has one");
            }
        }

        public static void Test_Proving_FreshNumber_UsedOnce_OnlyTheRightKey()
        {
            List<string> notes = new List<string>();
            PhoneAccess a = Access(Runner.NewFolder("dk-prove"), notes);
            using (Key k = new Key())
            using (Key thief = new Key())
            {
                string proof; string cookie = Pair(a, "Phone", k.Spki, out proof); string id = Id(cookie);
                string n = a.NewNonce(id);
                Runner.True(n != null && n.Length == 32, "the laptop makes a fresh number");
                string tok = a.Prove(id, n, k.Sign(id, n));
                Runner.True(tok != null && Who(a, Jar(cookie, tok)) == id, "the right signature gets a proof that opens the door");
                Runner.True(a.Prove(id, n, k.Sign(id, n)) == null, "the same number again (a recorded request replayed): no");
                string n2 = a.NewNonce(id);
                Runner.True(a.Prove(id, n2, thief.Sign(id, n2)) == null, "a signature by another key: no");
                Runner.True(a.Prove(id, n2, k.Sign(id, n2)) == null, "and that number is spent even though the next signature is right");
                string n3 = a.NewNonce(id);
                Runner.True(a.Prove(id, n3, k.Sign("another-id", n3)) == null, "a signature over another phone's id: no");
                string n4 = a.NewNonce(id);
                Runner.True(a.Prove(id, n4, "AAAA") == null && a.Prove(id, n4, null) == null && a.Prove(id, "nonsense", k.Sign(id, "nonsense")) == null, "garbage or an unknown number: no");
                Runner.True(a.NewNonce("nobody") == null, "no number for a phone that does not exist");
                bool said = false; lock (notes) said = notes.Exists(t => t.Contains("proof was refused"));
                Thread.Sleep(200); lock (notes) said = notes.Exists(t => t.Contains("proof was refused"));
                Runner.True(said, "a refused proof leaves one plain line (no names)");
                lock (notes) foreach (string t in notes) Runner.True(!t.Contains("Phone") || t.StartsWith("PAIR"), "no phone name in the log lines: " + t);
            }
        }

        public static void Test_OldPhone_SetsUpItsKeyOnce_ThenTheCookieAloneStopsWorking()
        {
            PhoneAccess a = Access(Runner.NewFolder("dk-upgrade"), null);
            using (Key k = new Key())
            {
                string proof; string cookie = Pair(a, "Old", null, out proof); string id = Id(cookie);
                Runner.True(a.RegisterKey(id, "garbage") != null && !a.DeviceHasKey(id), "a bad key is refused");
                Runner.True(a.RegisterKey("nobody", k.Spki) != null, "an unknown phone cannot");
                Runner.True(a.RegisterKey(id, k.Spki) == null && a.DeviceHasKey(id), "the key is set up");
                Runner.True(Who(a, Jar(cookie, null)) == null, "from now on the cookie alone is not enough");
                using (Key other = new Key()) Runner.True(a.RegisterKey(id, other.Spki) != null, "a second key cannot replace it (only the owner's Yes does that)");
                string n = a.NewNonce(id);
                string tok = a.Prove(id, n, k.Sign(id, n));
                Runner.Equal(id, Who(a, Jar(cookie, tok)), "it proves itself with its key");
            }
        }

        public static void Test_ReplacingAKey_NeedsTheOwnersYes_AndTheOldKeyDies()
        {
            List<string> notes = new List<string>();
            PhoneAccess a = Access(Runner.NewFolder("dk-rekey"), notes);
            using (Key oldKey = new Key())
            using (Key newKey = new Key())
            {
                string proof; string cookie = Pair(a, "Phone", oldKey.Spki, out proof); string id = Id(cookie);
                string shown = null; bool answer = false;
                a.ConfirmRekey = (name, shownNumber) => { shown = shownNumber; return answer; };
                string number, ticket;
                Runner.True(a.RekeyStart(id, "junk", out number, out ticket) != null, "a bad key is refused");
                Runner.True(a.RekeyStart("nobody", newKey.Spki, out number, out ticket) != null, "an unknown phone is refused");
                Runner.True(a.RekeyStart(id, newKey.Spki, out number, out ticket) == null && number.Length == 4 && ticket.Length == 32, "a request: a 4-digit number and a ticket");
                string dev, tok;
                Runner.True(!a.RekeyClaim("wrong-ticket", out dev, out tok), "an unknown ticket: no");
                Runner.True(!a.RekeyClaim(ticket, out dev, out tok) && shown == number, "the owner is shown the SAME number, says No: refused");
                Runner.True(!a.RekeyClaim(ticket, out dev, out tok), "and that ticket is spent");
                string n = a.NewNonce(id);
                Runner.True(a.Prove(id, n, oldKey.Sign(id, n)) != null, "after a No the old key still works");
                Runner.True(a.RekeyStart(id, newKey.Spki, out number, out ticket) != null, "asking again within a minute: told to wait (no prompt spam)");
                // a Yes (the cool-down is for a new request; clear it by using another phone's id space is not possible, so use the same ticket path with a fresh access)
                PhoneAccess b = Access(Runner.NewFolder("dk-rekey2"), notes);
                string p2; string c2 = Pair(b, "Phone", oldKey.Spki, out p2); string id2 = Id(c2);
                b.ConfirmRekey = (name, num) => true;
                Runner.True(b.RekeyStart(id2, newKey.Spki, out number, out ticket) == null, "request");
                Runner.True(b.RekeyClaim(ticket, out dev, out tok) && dev == id2 && tok != null, "a Yes: the key is replaced and a proof comes at once");
                Runner.Equal(id2, Who(b, Jar(c2, tok)), "the new proof opens the door");
                Runner.True(Who(b, Jar(c2, p2)) == null, "the proof of the OLD key was dropped");
                string m = b.NewNonce(id2);
                Runner.True(b.Prove(id2, m, oldKey.Sign(id2, m)) == null, "the old key no longer works");
                string m2 = b.NewNonce(id2);
                Runner.True(b.Prove(id2, m2, newKey.Sign(id2, m2)) != null, "the new key works");
            }
            PhoneAccess c = Access(Runner.NewFolder("dk-rekey3"), null);                       // no window available (the agent did not set one): always refused
            using (Key k = new Key())
            {
                string pr; string ck = Pair(c, "Phone", k.Spki, out pr);
                string num, tk, d, t2;
                Runner.True(c.RekeyStart(Id(ck), new Key().Spki, out num, out tk) == null && !c.RekeyClaim(tk, out d, out t2), "with no way to ask the owner, the answer is No");
            }
        }

        public static void Test_Keys_SurviveARestart_AndAreRemovedWithThePhone()
        {
            string dir = Runner.NewFolder("dk-keep");
            PhoneAccess a = Access(dir, null);
            using (Key k = new Key())
            {
                string proof; string cookie = Pair(a, "Phone", k.Spki, out proof); string id = Id(cookie);
                PhoneAccess b = Access(dir, null);
                Runner.True(b.DeviceHasKey(id), "the key is kept across a restart");
                Runner.True(Who(b, Jar(cookie, proof)) == null, "a proof is NOT kept across a restart (the phone just proves again)");
                string n = b.NewNonce(id); string tok = b.Prove(id, n, k.Sign(id, n));
                Runner.Equal(id, Who(b, Jar(cookie, tok)), "it does");
                Runner.True(b.Remove(id), "the owner removes the phone");
                Runner.True(Who(b, Jar(cookie, tok)) == null && !b.DeviceHasKey(id) && b.NewNonce(id) == null, "its cookie, its proof and its key are all dead");
            }
        }

        public static void Test_ARolledBackVelora_ReadsTheListAndIgnoresTheKey()
        {
            string dir = Runner.NewFolder("dk-rollback");
            PhoneAccess a = Access(dir, null);
            using (Key k = new Key())
            {
                string proof; string cookie = Pair(a, "Phone", k.Spki, out proof);
                string text = ReadList(a);
                string[] f = text.Split('\n')[0].Split('\t');
                Runner.True(f.Length == 7 && f[6].Length > 80, "the key is the 7th field");
                // what the 6.8.8 reader does: it uses fields 0-5 only
                Runner.True(f[0] == Id(cookie) && f[1] == "Phone" && f[5].Trim() == "0", "fields 0-5 are exactly the old ones");
            }
        }

        public static void Test_WrongPairingCode_LeavesOneLinePerMinute_AndStillStopsAfterFive()
        {
            List<string> notes = new List<string>();
            PhoneAccess a = Access(Runner.NewFolder("dk-pairnote"), notes);
            string match; a.StartPairing("127.0.0.1", out match);
            for (int i = 0; i < 4; i++) a.PairingNumber("wrong" + i);
            Thread.Sleep(300);
            int lines; lock (notes) lines = notes.FindAll(t => t.StartsWith("PAIR:")).Count;
            Runner.Equal(1, lines, "four wrong codes: one plain line (at most one a minute)");
            lock (notes) Runner.True(notes.Exists(t => t.StartsWith("PAIR:") && t.Contains("Nothing was allowed")), "it says nothing was allowed");
            a.PairingNumber("wrong4");
            Runner.True(a.PairingPaused, "the fifth wrong code still closes pairing for a minute (as before, for every source)");
        }

        public static void Test_TheDoor_KeyedPhoneNeedsItsProof_AndIsToldWhy()
        {
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            {
                VeloraServer server = ServerTests.NewServer(host);
                PhoneAccess a = Access(Runner.NewFolder("dk-door"), null); server.Phone = a;
                a.Addresses = () => new List<string> { "127.0.0.1" };
                using (Key k = new Key())
                {
                    try
                    {
                        string proof; string cookie = Pair(a, "Phone", k.Spki, out proof); string id = Id(cookie);
                        ServerTests.Reply r = Door(server, a, "GET", "/api/phone/me", Jar(cookie, proof), null);
                        Runner.True(r.Code == 200 && r.Body.Contains("\"paired\":true"), "cookie + proof: the phone is known: " + r.Code + r.Body);
                        r = Door(server, a, "GET", "/api/v1/status", Jar(cookie, null), null);
                        Runner.True(r.Code == 401 && r.Body.Contains("\"proof\":true") && !r.Body.Contains("unpaired"), "the cookie alone: 401 'prove yourself', not 'unpaired': " + r.Code + r.Body);
                        r = Door(server, a, "GET", "/api/device/state", Jar(cookie, null), null);
                        Runner.True(r.Code == 200 && r.Body.Contains("\"id\":\"" + id + "\"") && r.Body.Contains("\"keyed\":true") && r.Body.Contains("\"proven\":false"), "state: " + r.Body);
                        r = Door(server, a, "GET", "/api/device/state", null, null);
                        Runner.True(r.Code == 200 && r.Body.Contains("\"paired\":false") && !r.Body.Contains(id), "an unknown visitor learns nothing: " + r.Body);
                        // the whole conversation a page has
                        r = Door(server, a, "GET", "/api/device/challenge", Jar(cookie, null), null);
                        string nonce = System.Text.RegularExpressions.Regex.Match(r.Body, "\"nonce\":\"([0-9a-f]+)\"").Groups[1].Value;
                        Runner.True(r.Code == 200 && nonce.Length == 32, "challenge: " + r.Body);
                        r = Door(server, a, "POST", "/api/device/prove?n=" + nonce + "&s=" + Uri.EscapeDataString(k.Sign(id, nonce)), Jar(cookie, null), null);
                        string got = null; foreach (string line in r.Head.Split(new[] { "\r\n" }, StringSplitOptions.None)) if (line.StartsWith("Set-Cookie: sfproof=")) got = line.Substring("Set-Cookie: sfproof=".Length).Split(';')[0];
                        Runner.True(r.Code == 200 && got != null && r.Head.Contains("HttpOnly") && r.Head.Contains("Secure") && r.Head.Contains("SameSite=Strict"), "prove: a locked-down proof cookie: " + r.Head);
                        r = Door(server, a, "GET", "/api/v1/status", Jar(cookie, got), null);
                        Runner.True(r.Code == 200, "and with it the phone is in: " + r.Code + r.Body);
                        r = Door(server, a, "POST", "/api/device/prove?n=" + nonce + "&s=x", Jar(cookie, null), null);
                        Runner.True(r.Code == 403, "the same number again: refused");
                        r = Door(server, a, "POST", "/api/device/key?k=" + Uri.EscapeDataString(k.Spki), Jar(cookie, got), null);
                        Runner.True(r.Code == 409, "a second key: refused");
                        r = Door(server, a, "POST", "/api/device/rekey?k=" + Uri.EscapeDataString(k.Spki), Jar(cookie, null), "Origin-less");
                        Runner.True(r.Code == 404 || r.Code == 403, "a change from outside the page's own origin is not accepted: " + r.Code);
                        // stale proofs do not count as bad requests (they must never pause the phone's address)
                        for (int i = 0; i < 12; i++) Door(server, a, "GET", "/api/v1/status", Jar(cookie, null), null);
                        r = Door(server, a, "GET", "/api/v1/status", Jar(cookie, got), null);
                        Runner.True(r.Code == 200, "a dozen stale-proof requests did not pause the address: " + r.Code);
                    }
                    finally { server.Dispose(); }
                }
            }
        }

        public static void Test_DeviceKeys_SendNothingAnywhere()
        {
            string repo = Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", ".."));
            string c = File.ReadAllText(Path.Combine(repo, "core", "Phone.Keys.cs"));
            foreach (string banned in new[] { "HttpClient", "WebClient", "new Socket(", "Dns.", "new TcpClient(", "Ping(" })
                Runner.True(!c.Contains(banned), banned + " is not in Phone.Keys.cs");
            string j = File.ReadAllText(Path.Combine(repo, "app", "js", "core", "devicekey.js"));
            Runner.True(!System.Text.RegularExpressions.Regex.IsMatch(j, @"https?://"), "devicekey.js names no outside address");
            Runner.True(j.Contains("generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false,"), "the private half is made NOT extractable");
            Runner.True(!j.Contains("exportKey('pkcs8'") && !j.Contains("exportKey('jwk'") && !j.Contains("localStorage"), "the private half is never exported or put in plain storage");
        }

        // ---- helpers ----
        private static string ReadList(PhoneAccess a)
        {
            System.Reflection.FieldInfo f = typeof(PhoneAccess).GetField("dir", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            string dir = (string)f.GetValue(a);
            byte[] entropy = Encoding.UTF8.GetBytes("SecureFolder.Muse.Phone.v1");
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(dir, "devices.dat")), entropy, DataProtectionScope.CurrentUser));
        }

        /// <summary>One request through the phone door's real handler (the one the encrypted door uses). originless = send no Origin header.</summary>
        private static ServerTests.Reply Door(VeloraServer server, PhoneAccess phone, string method, string path, string cookieJar, string originless)
        {
            TcpListener l = new TcpListener(IPAddress.Parse("127.0.0.1"), 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            string self = "https://127.0.0.1:" + port;
            Thread t = new Thread(() => { try { using (TcpClient c = l.AcceptTcpClient()) using (NetworkStream ns = c.GetStream()) server.ServeRemote(ns, self, phone); } catch { } }) { IsBackground = true };
            t.Start();
            try
            {
                using (TcpClient c = new TcpClient("127.0.0.1", port))
                {
                    c.ReceiveTimeout = 30000;
                    NetworkStream ns = c.GetStream();
                    StringBuilder q = new StringBuilder();
                    q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: 127.0.0.1:").Append(port).Append("\r\nUser-Agent: test\r\n");
                    if (originless == null) q.Append("Origin: ").Append(self).Append("\r\nX-Velora: 1\r\n");
                    if (cookieJar != null) q.Append("Cookie: ").Append(cookieJar).Append("\r\n");
                    if (method == "POST") q.Append("Content-Length: 0\r\n");
                    q.Append("Connection: close\r\n\r\n");
                    byte[] head = Encoding.ASCII.GetBytes(q.ToString()); ns.Write(head, 0, head.Length);
                    MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                    string all = Encoding.UTF8.GetString(ms.ToArray());
                    int split = all.IndexOf("\r\n\r\n");
                    ServerTests.Reply r = new ServerTests.Reply { Head = all.Substring(0, split), Body = all.Substring(split + 4) };
                    r.Code = int.Parse(r.Head.Split(' ')[1]);
                    return r;
                }
            }
            finally { try { l.Stop(); } catch { } }
        }
    }
}
