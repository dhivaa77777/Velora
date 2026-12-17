// Velora 6.8.9 - core/Phone.Keys.cs: DEVICE KEYS (step D of docs/HOME-WIFI-PLAN.md, layer L7) and the pairing notice (L8).
//
// What it adds: when a phone pairs, its page makes a key pair that can NOT be copied out of the phone (WebCrypto, non-extractable) and
// sends only the PUBLIC half. Later the phone proves it still holds the private half by signing a fresh number from the laptop; the laptop
// then gives it a short "proof" cookie (45 minutes). A phone that has a key needs BOTH cookies, so a stolen long-lived cookie alone opens
// nothing, and the thief cannot renew the proof. A phone with no key (paired before this version, or a browser without WebCrypto) works
// exactly as before: nothing is ever locked out. Only the public half is kept here (in devices.dat as a 7th column that older versions ignore).
// Replacing a key (a phone whose browser lost its key) needs the owner's Yes on the laptop with the same 4-digit comparison as pairing.
// Local only: nothing here connects anywhere; the signature check is plain arithmetic on this PC.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class PhoneAccess
    {
        private const string ProofCookie = "sfproof";
        /// <summary>How long a proof lasts. The phone renews it by itself with its key long before this (every 20 minutes while the page is open).</summary>
        public static readonly TimeSpan ProofLife = TimeSpan.FromMinutes(45);
        private static readonly TimeSpan NonceLife = TimeSpan.FromSeconds(60);

        private sealed class Proof { public string Id; public DateTime Until; }
        private sealed class Nonce { public string Id; public DateTime Until; }
        private sealed class Rekey { public string Id, Spki, Match; public DateTime Until; public bool Claimed; }
        private readonly Dictionary<string, Proof> proofs = new Dictionary<string, Proof>();
        private readonly Dictionary<string, Nonce> nonces = new Dictionary<string, Nonce>();
        private readonly Dictionary<string, Rekey> rekeys = new Dictionary<string, Rekey>();
        private readonly Dictionary<string, DateTime> lastRekey = new Dictionary<string, DateTime>();
        private readonly List<DateTime> badProofs = new List<DateTime>();

        /// <summary>Asks the owner (on the laptop) to replace a phone's key: (phone name, 4-digit number) -> Yes / No. Set by the agent; null = always refused.</summary>
        public Func<string, string, bool> ConfirmRekey;
        /// <summary>One plain line for the activity log (no names of phones, networks or files).</summary>
        public Action<string> KeyNote;
        /// <summary>One plain line when a wrong pairing code was tried (at most one a minute).</summary>
        public Action<string> PairNote;
        private DateTime lastPairNote = DateTime.MinValue;

        // The only key kind accepted: ECDSA on curve P-256, as WebCrypto exports it ("spki", 91 bytes: this fixed head, 0x04, X, Y).
        private static readonly byte[] SpkiHead = { 0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x02, 0x01, 0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04 };

        /// <summary>True when the text is a P-256 public key in SubjectPublicKeyInfo form (base64). Nothing else is ever stored.</summary>
        internal static bool ValidSpki(string b64, out ECParameters p)
        {
            p = default(ECParameters);
            if (string.IsNullOrEmpty(b64) || b64.Length > 200) return false;
            byte[] b;
            try { b = Convert.FromBase64String(b64.Trim()); } catch (FormatException) { return false; }
            if (b.Length != SpkiHead.Length + 64) return false;
            for (int i = 0; i < SpkiHead.Length; i++) if (b[i] != SpkiHead[i]) return false;
            byte[] x = new byte[32], y = new byte[32];
            Array.Copy(b, SpkiHead.Length, x, 0, 32); Array.Copy(b, SpkiHead.Length + 32, y, 0, 32);
            p = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = x, Y = y } };
            try { using (ECDsa e = ECDsa.Create(p)) { return e != null; } } catch (Exception) { return false; }       // a point that is not on the curve is refused here
        }

        /// <summary>What the phone signs to prove itself: fixed words, its own id, and the laptop's fresh number.</summary>
        internal static byte[] ProofBytes(string deviceId, string nonce) { return Encoding.UTF8.GetBytes("velora-prove-v1|" + deviceId + "|" + nonce); }

        public bool DeviceHasKey(string id)
        {
            if (id == null) return false;
            lock (sync) { PhoneDevice d = devices.Find(x => x.Id == id); return d != null && !string.IsNullOrEmpty(d.PublicKey); }
        }

        /// <summary>The phone a request belongs to: its long cookie must be valid AND, when the phone has a key, so must its proof cookie.
        /// <paramref name="cookieDevice"/> is the phone the long cookie names even when the proof is missing (so the page can be told to prove itself).</summary>
        public string DeviceFromRequest(string cookie, out string cookieDevice)
        {
            string who = DeviceFromCookie(cookie);
            cookieDevice = who;
            if (who == null) return null;
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == who);
                if (d == null) { cookieDevice = null; return null; }
                if (string.IsNullOrEmpty(d.PublicKey)) return who;                          // no key yet: the old way, exactly as before
            }
            string tok = CookieValue(cookie, ProofCookie);
            if (tok == null || tok.Length > 128) return null;
            string h = Sha(tok);
            lock (sync) { Proof p; if (proofs.TryGetValue(h, out p) && p.Id == who && DateTime.UtcNow < p.Until) return who; }
            return null;
        }

        private static string CookieValue(string cookie, string name)
        {
            if (string.IsNullOrEmpty(cookie)) return null;
            foreach (string part in cookie.Split(';'))
            {
                string p = part.Trim();
                if (p.StartsWith(name + "=", StringComparison.Ordinal)) return p.Substring(name.Length + 1);
            }
            return null;
        }

        public static string ProofCookieHeader(string token)
        {
            return "Set-Cookie: " + ProofCookie + "=" + token + "; Path=/; Max-Age=" + (int)ProofLife.TotalSeconds + "; Secure; HttpOnly; SameSite=Strict";
        }

        /// <summary>A phone that has no key yet sends the public half of the key it just made. Only once per phone. Null = done, otherwise the reason.</summary>
        public string RegisterKey(string id, string spki)
        {
            ECParameters p;
            if (!ValidSpki(spki, out p)) return "That is not a key Velora accepts.";
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return "This phone is not remembered.";
                if (!string.IsNullOrEmpty(d.PublicKey)) return "This phone already has a key.";
                d.PublicKey = spki.Trim(); SaveDevices();
            }
            Say(KeyNote, "A paired phone set up its device key (it now proves itself with it; a copied cookie alone is no longer enough).");
            return null;
        }

        /// <summary>A fresh number for a phone that has a key to sign (60 seconds, used once). Null when it has no key or too many are waiting.</summary>
        public string NewNonce(string id)
        {
            lock (sync)
            {
                if (!DeviceHasKey(id)) return null;
                DateTime now = DateTime.UtcNow;
                foreach (string k in new List<string>(nonces.Keys)) if (now > nonces[k].Until) nonces.Remove(k);
                badProofs.RemoveAll(t => now - t > TimeSpan.FromMinutes(1));
                if (nonces.Count >= 200 || badProofs.Count >= 20) return null;
                string n = Hex(Random(16));
                nonces[n] = new Nonce { Id = id, Until = now + NonceLife };
                return n;
            }
        }

        /// <summary>The phone's answer: its signature (base64, 64 bytes) over ProofBytes. Returns the proof cookie value, or null.</summary>
        public string Prove(string id, string nonce, string sigB64)
        {
            string spki;
            lock (sync)
            {
                Nonce n;
                if (string.IsNullOrEmpty(nonce) || !nonces.TryGetValue(nonce, out n)) return null;
                nonces.Remove(nonce);                                                         // used once, right or wrong
                if (n.Id != id || DateTime.UtcNow > n.Until) return null;
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null || string.IsNullOrEmpty(d.PublicKey)) return null;
                spki = d.PublicKey;
            }
            bool ok = false;
            try
            {
                byte[] sig = Convert.FromBase64String((sigB64 ?? "").Trim());
                ECParameters p;
                if (sig.Length == 64 && ValidSpki(spki, out p)) using (ECDsa e = ECDsa.Create(p)) ok = e.VerifyData(ProofBytes(id, nonce), sig, HashAlgorithmName.SHA256);
            }
            catch (Exception) { ok = false; }
            if (!ok)
            {
                lock (sync) badProofs.Add(DateTime.UtcNow);
                Say(KeyNote, "A phone's device-key proof was refused (the signature did not match). Nothing was allowed.");
                return null;
            }
            return IssueProof(id);
        }

        /// <summary>Gives a phone a proof cookie. Called after a good signature, and right after the owner said Yes to a new key.</summary>
        internal string IssueProof(string id)
        {
            string token = Hex(Random(32));
            lock (sync)
            {
                DateTime now = DateTime.UtcNow;
                foreach (string k in new List<string>(proofs.Keys)) if (now > proofs[k].Until) proofs.Remove(k);
                if (proofs.Count >= 500) return null;
                proofs[Sha(token)] = new Proof { Id = id, Until = now + ProofLife };
            }
            return token;
        }

        private void DropProofs(string id)                                               // inside sync
        {
            foreach (string k in new List<string>(proofs.Keys)) if (proofs[k].Id == id) proofs.Remove(k);
        }

        /// <summary>A phone that has a key but lost it (its browser cleared the saved data) asks for a NEW key. The owner is asked on the laptop with the
        /// same 4-digit number as in pairing. Returns null and the number + ticket, or the reason.</summary>
        public string RekeyStart(string id, string spki, out string number, out string ticket)
        {
            number = ""; ticket = "";
            ECParameters p;
            if (!ValidSpki(spki, out p)) return "That is not a key Velora accepts.";
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return "This phone is not remembered.";
                DateTime now = DateTime.UtcNow, last;
                if (lastRekey.TryGetValue(id, out last) && now - last < TimeSpan.FromSeconds(60)) return "Wait a minute before asking again.";
                lastRekey[id] = now;
                foreach (string k in new List<string>(rekeys.Keys)) if (now > rekeys[k].Until || rekeys[k].Id == id) rekeys.Remove(k);
                if (rekeys.Count >= 20) return "Too many requests are waiting.";
                ticket = Hex(Random(16));
                number = (BitConverter.ToUInt16(Random(2), 0) % 9000 + 1000).ToString();
                rekeys[ticket] = new Rekey { Id = id, Spki = spki.Trim(), Match = number, Until = now.AddMinutes(5) };
            }
            Say(KeyNote, "A paired phone asked for a NEW device key (its old one is gone). The laptop will ask you.");
            return null;
        }

        /// <summary>Waits for the owner's answer on the laptop. True = the key was replaced and the phone may take a proof cookie (<paramref name="proof"/>).</summary>
        public bool RekeyClaim(string ticket, out string deviceId, out string proof)
        {
            deviceId = null; proof = null;
            Rekey r; string name;
            lock (sync)
            {
                if (string.IsNullOrEmpty(ticket) || !rekeys.TryGetValue(ticket, out r) || r.Claimed || DateTime.UtcNow > r.Until) return false;
                r.Claimed = true;
                PhoneDevice d = devices.Find(x => x.Id == r.Id);
                if (d == null) { rekeys.Remove(ticket); return false; }
                name = d.Name;
            }
            Func<string, string, bool> ask = ConfirmRekey;
            bool yes = false;
            try { yes = ask != null && ask(name, r.Match); } catch (Exception ex) { Diag.Note("Phone.Keys", ex); }
            lock (sync)
            {
                rekeys.Remove(ticket);
                PhoneDevice d = devices.Find(x => x.Id == r.Id);
                if (!yes || d == null || DateTime.UtcNow > r.Until.AddMinutes(3)) return false;
                d.PublicKey = r.Spki; DropProofs(d.Id); SaveDevices();
                deviceId = d.Id;
            }
            proof = IssueProof(deviceId);
            Say(KeyNote, "You allowed a phone to replace its device key.");
            return proof != null;
        }

        /// <summary>6.8.9: pairing with a key. The phone sends the public key it made for this pairing; the owner's Yes covers it.</summary>
        public string Claim(string code, string phoneName, string spki, out string proof)
        {
            proof = null;
            string cookie = Claim(code, phoneName, spki);
            if (cookie == null) return null;
            string id = cookie.Substring(0, cookie.IndexOf('.'));
            if (DeviceHasKey(id)) proof = IssueProof(id);
            return cookie;
        }

        private static void Say(Action<string> to, string line)
        {
            if (to == null) return;
            ThreadPool.QueueUserWorkItem(_ => { try { to(line); } catch (Exception ex) { Diag.Note("Phone.Keys", ex); } });
        }

        // L8: a wrong or expired pairing code leaves one plain line on the laptop (at most one a minute); the budget of five and the one-minute stop already exist.
        private void NoteWrongPairing(int inFiveMinutes)                                 // inside sync
        {
            DateTime now = DateTime.UtcNow;
            if (now - lastPairNote < TimeSpan.FromMinutes(1)) return;
            lastPairNote = now;
            Say(PairNote, "A wrong or expired pairing code was tried on the phone door (" + inFiveMinutes + " in the last five minutes). Nothing was allowed.");
        }
    }
}
