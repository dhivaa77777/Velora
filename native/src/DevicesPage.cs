// Velora (native) - DevicesPage.cs: where Velora can be seen by phones, and which phones are paired. Same data and
// same calls as app/js/views/devices.js - "Let paired phones connect", the paired-phones list (typing toggle,
// remove, sign out all), which folders show on phones, and marking a Windows network Private.
//
// NOT built yet, on purpose: the "Add a phone" QR code. The web page draws it with its own QR encoder
// (app/js/lib/qr.js); doing the same here means writing a correct QR encoder from scratch (version/format info,
// Reed-Solomon error correction, mask selection) with no way to check it actually scans until a real phone tries
// it - too easy to get subtly wrong unseen. For now "Add a phone" still asks Velora and shows the same link and
// number as plain text, to type into the phone's browser or send another way; a QR picture is a later, separate
// step once it can be tried with a real phone. This sits next to the GPU-chip question as an open item.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VeloraNative
{
    public sealed class DevicesPage : INativePage
    {
        private readonly VeloraClient client;
        private readonly ScrollViewer root;
        private readonly StackPanel content;
        private readonly TextBlock status;
        private PhoneState state;
        private List<FolderSummary> folders = new List<FolderSummary>();
        private PairResult pairing;
        private System.Windows.Threading.DispatcherTimer pairTimer;
        private bool loadedOnce;

        public string NavLabel { get { return "Devices"; } }
        public FrameworkElement Root { get { return root; } }

        public DevicesPage(VeloraClient client)
        {
            this.client = client;
            root = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            content = new StackPanel();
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
            catch (Exception ex) { Program.LogError("DevicesPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        private async System.Threading.Tasks.Task RefreshAsync()
        {
            status.Text = "Reading device status...";
            try
            {
                state = await client.GetPhoneStateAsync();
                folders = await client.GetFoldersAsync();
            }
            catch (Exception ex) { Program.LogError("DevicesPage.Refresh", ex); status.Text = "Could not read device status: " + ex.Message; return; }
            status.Text = "";
            Draw();
        }

        private static Border Card()
        {
            return new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12) };
        }

        private static TextBlock H2(string text)
        {
            return new TextBlock { Text = text, FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, 14, 0, 6) };
        }

        private void Draw()
        {
            // keep the status line, clear everything after it
            while (content.Children.Count > 1) content.Children.RemoveAt(1);

            Border thisPc = Card();
            thisPc.Child = new TextBlock { Text = "This PC - the vault and every password live here.", FontWeight = FontWeights.SemiBold };
            content.Children.Add(thisPc);

            if (state == null)
            {
                content.Children.Add(new TextBlock { Text = "Phone access is not available right now.", Foreground = Brushes.Gray });
                return;
            }

            content.Children.Add(H2("Connect a phone"));
            content.Children.Add(EnableCard());
            if (pairing != null) content.Children.Add(PairCard());
            foreach (string net in state.PublicNets) content.Children.Add(PublicNetCard(net));

            if (state.Phones.Count > 0)
            {
                content.Children.Add(H2("Your phones"));
                foreach (PairedPhone ph in state.Phones) content.Children.Add(PhoneCard(ph));
                if (state.Phones.Count > 1)
                {
                    Button signOutAll = new Button { Content = "Sign out all phones", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
                    signOutAll.Click += delegate { Wrap(RemoveAllAsync()); };
                    content.Children.Add(signOutAll);
                }
            }

            content.Children.Add(H2("Folders on phones"));
            content.Children.Add(new TextBlock { Text = "A phone shows only the gallery of the folders switched on here.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            foreach (FolderSummary f in folders) content.Children.Add(FolderShareRow(f));

            if (state.Trusted.Count > 0)
            {
                content.Children.Add(H2("Trusted hotspots"));
                content.Children.Add(new TextBlock { Text = "Velora marks these Private by itself whenever they appear.", Foreground = Brushes.Gray, Margin = new Thickness(0, 0, 0, 8) });
                foreach (string name in state.Trusted) content.Children.Add(TrustedRow(name));
            }
        }

        private UIElement EnableCard()
        {
            Border b = Card();
            DockPanel line = new DockPanel();
            b.Child = line;
            CheckBox toggle = new CheckBox { Content = "Let paired phones connect", IsChecked = state.Enabled, VerticalAlignment = VerticalAlignment.Center };
            toggle.Click += delegate { Wrap(ToggleEnabledAsync(toggle.IsChecked == true)); };
            DockPanel.SetDock(toggle, Dock.Top);
            line.Children.Add(toggle);
            string why = state.Enabled
                ? (state.Addresses.Count > 0 || state.HomeAddress != null ? "On. Phones can connect - private networks only, encrypted." : "On - waiting: " + (state.Why ?? "no private network yet") + ".")
                : "Off - no phone can reach Velora.";
            StackPanel stack = new StackPanel();
            stack.Children.Add(toggle);
            stack.Children.Add(new TextBlock { Text = why, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) });

            Button add = new Button { Content = "Add a phone", Padding = new Thickness(10, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = state.Enabled };
            add.Click += delegate { Wrap(StartPairAsync(false)); };
            stack.Children.Add(add);
            b.Child = stack;
            return b;
        }

        private UIElement PairCard()
        {
            Border b = Card();
            b.BorderBrush = Brushes.SteelBlue;
            StackPanel s = new StackPanel();
            b.Child = s;
            s.Children.Add(new TextBlock { Text = "Add a phone", FontWeight = FontWeights.Bold });
            s.Children.Add(new TextBlock { Text = "Number to check on the phone: " + pairing.Number, Margin = new Thickness(0, 6, 0, 0) });
            TextBox link = new TextBox { Text = pairing.Url, IsReadOnly = true, Margin = new Thickness(0, 6, 0, 0) };
            s.Children.Add(link);
            s.Children.Add(new TextBlock
            {
                Text = "A QR code isn't built yet - type this link into the phone's browser, or send it another way. "
                     + "Check the number matches, then say Yes on the laptop when the phone asks to pair.",
                Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10)
            });
            Button cancel = new Button { Content = "Cancel", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
            cancel.Click += delegate { StopPair(); Draw(); };
            s.Children.Add(cancel);
            return b;
        }

        private UIElement PublicNetCard(string name)
        {
            Border b = Card();
            b.BorderBrush = Brushes.DarkOrange;
            StackPanel s = new StackPanel();
            b.Child = s;
            s.Children.Add(new TextBlock { Text = "Windows calls \"" + name + "\" a Public network", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            s.Children.Add(new TextBlock { Text = "If this is your phone's hotspot, mark it Private and phones can connect.", Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            Button once = new Button { Content = "Make it Private", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
            once.Click += delegate { Wrap(MakePrivateAsync(name, false)); };
            Button always = new Button { Content = "Make it Private - always", Padding = new Thickness(8, 4, 8, 4) };
            always.Click += delegate { Wrap(MakePrivateAsync(name, true)); };
            row.Children.Add(once);
            row.Children.Add(always);
            s.Children.Add(row);
            return b;
        }

        private UIElement PhoneCard(PairedPhone ph)
        {
            Border b = Card();
            StackPanel s = new StackPanel();
            b.Child = s;
            DockPanel head = new DockPanel();
            Button remove = new Button { Content = "Remove", Padding = new Thickness(8, 4, 8, 4) };
            remove.Click += delegate { Wrap(RemoveOneAsync(ph)); };
            DockPanel.SetDock(remove, Dock.Right);
            head.Children.Add(remove);
            string tag = (ph.App ? "Velora app" : "Browser") + (ph.ConnectedNow ? " - connected now" : "");
            head.Children.Add(new TextBlock { Text = ph.Name + "  (" + tag + ")", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            s.Children.Add(head);
            s.Children.Add(new TextBlock { Text = "Added " + Ago(ph.Added) + " - last seen " + Ago(ph.Seen), Foreground = Brushes.Gray, Margin = new Thickness(0, 4, 0, 8) });
            CheckBox typing = new CheckBox { Content = "Type folder passwords on this phone", IsChecked = ph.Typing };
            typing.Click += delegate { Wrap(ToggleTypingAsync(ph, typing.IsChecked == true)); };
            s.Children.Add(typing);
            return b;
        }

        private UIElement FolderShareRow(FolderSummary f)
        {
            bool on = state.Shared.Contains(f.Id);
            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            CheckBox cb = new CheckBox { Content = f.Name + (on ? "  (shown on phones)" : "  (not shown on phones)"), IsChecked = on };
            cb.Click += delegate { Wrap(ToggleSharedAsync(f, cb.IsChecked == true)); };
            row.Children.Add(cb);
            return row;
        }

        private UIElement TrustedRow(string name)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button stop = new Button { Content = "Stop trusting", Padding = new Thickness(6, 2, 6, 2) };
            stop.Click += delegate { Wrap(UntrustAsync(name)); };
            DockPanel.SetDock(stop, Dock.Right);
            row.Children.Add(stop);
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private static string Ago(long epochMs)
        {
            if (epochMs <= 0) return "never";
            TimeSpan span = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(epochMs);
            if (span.TotalSeconds < 60) return "just now";
            if (span.TotalMinutes < 60) return (int)span.TotalMinutes + " min ago";
            if (span.TotalHours < 24) return (int)span.TotalHours + " hr ago";
            return (int)span.TotalDays + " day(s) ago";
        }

        private async System.Threading.Tasks.Task ToggleEnabledAsync(bool on)
        {
            try { await client.SetPhoneEnabledAsync(on); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task ToggleTypingAsync(PairedPhone ph, bool on)
        {
            if (on)
            {
                MessageBoxResult r = MessageBox.Show(
                    "The password is typed on the phone and checked on this PC. A folder opened this way stays unlocked on this PC's disk until it locks. Switch it on only for a phone you keep with you.",
                    "Type folder passwords on " + ph.Name + "?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) { Draw(); return; }
            }
            try { await client.SetPhoneTypingAsync(ph.Id, on); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task ToggleSharedAsync(FolderSummary f, bool on)
        {
            try { await client.SetFolderSharedAsync(f.Id, on); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task RemoveOneAsync(PairedPhone ph)
        {
            MessageBoxResult r = MessageBox.Show("It can no longer see Velora until it is paired again.", "Remove " + ph.Name + "?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.RemovePhoneAsync(ph.Id); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task RemoveAllAsync()
        {
            MessageBoxResult r = MessageBox.Show("Every phone must be paired again. Nothing on the phones or the laptop is deleted.", "Sign out all phones?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.RemoveAllPhonesAsync(); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task UntrustAsync(string name)
        {
            try { await client.UntrustNetworkAsync(name); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task MakePrivateAsync(string name, bool always)
        {
            try { await client.MakeNetworkPrivateAsync(name, always); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task StartPairAsync(bool reconnect)
        {
            try { pairing = await client.StartPairAsync(reconnect); }
            catch (ApiException ex) { status.Text = ex.Message; return; }
            Draw();
            StopPairTimer();
            pairTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            pairTimer.Tick += delegate { Wrap(PollPairAsync()); };
            pairTimer.Start();
        }

        private async System.Threading.Tasks.Task PollPairAsync()
        {
            int before = state != null ? state.Phones.Count : 0;
            await RefreshAsync();
            if (state != null && state.Phones.Count > before) StopPair();
        }

        private void StopPair()
        {
            pairing = null;
            StopPairTimer();
            Draw();
        }

        private void StopPairTimer()
        {
            if (pairTimer == null) return;
            pairTimer.Stop();
            pairTimer = null;
        }
    }
}
