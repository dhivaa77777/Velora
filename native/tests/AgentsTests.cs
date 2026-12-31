// Velora (native) - AgentsTests.cs: VeloraClient.ParseAgents against the exact JSON shape GET /api/v1/agents sends
// (see app/js/core/agents.js and core/AgentBoard.cs).
using System.Collections.Generic;

namespace VeloraNativeTests
{
    public static class AgentsTests
    {
        public static void Test_AgentsAndNotices()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"agents\":[{\"id\":\"dup\",\"name\":\"Duplicates\",\"what\":\"Finds photos you kept twice\",\"on\":true}," +
                "{\"id\":\"rest\",\"name\":\"Rest\",\"what\":\"Locks a folder after a while\",\"on\":false}]," +
                "\"notices\":[{\"agent\":\"dup\",\"id\":\"n1\",\"text\":\"12 duplicates found\",\"detail\":\"in Personal\"," +
                "\"buttons\":[{\"id\":\"#/vault/f1\",\"label\":\"Look\"},{\"id\":\"dismiss\",\"label\":\"Dismiss\"}]}]}");
            VeloraNative.AgentsResult r = VeloraNative.VeloraClient.ParseAgents(d);
            Assert.Equal(2, r.Agents.Count, "agent count");
            Assert.Equal("Duplicates", r.Agents[0].Name, "first agent name");
            Assert.True(r.Agents[0].On, "first agent on");
            Assert.True(!r.Agents[1].On, "second agent off");
            Assert.Equal(1, r.Notices.Count, "notice count");
            Assert.Equal("12 duplicates found", r.Notices[0].Text, "notice text");
            Assert.Equal(2, r.Notices[0].Buttons.Count, "notice button count");
            Assert.Equal("dismiss", r.Notices[0].Buttons[1].Id, "second button id");
        }

        public static void Test_NoNoticesIsEmptyNotNull()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject("{\"agents\":[],\"notices\":[]}");
            VeloraNative.AgentsResult r = VeloraNative.VeloraClient.ParseAgents(d);
            Assert.Equal(0, r.Agents.Count, "agent count");
            Assert.Equal(0, r.Notices.Count, "notice count");
        }
    }
}
