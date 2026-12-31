// Velora (native) - SettingsPage.cs: a start on Settings - Security (the master password, Velora Doctor) and
// Network (the Home network judge, the Wi-Fi rejector) - same data and calls as app/js/views/settings/master.js,
// settings/safety.js's doctorCard(), and settings/network.js's homeCard()/card(). The web page's other topics
// (Appearance, Gallery, Music, About, "Ways to connect", speed/graphics tests) are not built yet: see
// native/README.md for what is left, one piece at a time, same as the rest of this app.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VeloraNative
{
    public sealed class SettingsPage : INativePage
    {
        private readonly VeloraClient client;
        private readonly ScrollViewer root;
        private readonly StackPanel content;
        private readonly TextBlock status;
        private bool loadedOnce;

        public string NavLabel { get { return "Settings"; } }
        public FrameworkElement Root { get { return root; } }

        public SettingsPage(VeloraClient client)
        {
            this.client = client;
            root = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            content = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            root.Content = content;

            status = new TextBlock { Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            content.Children.Add(status);
        }

        public System.Threading.Tasks.Task OnShowAsync()
        {
            if (loadedOnce) return System.Threading.Tasks.Task.CompletedTask;
            loadedOnce = true;
            return RefreshAsync();
        }

        private async void Wrap(System.Threading.Tasks.Task t)
        {
            try { await t; }
            catch (Exception ex) { Program.LogError("SettingsPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        private static TextBlock H2(string text)
        {
            return new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = 16, Margin = new Thickness(0, 16, 0, 8) };
        }

        private static Border Card()
        {
            return new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
        }

        private async System.Threading.Tasks.Task RefreshAsync()
        {
            status.Text = "Reading settings...";
            while (content.Children.Count > 1) content.Children.RemoveAt(1);
            content.Children.Add(H2("Security"));
            await DrawMasterAsync();
            DrawDoctor();
            content.Children.Add(H2("Network - Home Wi-Fi"));
            await DrawHomeNetworkAsync();
            content.Children.Add(H2("Network - Wi-Fi rejector"));
            await DrawRejectorAsync();
            status.Text = "";
        }

        // ---------------- Security: master password ----------------

        private async System.Threading.Tasks.Task DrawMasterAsync()
        {
            Border card = Card();
            content.Children.Add(card);
            MasterState s;
            try { s = await client.GetMasterStateAsync(); }
            catch (Exception ex) { Program.LogError("SettingsPage.Master", ex); card.Child = new TextBlock { Text = "Velora could not read this just now: " + ex.Message, Foreground = Brushes.Gray }; return; }
            if (!s.Ok) { card.Child = new TextBlock { Text = "Velora could not read this just now.", Foreground = Brushes.Gray }; return; }

            StackPanel box = new StackPanel();
            card.Child = box;
            box.Children.Add(new TextBlock { Text = "Velora master password", FontWeight = FontWeights.SemiBold });
            string text = s.Set
                ? "Set. It confirms changes to Velora itself (unblocking a network, protecting another folder, ...). Either it or the Open password of any folder you protect works, so forgetting one never locks you out."
                : "Not set (optional). Changes to Velora are confirmed with the Open password of any folder you protect.";
            box.Children.Add(new TextBlock { Text = text, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            box.Children.Add(new TextBlock { Text = PluralFolders(s.Folders) + (s.Locked ? " Velora's own settings are locked for a while after wrong passwords." : ""), Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 0, 0, 8) });

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            if (s.Set)
            {
                Button change = new Button { Content = "Change", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
                change.Click += delegate { Wrap(MasterActionAsync("set", "The master password was changed.")); };
                Button remove = new Button { Content = "Remove", Padding = new Thickness(8, 4, 8, 4) };
                remove.Click += delegate { Wrap(MasterActionAsync("clear", "The master password was removed.")); };
                row.Children.Add(change);
                row.Children.Add(remove);
            }
            else
            {
                Button set = new Button { Content = "Set a master password", Padding = new Thickness(8, 4, 8, 4) };
                set.Click += delegate { Wrap(MasterActionAsync("set", "The master password is set.")); };
                row.Children.Add(set);
            }
            box.Children.Add(row);
        }

        private static string PluralFolders(int n) { return (n == 1 ? "1 folder is" : n + " folders are") + " protected now."; }

        private async System.Threading.Tasks.Task MasterActionAsync(string action, string doneMessage)
        {
            status.Text = "Look for Velora's own window on this screen...";
            PromptAnswer a;
            try { a = await client.AskMasterAsync(action); }
            catch (Exception ex) { Program.LogError("SettingsPage.MasterAction", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            status.Text = a.State == "allowed" ? doneMessage : (string.IsNullOrEmpty(a.Message) ? "Not changed." : a.Message);
            await RefreshAsync();
        }

        // ---------------- Security: Velora Doctor ----------------

        private void DrawDoctor()
        {
            Border card = Card();
            content.Children.Add(card);
            StackPanel box = new StackPanel();
            card.Child = box;
            box.Children.Add(new TextBlock { Text = "Velora Doctor", FontWeight = FontWeights.SemiBold });
            box.Children.Add(new TextBlock { Text = "A quick look at Velora and this PC: helper, disk space, cloud-sync folders, installed files. No file or folder names.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            StackPanel result = new StackPanel();
            box.Children.Add(result);
            Button run = new Button { Content = "Run the Doctor", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
            run.Click += delegate { Wrap(RunDoctorAsync(result)); };
            box.Children.Add(run);
        }

        private async System.Threading.Tasks.Task RunDoctorAsync(StackPanel result)
        {
            result.Children.Clear();
            result.Children.Add(new TextBlock { Text = "Looking...", Foreground = Brushes.Gray, Margin = new Thickness(0, 8, 0, 0) });
            DoctorReport r;
            try { r = await client.GetDoctorReportAsync(); }
            catch (Exception ex) { Program.LogError("SettingsPage.Doctor", ex); result.Children.Clear(); result.Children.Add(new TextBlock { Text = "The Doctor could not look just now: " + ex.Message, Foreground = Brushes.Gray }); return; }
            result.Children.Clear();
            if (!r.Ok) { result.Children.Add(new TextBlock { Text = "The Doctor could not look just now.", Foreground = Brushes.Gray }); return; }
            foreach (DoctorFact f in r.Facts)
            {
                Brush color = f.Status == "ok" ? Brushes.DarkGreen : f.Status == "warn" ? Brushes.DarkOrange : Brushes.DarkRed;
                string mark = f.Status == "ok" ? "\u2713" : f.Status == "warn" ? "!" : "\u2715";
                StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                line.Children.Add(new TextBlock { Text = mark, Foreground = color, FontWeight = FontWeights.Bold, Width = 20 });
                line.Children.Add(new TextBlock { Text = f.Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 500 });
                result.Children.Add(line);
            }
        }

        // ---------------- Network: Home Wi-Fi ----------------

        private async System.Threading.Tasks.Task DrawHomeNetworkAsync()
        {
            Border card = Card();
            content.Children.Add(card);
            StackPanel box = new StackPanel();
            card.Child = box;
            HomeNetworkState s;
            try { s = await client.GetHomeNetworkAsync(); }
            catch (Exception ex) { Program.LogError("SettingsPage.Home", ex); box.Children.Add(new TextBlock { Text = "Velora could not read the networks just now: " + ex.Message, Foreground = Brushes.Gray }); return; }
            if (!s.Ok) { box.Children.Add(new TextBlock { Text = "Velora could not read the networks just now.", Foreground = Brushes.Gray }); return; }

            box.Children.Add(new TextBlock { Text = "Says whether a network could be your home. It only judges: nothing is opened and nothing is sent.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            box.Children.Add(new TextBlock { Text = "Networks this PC is on now", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
            if (s.Nets.Count == 0) box.Children.Add(new TextBlock { Text = "This PC is not on any network right now.", Foreground = Brushes.Gray });
            foreach (HomeNetwork n in s.Nets)
            {
                StackPanel line = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                DockPanel head = new DockPanel();
                head.Children.Add(new TextBlock { Text = n.Name + "  (" + n.State + ")", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                if (n.CanMark)
                {
                    Button mark = new Button { Content = n.State == "router" ? "Yes, still my home" : "This is my home network", Padding = new Thickness(6, 2, 6, 2) };
                    HomeNetwork captured = n;
                    mark.Click += delegate { Wrap(MarkHomeAsync(captured)); };
                    DockPanel.SetDock(mark, Dock.Right);
                    head.Children.Add(mark);
                }
                else if (n.CanPrivate)
                {
                    Button priv = new Button { Content = "Make it Private", Padding = new Thickness(6, 2, 6, 2) };
                    HomeNetwork captured = n;
                    priv.Click += delegate { Wrap(MakePrivateAsync(captured.Name)); };
                    DockPanel.SetDock(priv, Dock.Right);
                    head.Children.Add(priv);
                }
                line.Children.Add(head);
                line.Children.Add(new TextBlock { Text = n.Text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
                box.Children.Add(line);
            }

            box.Children.Add(new TextBlock { Text = "Your home networks", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) });
            if (s.Marked.Count == 0) box.Children.Add(new TextBlock { Text = "None yet. A marked home network stays trusted for about a year without being seen.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap });
            foreach (MarkedHomeNetwork m in s.Marked)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                Button forget = new Button { Content = "Forget", Padding = new Thickness(6, 2, 6, 2) };
                MarkedHomeNetwork captured = m;
                forget.Click += delegate { Wrap(ForgetHomeAsync(captured)); };
                DockPanel.SetDock(forget, Dock.Right);
                row.Children.Add(forget);
                string detail = (m.Here ? "here now" : (m.Expired ? "not seen for over a year" : "trusted " + m.DaysLeft + " more day" + (m.DaysLeft == 1 ? "" : "s") + " without being seen"));
                row.Children.Add(new TextBlock { Text = m.Name + "  (" + detail + ")", VerticalAlignment = VerticalAlignment.Center });
                box.Children.Add(row);
            }

            CheckBox notice = new CheckBox { Content = "Tell me when my home router looks different", IsChecked = s.Notice, Margin = new Thickness(0, 10, 0, 0) };
            notice.Click += delegate { Wrap(SetHomeNoticeAsync(notice.IsChecked == true)); };
            box.Children.Add(notice);
        }

        private async System.Threading.Tasks.Task MarkHomeAsync(HomeNetwork n)
        {
            status.Text = "Look for Velora's own window on this screen...";
            PromptAnswer a;
            try { a = await client.AskHomeMarkAsync(n.Name); }
            catch (Exception ex) { Program.LogError("SettingsPage.MarkHome", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            status.Text = a.State == "allowed" ? "Marked. Velora remembers it on this PC only." : (string.IsNullOrEmpty(a.Message) ? "Not marked." : a.Message);
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task MakePrivateAsync(string name)
        {
            try { await client.MakeNetworkPrivateAsync(name, false); status.Text = "Windows now calls it Private."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task ForgetHomeAsync(MarkedHomeNetwork m)
        {
            MessageBoxResult r = MessageBox.Show("Velora will no longer trust it as your home. You can mark it again any time you are on it.", "Forget " + m.Name + "?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.ForgetHomeNetworkAsync(m.Id); status.Text = "Forgotten."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task SetHomeNoticeAsync(bool on)
        {
            try { await client.SetHomeNoticeAsync(on); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        // ---------------- Network: Wi-Fi rejector ----------------

        private async System.Threading.Tasks.Task DrawRejectorAsync()
        {
            Border card = Card();
            content.Children.Add(card);
            StackPanel box = new StackPanel();
            card.Child = box;
            RejectorState s;
            try { s = await client.GetRejectorAsync(); }
            catch (Exception ex) { Program.LogError("SettingsPage.Rejector", ex); box.Children.Add(new TextBlock { Text = "Velora could not read the list just now: " + ex.Message, Foreground = Brushes.Gray }); return; }
            if (!s.Ok) { box.Children.Add(new TextBlock { Text = "Velora could not read the list just now.", Foreground = Brushes.Gray }); return; }

            box.Children.Add(new TextBlock { Text = "Never use Velora's phone door on a school, college, office or public network. Kept on this PC only.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });

            box.Children.Add(new TextBlock { Text = "Networks this PC is on now", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
            if (s.Now.Count == 0) box.Children.Add(new TextBlock { Text = "This PC is not on any network right now.", Foreground = Brushes.Gray });
            foreach (NetworkNow n in s.Now)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                if (n.Blocked)
                {
                    row.Children.Add(new TextBlock { Text = "Blocked" + (n.By != null ? " (" + n.By + ")" : ""), Foreground = Brushes.DarkRed });
                }
                else
                {
                    Button block = new Button { Content = "Block this network", Padding = new Thickness(6, 2, 6, 2) };
                    NetworkNow captured = n;
                    block.Click += delegate { Wrap(BlockNetworkAsync(captured.Name)); };
                    DockPanel.SetDock(block, Dock.Right);
                    row.Children.Add(block);
                }
                row.Children.Add(new TextBlock { Text = n.Name + (n.Marked ? "  (trusted hotspot)" : ""), VerticalAlignment = VerticalAlignment.Center });
                box.Children.Add(row);
            }

            box.Children.Add(new TextBlock { Text = "Block by a word in the name", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
            DockPanel wordRow = new DockPanel();
            TextBox word = new TextBox { Margin = new Thickness(0, 0, 8, 0) };
            Button blockWord = new Button { Content = "Block", Padding = new Thickness(8, 4, 8, 4) };
            blockWord.Click += delegate { if (word.Text.Trim().Length >= 3) Wrap(BlockWordAsync(word.Text.Trim())); };
            DockPanel.SetDock(blockWord, Dock.Right);
            wordRow.Children.Add(blockWord);
            wordRow.Children.Add(word);
            box.Children.Add(wordRow);

            box.Children.Add(new TextBlock { Text = "Blocked by you", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 4) });
            if (s.Entries.Count == 0) box.Children.Add(new TextBlock { Text = "Nothing yet.", Foreground = Brushes.Gray });
            foreach (BlockedEntry e in s.Entries)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                Button unblock = new Button { Content = "Unblock", Padding = new Thickness(6, 2, 6, 2) };
                BlockedEntry captured = e;
                unblock.Click += delegate { Wrap(UnblockAsync(captured)); };
                DockPanel.SetDock(unblock, Dock.Right);
                row.Children.Add(unblock);
                row.Children.Add(new TextBlock { Text = e.Label + (e.Kind == "word" ? "  (any network with this in its name)" : "  (this network)"), VerticalAlignment = VerticalAlignment.Center });
                box.Children.Add(row);
            }
            if (s.Builtin > 0 || s.Learned > 0)
                box.Children.Add(new TextBlock
                {
                    Text = (s.Builtin > 0 ? s.Builtin + " network rule(s) from the installer (cannot be removed here). " : "") + (s.Learned > 0 ? s.Learned + " learned by Velora." : ""),
                    Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
                });

            CheckBox only = new CheckBox { Content = "Only my marked networks", IsChecked = s.Only, Margin = new Thickness(0, 10, 0, 0) };
            only.Click += delegate { Wrap(SetRejectorOnlyAsync(only.IsChecked == true)); };
            box.Children.Add(only);
        }

        private async System.Threading.Tasks.Task BlockNetworkAsync(string name)
        {
            MessageBoxResult r = MessageBox.Show("\"" + name + "\" will be blocked. A phone connected there loses Velora until you unblock it.", "Block this network?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.BlockNetworkAsync(name); status.Text = "Blocked. Velora does not use that network."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task BlockWordAsync(string word)
        {
            try { await client.BlockWordAsync(word); status.Text = "Blocked."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task UnblockAsync(BlockedEntry e)
        {
            status.Text = "Look for Velora's own window on this screen...";
            PromptAnswer a;
            try { a = await client.AskUnblockAsync(e.Id); }
            catch (Exception ex) { Program.LogError("SettingsPage.Unblock", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            status.Text = a.State == "allowed" ? "Unblocked." : (string.IsNullOrEmpty(a.Message) ? "Not unblocked." : a.Message);
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task SetRejectorOnlyAsync(bool on)
        {
            try { await client.SetRejectorOnlyAsync(on); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }
    }
}
