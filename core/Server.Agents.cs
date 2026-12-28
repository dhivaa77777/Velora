// Velora 7.3.0 - Server.Agents.cs: the agents, for this PC's own window only (never a phone, never another computer):
//   GET  /api/v1/agents                 the nine agents (on / off) and what each has to say now (AgentBoard.cs)
//   POST /api/v1/agents/set?id=&on=1|0  switch one on or off
//   POST /api/v1/agents/press?id=&n=&b= press a button of its notice
using System.IO;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        private void AgentsApi(HttpReq r, Stream s, bool keep, string kind, string p)
        {
            if (kind == "phone" || r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
            if (p == "/agents" && r.Method != "POST") { Http.JsonReply(s, r, 200, AgentBoard.Json(), keep); return; }
            if (p == "/agents/set" && r.Method == "POST")
            {
                string id = Http.Arg(r, "id");
                if (!AgentBoard.Known(id)) { Http.JsonReply(s, r, 404, "{\"error\":\"There is no such agent.\"}", keep); return; }
                AgentBoard.Set(id, Http.Arg(r, "on") == "1");
                Http.JsonReply(s, r, 200, AgentBoard.Json(), keep);
                return;
            }
            if (p == "/agents/press" && r.Method == "POST")
            {
                long n;
                string said = long.TryParse(Http.Arg(r, "n"), out n) ? AgentBoard.Press(Http.Arg(r, "id"), n, Http.Arg(r, "b")) : null;
                if (said == null) Http.JsonReply(s, r, 410, "{\"error\":\"That offer is no longer there.\"}", keep);
                else Http.JsonReply(s, r, 200, AgentBoard.Json(), keep);
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"Not found.\"}", keep);
        }
    }
}
