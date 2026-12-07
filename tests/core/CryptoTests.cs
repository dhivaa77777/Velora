// Velora - tests/core/CryptoTests.cs: password hashing and authenticated encryption.
using System;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class CryptoTests
    {
        public static void Test_SealOpen_RoundTrip()
        {
            byte[] key = Crypto.RandomBytes(32), msg = Encoding.UTF8.GetBytes("the veiled glow ♥");
            Runner.Equal(Encoding.UTF8.GetString(msg), Encoding.UTF8.GetString(Crypto.Open(Crypto.Seal(msg, key), key)), "round trip");
        }

        public static void Test_Open_RejectsTampering()
        {
            byte[] key = Crypto.RandomBytes(32), sealedData = Crypto.Seal(Encoding.UTF8.GetBytes("secret"), key);
            sealedData[sealedData.Length / 2] ^= 1;
            Runner.Throws(() => Crypto.Open(sealedData, key), "a changed byte must be detected");
        }

        public static void Test_Open_RejectsWrongKey()
        {
            byte[] sealedData = Crypto.Seal(Encoding.UTF8.GetBytes("secret"), Crypto.RandomBytes(32));
            Runner.Throws(() => Crypto.Open(sealedData, Crypto.RandomBytes(32)), "a wrong key must be refused");
        }

        public static void Test_Seal_IsRandomised()
        {
            byte[] key = Crypto.RandomBytes(32), msg = Encoding.UTF8.GetBytes("same text");
            Runner.True(!Crypto.FixedTimeEquals(Crypto.Seal(msg, key), Crypto.Seal(msg, key)), "two seals of the same text must differ (fresh IV)");
        }

        public static void Test_Derive_DeterministicAndSalted()
        {
            byte[] s1 = Crypto.RandomBytes(16), s2 = Crypto.RandomBytes(16);
            Runner.True(Crypto.FixedTimeEquals(Crypto.Derive("pw1234abcd", s1, 1000), Crypto.Derive("pw1234abcd", s1, 1000)), "same input, same key");
            Runner.True(!Crypto.FixedTimeEquals(Crypto.Derive("pw1234abcd", s1, 1000), Crypto.Derive("pw1234abcd", s2, 1000)), "different salt, different key");
            Runner.True(!Crypto.FixedTimeEquals(Crypto.Derive("pw1234abcd", s1, 1000), Crypto.Derive("pw1234abcE", s1, 1000)), "different password, different key");
        }
    }
}
