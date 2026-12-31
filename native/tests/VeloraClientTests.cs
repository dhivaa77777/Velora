// Velora (native) - tests\VeloraClientTests.cs: the port-discovery logic, tested against made-up lines only
// (never a real ports.txt file), the same way Ports.cs's own Parse() is tested in tests\core.
using VeloraNative;

namespace VeloraNativeTests
{
    public static class VeloraClientTests
    {
        public static void Test_ReadsAppLine()
        {
            Assert.Equal(9100, VeloraClient.ReadAppPort(new[] { "app=9100", "phone=9101" }), "a normal ports.txt");
        }

        public static void Test_IgnoresSpacingAndCase()
        {
            Assert.Equal(9100, VeloraClient.ReadAppPort(new[] { "  APP = 9100  " }), "spacing and case should not matter");
        }

        public static void Test_FallsBackWhenMissing()
        {
            Assert.Equal(0, VeloraClient.ReadAppPort(new[] { "phone=9101" }), "no app line at all");
        }

        public static void Test_FallsBackWhenOutOfRange()
        {
            Assert.Equal(0, VeloraClient.ReadAppPort(new[] { "app=80" }), "below 1024 is refused, like Ports.cs");
            Assert.Equal(0, VeloraClient.ReadAppPort(new[] { "app=70000" }), "above 65535 is refused");
        }

        public static void Test_FallsBackOnEmptyFile()
        {
            Assert.Equal(0, VeloraClient.ReadAppPort(new string[0]), "an empty file");
        }
    }
}
