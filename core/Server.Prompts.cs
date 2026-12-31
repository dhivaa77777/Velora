// Velora - Server.Prompts.cs (5.0: split out of Server.cs by responsibility - the code is unchanged)
// The native-question broker: a page asks, Velora asks the owner in a native window, only the asker reads the answer.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        // ---- prompts ----

        private void AskSession(HttpReq r, Stream s, bool keep, string kind)
        {
            if (r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Phones are let in by pairing.\"}", keep); return; }
            if (kind != null) { Http.JsonReply(s, r, 200, "{\"state\":\"allowed\",\"already\":true}", keep); return; }
            lock (gate)
            {
                if (DateTime.UtcNow < sessionAskAfter) { Http.JsonReply(s, r, 429, "{\"error\":\"Velora said no a moment ago. Try again in a few seconds.\"}", keep); return; }
                foreach (VeloraPrompt w in prompts.Values)
                    if (w.Kind == "session" && w.State == "waiting") { Http.JsonReply(s, r, 409, "{\"error\":\"Another window is already asking.\"}", keep); return; }
            }
            VeloraPrompt pr = NewPrompt("session", null, null);
            pr.Secret = Http.RandomHex(24);
            Start(pr, r, s, keep, true);
        }

        private void AskOther(HttpReq r, Stream s, bool keep, string kind, Session ses)
        {
            string k = Http.Arg(r, "kind");
            if (Array.IndexOf(Kinds, k) < 0) { Http.JsonReply(s, r, 400, "{\"error\":\"unknown kind\"}", keep); return; }
            // on a phone Velora shows; changing the vault is done on the laptop (passwords are typed there anyway)
            if (r.Remote && k != "open") { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
            string folder = Http.Arg(r, "folder");
            if (r.Remote && (phone == null || !phone.IsShared(folder))) { Http.JsonReply(s, r, 403, "{\"error\":\"This folder is not shared with phones. Choose it on the laptop: Velora → Devices.\"}", keep); return; }
            bool needsFolder = k != "protect" && k != "kit" && !k.StartsWith("beam-") && k != "music-add" && k != "atelier-folder" && k != "rejector-unblock" && k != "home-mark" && k != "master";
            if (folder.Length > 0 && folder.Length != 16 || needsFolder && folder.Length == 0) { Http.JsonReply(s, r, 400, "{\"error\":\"Choose a folder.\"}", keep); return; }
            if (folder.Length == 0) folder = null;
            VeloraPrompt pr = NewPrompt(k, folder, ses != null ? ses.Token : null);
            pr.Device = r.Remote ? r.Device : null;
            if (k == "home-mark") pr.Info = Http.Arg(r, "name");                                            // 6.8.10: which connected network (the answer is asked in a native window)
            if (k == "master") pr.Info = Http.Arg(r, "action");                                            // 7.0.0: "set" (also change) or "clear" - the passwords are typed in a native window
            if (k == "rejector-unblock") pr.Info = Http.Arg(r, "entry");                          // 6.8.6: which entry of the owner's list (the answer is asked in a native window)
            if (k == "beam-open") pr.Info = Http.Arg(r, "sub");                                  // 7.6.3: which Inbox subfolder to open (re-checked before use - see Agent.Beam.cs)
            Start(pr, r, s, keep, false);
        }

        /// <summary>What a page may ask for (each one is a native Velora window; passwords are typed there).</summary>
        public static readonly string[] Kinds = { "open", "explorer", "browse", "options", "password", "recovery", "kit", "activity", "remove", "protect", "settings", "check", "master", "beam-inbox", "beam-pick", "beam-open", "music-add", "atelier-folder", "rejector-unblock", "home-mark" };

        private VeloraPrompt NewPrompt(string kind, string folder, string owner)
        {
            VeloraPrompt pr = new VeloraPrompt { Id = Http.RandomHex(12), Kind = kind, FolderId = folder, Owner = owner };
            lock (gate)
            {
                List<string> old = new List<string>();
                foreach (KeyValuePair<string, VeloraPrompt> kv in prompts) if (kv.Value.Created < DateTime.UtcNow.AddMinutes(-10)) old.Add(kv.Key);
                foreach (string o in old) { prompts[o].Finish("cancelled", "Too old."); prompts.Remove(o); }
                prompts[pr.Id] = pr;
            }
            return pr;
        }

        private void Start(VeloraPrompt pr, HttpReq r, Stream s, bool keep, bool withSecret)
        {
            string err;
            try { err = host.Ask(pr); } catch (Exception ex) { err = ex.Message; }
            if (err != null)
            {
                lock (gate) prompts.Remove(pr.Id);
                Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(err) + "}", keep);
                return;
            }
            Http.JsonReply(s, r, 202, "{\"id\":\"" + pr.Id + "\",\"state\":\"waiting\"" + (withSecret ? ",\"secret\":\"" + pr.Secret + "\"" : "") + "}", keep);
        }

        private void PromptReply(HttpReq r, Stream s, bool keep, Session ses, string id)
        {
            VeloraPrompt pr;
            lock (gate) prompts.TryGetValue(id, out pr);
            // only the asker may read the answer: its session, or (for "let me in") the secret only that page got
            bool mine = pr != null && (pr.Kind == "session" ? Http.SameSecret(pr.Secret, Http.Arg(r, "secret"))
                                                            : ses != null && Http.SameSecret(pr.Owner, ses.Token) || (r.Remote && pr.Device != null && pr.Device == r.Device));
            if (!mine) { Http.JsonReply(s, r, 404, "{\"error\":\"No such question.\"}", keep); return; }
            int wait; int.TryParse(Http.Arg(r, "wait"), out wait);
            if (wait > 0) pr.Wait(Math.Min(wait, 25) * 1000);
            string state = pr.State;
            StringBuilder sb = new StringBuilder("{\"id\":\"").Append(pr.Id).Append("\",\"kind\":").Append(Http.Json(pr.Kind)).Append(",\"state\":").Append(Http.Json(state));
            if (pr.Message.Length > 0) sb.Append(",\"message\":").Append(Http.Json(pr.Message));
            if (state != "waiting" && pr.Data != null) sb.Append(",\"data\":").Append(pr.Data);
            if (state != "waiting")
            {
                if (pr.Kind == "session" && state == "allowed")
                {
                    if (pr.Ticket == null) pr.Ticket = NewEntry("browser");
                    sb.Append(",\"enter\":").Append(Http.Json("/enter?t=" + pr.Ticket));
                }
                if (pr.Kind == "session" && state == "refused") lock (gate) sessionAskAfter = DateTime.UtcNow.AddSeconds(10);
                lock (gate) prompts.Remove(pr.Id);                    // an answer is read once
            }
            Http.JsonReply(s, r, 200, sb.Append('}').ToString(), keep);
        }
    }
}
