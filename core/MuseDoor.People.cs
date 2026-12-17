// Velora 7.0.0 - MuseDoor.People.cs: PEOPLE INFO (PeopleInfo.cs) for the folder this gallery shows.
//   GET  /api/people            the table for the people the gallery shows from this folder now:
//                               { folder, canEdit, columns:[{id,name,type,options}], people:[...], rows:{person:{column:value}} }
//                               A person the gallery does not show (a folder or subfolder left out in Settings > Gallery folders) is not listed and not sent;
//                               what was written for them stays in the folder and returns when they are shown again.
//   POST /api/people/columns    body: one line per column "id <TAB> type <TAB> name <TAB> option|option" (id empty = a new column); replaces the list
//   POST /api/people/cells      body: one line per cell "person <TAB> column id (or _on) <TAB> value"; "" clears. Reply says how many were kept and how many did not fit.
// Changing anything is for the laptop only: a request that came in over a phone door is refused (a phone only reads). Fields in a body are
// escaped like the file: \t, \n and \\ .
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private readonly object peopleLock = new object();
        private PeopleInfo peopleInfo;

        private PeopleInfo PeopleGet()                                  // inside peopleLock
        {
            if (peopleInfo == null)
            {
                string t = store != null ? store.PeopleRead() : "";
                peopleInfo = t.Length > 0 ? PeopleInfo.Parse(t) : PeopleInfo.Defaults();
            }
            return peopleInfo;
        }

        private List<string> PeopleShown()
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> list = new List<string>();
            lock (scanLock) foreach (Photo p in photos) if (!p.Gone && !string.IsNullOrEmpty(p.Muse) && seen.Add(p.Muse)) list.Add(p.Muse);
            return list;
        }

        private void PeopleReply(Stream s, HttpReq r, bool keep)
        {
            List<string> shown = PeopleShown();
            string json;
            lock (peopleLock) json = PeopleGet().ToJson(shown, !r.Remote, folderName);
            JsonReply(s, r, 200, json, keep);
        }

        private void PeopleChange(Stream s, HttpReq r, bool keep)
        {
            if (r.Remote) { JsonReply(s, r, 403, "{\"error\":\"People info is changed on the laptop. A phone only reads it.\"}", keep); return; }
            if (store == null) { JsonReply(s, r, 503, "{\"error\":\"People info is not available.\"}", keep); return; }
            if (r.Body.Length > 1500000) { JsonReply(s, r, 413, "{\"error\":\"That is too much to paste at once.\"}", keep); return; }
            string body = Encoding.UTF8.GetString(r.Body);
            List<string> shown = PeopleShown();
            HashSet<string> ok = new HashSet<string>(shown, StringComparer.Ordinal);
            int set = 0, bad = 0;
            string json;
            lock (peopleLock)
            {
                PeopleInfo p = PeopleGet();
                string backup = p.Serialize();
                if (r.Path == "/api/people/columns")
                {
                    List<string[]> defs = new List<string[]>();
                    foreach (string line in body.Split('\n'))
                    {
                        if (line.Trim().Length == 0) continue;
                        string[] q = line.TrimEnd('\r').Split('\t');
                        if (q.Length < 3) { JsonReply(s, r, 400, "{\"error\":\"That column list is not valid.\"}", keep); return; }
                        defs.Add(new string[] { PeopleInfo.Unescape(q[0]), PeopleInfo.Unescape(q[1]), PeopleInfo.Unescape(q[2]), q.Length > 3 ? PeopleInfo.Unescape(q[3]) : "" });
                    }
                    if (!p.SetColumns(defs)) { peopleInfo = PeopleInfo.Parse(backup); JsonReply(s, r, 400, "{\"error\":\"That column list is not valid.\"}", keep); return; }
                }
                else if (r.Path == "/api/people/cells")
                {
                    foreach (string line in body.Split('\n'))
                    {
                        if (line.Trim().Length == 0) continue;
                        string[] q = line.TrimEnd('\r').Split('\t');
                        if (q.Length != 3) { bad++; continue; }
                        string who = PeopleInfo.Unescape(q[0]);
                        if (!ok.Contains(who)) { bad++; continue; }            // only people the gallery shows now
                        if (p.SetCell(who, PeopleInfo.Unescape(q[1]), PeopleInfo.Unescape(q[2]))) set++; else bad++;
                    }
                }
                else { JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
                if (!store.PeopleWrite(p.Serialize())) { peopleInfo = PeopleInfo.Parse(backup); JsonReply(s, r, 503, "{\"error\":\"The folder could not be written just now.\"}", keep); return; }
                json = p.ToJson(shown, true, folderName);
            }
            JsonReply(s, r, 200, "{\"ok\":true,\"set\":" + set + ",\"rejected\":" + bad + ",\"table\":" + json + "}", keep);
        }
    }
}
