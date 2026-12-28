// Velora - MuseDoor.Atelier.cs (7.2.0): the door an Atelier video comes in by - the laptop's own window only, with a session.
// What is kept, where and under which name is the Atelier engine's business (AtelierEngine.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        /// <summary>POST /api/atelier/faces?w=W&amp;h=H (body = the photo in grey, one byte a dot): where its faces are. Nothing is kept.</summary>
        private void AtelierFaces(Stream s, HttpReq r, bool keep)
        {
            if (r.Remote) { JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
            int w, h;
            if (!int.TryParse(Arg(r, "w"), out w) || !int.TryParse(Arg(r, "h"), out h) || w < 16 || h < 16 || w > 4096 || h > 4096 || r.Body == null || r.Body.Length != w * h)
            { JsonReply(s, r, 400, "{\"error\":\"Not a picture.\"}", keep); return; }
            List<int[]> faces = FaceFinder.Find(r.Body, w, h);
            StringBuilder b = new StringBuilder("{\"faces\":");
            if (faces == null) b.Append("null");
            else
            {
                b.Append('[');
                for (int i = 0; i < faces.Count; i++) b.Append(i > 0 ? "," : "").Append('[').Append(faces[i][0]).Append(',').Append(faces[i][1]).Append(',').Append(faces[i][2]).Append(',').Append(faces[i][3]).Append(']');
                b.Append(']');
            }
            JsonReply(s, r, 200, b.Append('}').ToString(), keep);
        }

        /// <summary>The root of another protected folder, only while it is open (null: locked or unknown). Set by the agent.</summary>
        public Func<string, string> OpenFolder;
        /// <summary>A line for this folder's activity (title, detail). Set by the agent.</summary>
        public Action<string, string> Note;

        /// <summary>POST /api/atelier?muse=Name&amp;style=oil&amp;ext=mp4 (body = the video), and where the user said: &amp;folder=ID (a protected
        /// folder that is open) or &amp;to=path (any ordinary folder). check=1 with to= only asks whether that path will do.</summary>
        private void AtelierSave(Stream s, HttpReq r, bool keep)
        {
            if (r.Remote) { JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
            string to = AtelierEngine.CleanPath(Arg(r, "to")), other = Arg(r, "folder");
            if (Arg(r, "check") == "1")
            {
                string why = AtelierEngine.CheckOutside(to);
                if (why != null) JsonReply(s, r, 400, "{\"error\":" + Json(why) + "}", keep); else JsonReply(s, r, 200, "{\"ok\":true}", keep);
                return;
            }
            string name, where;
            try
            {
                string muse = Safe(Path.GetFileName(Arg(r, "muse")));
                if (to.Length > 0)
                {
                    name = AtelierEngine.KeepIn(to, muse, Arg(r, "style"), Arg(r, "ext"), r.Body);
                    where = Path.GetFullPath(to);
                    if (Note != null) Note("Atelier: video saved outside the protected folder", name + "\nTo: " + where);
                }
                else
                {
                    string into = root;
                    if (other.Length > 0 && other != Http.FolderId(root))
                    {
                        into = OpenFolder == null ? null : OpenFolder(other);
                        if (into == null) { JsonReply(s, r, 409, "{\"error\":\"That protected folder is locked. Open it first.\"}", keep); return; }
                    }
                    name = AtelierEngine.Keep(into, muse, Arg(r, "style"), Arg(r, "ext"), r.Body);
                    where = AtelierEngine.VideoFolder;
                }
            }
            catch (InvalidDataException ex) { JsonReply(s, r, 400, "{\"error\":" + Json(ex.Message) + "}", keep); return; }
            catch (Exception ex) { JsonReply(s, r, 500, "{\"error\":" + Json("Could not save it: " + ex.Message) + "}", keep); return; }
            JsonReply(s, r, 200, "{\"ok\":true,\"name\":" + Json(name) + ",\"folder\":" + Json(where) + "}", keep);
        }
    }
}
