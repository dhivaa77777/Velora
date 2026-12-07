// SecureFolder - MuseDoor.Gate.cs
// Part of class MuseDoor: the app (PWA) side.
//
// Muse can be installed as an app (Edge/Chrome: "Install"), which gives it a desktop / Start-menu icon and its own
// window. An installed app always starts at http://127.0.0.1:8765/, so something must answer there even when no
// folder is open. That is the GATE: a MuseDoor with no folder. It serves ONLY the app frame (page code, styles,
// icons, manifest, service worker - never a photo or a name from inside a folder) and lets the app ask SecureFolder
// to open Muse:
//   GET  /api/state                   {"mode":"gate"} or {"mode":"door","folder":...,"in":true/false}
//   (Velora: listing folders and asking to open one moved to the server's /api/v1 - with a session only)
// 5.0.3 (review problem 8): the old claim-ticket handshake (/api/claim, /open?t=) is gone - nothing handed out tickets any more since
// Velora's server took over sign-in (one-time entry links + session cookies, Server.Sessions.cs), so it could never succeed.
// The password is always typed into Velora's own window, never into the page. Other websites cannot call these: a custom header (X-Muse) cannot
// be sent cross-site without a preflight, which this server never answers, and POSTs must come from this origin.
using System;
using System.IO;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private readonly bool gate;

        public bool IsGate { get { return gate; } }

        /// <summary>A door with no folder: the always-on answer at 127.0.0.1:8765 for the installed app.</summary>
        public static MuseDoor CreateGate(string appDir) { return new MuseDoor(appDir); }

        private MuseDoor(string appDir)
        {
            gate = true;
            this.appDir = appDir;
            root = null;
            folderName = "";
            byte[] k = new byte[32];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
            key = Hex(k);                                                  // never handed out: the gate has nothing to unlock
        }

        /// <summary>
        /// The routes that work without the session key (in the gate AND in an open door): the app frame and /api/state.
        /// Returns true when it answered.
        /// </summary>
        private bool PublicRoute(HttpReq r, Stream s, bool keep)
        {
            string p = r.Path;
            if (r.Method != "POST")
            {
                if (p == "/" || p == "/index.html") { App(s, r, "index.html", keep); return true; }
                if (p.StartsWith("/app/")) { App(s, r, p.Substring(5), keep); return true; }
                if (p == "/manifest.webmanifest") { App(s, r, "manifest.webmanifest", keep); return true; }
                if (p == "/sw.js") { App(s, r, "sw.js", keep); return true; }
                if (p == "/favicon.ico") { App(s, r, "icons/favicon-32.png", keep); return true; }
                if (p == "/api/state")
                {
                    string st = gate ? "{\"mode\":\"gate\"}" : "{\"mode\":\"door\",\"folder\":" + Json(folderName) + ",\"in\":" + (Authorized(r) ? "true" : "false") + "}";
                    JsonReply(s, r, 200, st, keep); return true;
                }
                return false;
            }
            return false;
        }
    }
}
