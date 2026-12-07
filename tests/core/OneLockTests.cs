// Velora - tests/core/OneLockTests.cs: 4.2 "one password, never delete" (gap 44, after the 1 Dec 2026 loss).
//   * the copy-out / paste-in guards are switched off
//   * a held item is NEVER deleted: "Delete" and a rejected paste both put it back, every byte
//   * leftovers in an old paste holding area go back into the folder
//   * the helper's unused second secret is always valid for its rules
// Scratch folders under %TEMP%\velora-tests only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class OneLockTests
    {
        private static string Photos(string root, string muse, int n)
        {
            string d = Path.Combine(root, muse);
            Directory.CreateDirectory(d);
            Random r = new Random(n);
            for (int i = 0; i < n; i++) { byte[] b = new byte[2048 + i * 37]; r.NextBytes(b); File.WriteAllBytes(Path.Combine(d, muse + "_" + i.ToString("000") + ".jpg"), b); }
            return d;
        }

        public static void Test_OneLock_GuardsAreOff()
        {
            Runner.Equal(false, OneLock.CopyPasteGuards, "copy-out / paste-in guards must be off");
        }

        public static void Test_OneLock_HeldItem_IsNeverDeleted()
        {
            string root = Runner.NewFolder("onelock-delete");
            Photos(root, "Karina", 25);
            SortedDictionary<string, string> before = Runner.Fingerprint(root);
            HoldingArea h = new HoldingArea(Path.Combine(root, PasteGuard.PendingName));
            string id = h.Put(Path.Combine(root, "Karina"));
            Runner.True(id != null, "the folder was held");
            Runner.True(!Directory.Exists(Path.Combine(root, "Karina")), "held = out of the folder");
            h.Delete(id);                                                       // used to destroy it
            Runner.Equal(before.Count, Runner.Fingerprint(root).Count, "every file is back");
            foreach (KeyValuePair<string, string> kv in Runner.Fingerprint(root)) Runner.Equal(before[kv.Key], kv.Value, "same bytes: " + kv.Key);
            OneLock.CleanupAfterRemove(root);                                   // the holding area denies listing: open it so the scratch folder can be deleted
        }

        public static void Test_OneLock_RejectedPaste_GoesBack()
        {
            string root = Runner.NewFolder("onelock-reject");
            Photos(root, "Babymonster", 12); Photos(root, "Chaewon", 9);
            SortedDictionary<string, string> before = Runner.Fingerprint(root);
            using (PasteGuard g = new PasteGuard(new Vault(root)))
            {
                List<HeldItem> items = new List<HeldItem>();
                foreach (string m in new[] { "Babymonster", "Chaewon" })
                {
                    HeldItem x = new HeldItem(); x.Original = Path.Combine(root, m); x.Id = g.Hold.Put(x.Original);
                    Runner.True(x.Id != null, "held " + m);
                    items.Add(x);
                }
                g.Reject(items);                                                // the exact call that deleted 6,756 photos
                for (int i = 0; i < 50 && Runner.Fingerprint(root).Count < before.Count; i++) Thread.Sleep(100);
            }
            SortedDictionary<string, string> after = Runner.Fingerprint(root);
            Runner.Equal(before.Count, after.Count, "every file is back after Reject");
            foreach (KeyValuePair<string, string> kv in after) Runner.Equal(before[kv.Key], kv.Value, "same bytes: " + kv.Key);
            OneLock.CleanupAfterRemove(root);
        }

        public static void Test_OneLock_LeftoversInHolding_GoBack()
        {
            string root = Runner.NewFolder("onelock-leftover");
            Photos(root, "IVE", 8); Photos(root, "Winter", 5);
            SortedDictionary<string, string> before = Runner.Fingerprint(root);
            HoldingArea h = new HoldingArea(Path.Combine(root, PasteGuard.PendingName));
            h.Put(Path.Combine(root, "IVE")); h.Put(Path.Combine(root, "Winter"));
            Runner.Equal(0, Runner.Fingerprint(root).Count, "both held");
            Runner.Equal(2, OneLock.ReleaseHeld(root), "two items released");
            Runner.Equal(before.Count, Runner.Fingerprint(root).Count, "every file is back");
            OneLock.CleanupAfterRemove(root);
        }

        public static void Test_OneLock_AfterRemove_NormalFolder_NoHiddenLeftovers()
        {
            string root = Runner.NewFolder("onelock-remove");
            Photos(root, "Asa", 6);
            SortedDictionary<string, string> before = Runner.Fingerprint(root);
            HoldingArea h = new HoldingArea(Path.Combine(root, PasteGuard.PendingName));
            h.Put(Path.Combine(root, "Asa"));                                   // something still held when protection is removed
            OneLock.CleanupAfterRemove(root);
            Runner.True(!Directory.Exists(Path.Combine(root, PasteGuard.PendingName)), "the hidden holding folder is gone");
            Runner.Equal(before.Count, Runner.Fingerprint(root).Count, "every file is back");
            // and the folder is an ordinary folder again: it can be renamed and deleted like any other (scratch copy only)
            string moved = root + "-renamed";
            Directory.Move(root, moved);
            Directory.Delete(moved, true);
            Runner.True(!Directory.Exists(moved), "the folder can be deleted after removing protection");
        }

        public static void Test_OneLock_UnusedSecret_AlwaysValid()
        {
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < 300; i++)
            {
                string s = OneLock.UnusedSecret();
                Runner.Equal(12, s.Length, "12 digits");
                Runner.True(HelperService.PinRules(s) == null, "valid for the helper: " + s + " -> " + HelperService.PinRules(s));
                seen.Add(s);
            }
            Runner.True(seen.Count > 290, "random each time");
        }
    }
}
