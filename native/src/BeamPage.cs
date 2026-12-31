// Velora (native) - BeamPage.cs: Beam, sending any file between this laptop and a paired phone - the laptop's
// side only (this app is laptop software). Same data and calls as app/js/views/beam.js's laptop code paths and
// app/js/core/beam.js. The laptop never chunks or hashes a file itself for Beam: choosing the Inbox, choosing
// files to send, and opening the Inbox all happen in Velora's own native windows (kind=beam-inbox, kind=beam-pick,
// kind=beam-open); this page only watches status and sends plain pause/resume/cancel/run-next/forget calls,
// exactly like the web page does.
//
// The link-speed check downloads/uploads a throwaway few MB and throws it away on both ends - nothing is saved.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VeloraNative
{
    public sealed class BeamPage : INativePage
    {
        private readonly VeloraClient client;
        private readonly ScrollViewer root;
        private readonly StackPanel content;
        private readonly TextBlock status;
        private bool loadedOnce;

        public string NavLabel { get { return "Beam"; } }
        public FrameworkElement Root { get { return root; } }

        public BeamPage(VeloraClient client)
        {
            this.client = client;
            root = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            content = new StackPanel();
            root.Content = content;

            status = new TextBlock { Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            content.Children.Add(status);

            Button refresh = new Button { Content = "Refresh", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
            refresh.Click += delegate { Wrap(RefreshAsync()); };
            content.Children.Add(refresh);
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
            catch (Exception ex) { Program.LogError("BeamPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        private static Border Card()
        {
            return new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
        }

        private async System.Threading.Tasks.Task RefreshAsync()
        {
            status.Text = "Reading Beam status...";
            while (content.Children.Count > 2) content.Children.RemoveAt(2);
            BeamStatus s;
            try { s = await client.GetBeamStatusAsync(); }
            catch (Exception ex) { Program.LogError("BeamPage.Refresh", ex); status.Text = "Could not read Beam's status: " + ex.Message; return; }
            status.Text = "";
            if (!s.Ok) { content.Children.Add(new TextBlock { Text = "Velora could not read Beam's status just now.", Foreground = Brushes.Gray }); return; }

            if (!s.Enabled) { content.Children.Add(SetupCard()); return; }

            content.Children.Add(HeroCard(s));
            if (s.Held.Count > 0) content.Children.Add(HeldCard(s));

            List<BeamBatch> active = new List<BeamBatch>();
            foreach (BeamBatch b in s.Batches) if (b.State != "done" && b.State != "cancelled" && b.State != "failed" && b.State != "refused") active.Add(b);
            if (active.Count == 0)
            {
                content.Children.Add(new TextBlock { Text = "Nothing is moving.", Foreground = Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) });
            }
            else
            {
                content.Children.Add(new TextBlock { Text = "Transfers", FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, 6, 0, 6) });
                foreach (BeamBatch b in active) content.Children.Add(BatchCard(b));
            }

            List<BeamBatch> finished = new List<BeamBatch>();
            foreach (BeamBatch b in s.Batches) if (b.State == "done" || b.State == "cancelled" || b.State == "failed" || b.State == "refused") finished.Add(b);
            if (finished.Count > 0)
            {
                content.Children.Add(new TextBlock { Text = "Just finished", FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, 10, 0, 6) });
                foreach (BeamBatch b in finished) content.Children.Add(BatchCard(b));
            }

            content.Children.Add(await HistoryCardAsync());
        }

        private async System.Threading.Tasks.Task<UIElement> HistoryCardAsync()
        {
            BeamHistory h;
            try { h = await client.GetBeamHistoryAsync(); }
            catch (Exception ex) { Program.LogError("BeamPage.History", ex); return new TextBlock { Text = "History could not be read: " + ex.Message, Foreground = Brushes.Gray }; }
            Border card = Card();
            StackPanel box = new StackPanel();
            card.Child = box;
            DockPanel head = new DockPanel();
            head.Children.Add(new TextBlock { Text = "History", FontWeight = FontWeights.Bold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            if (h.Ok && h.Items.Count > 0)
            {
                Button clear = new Button { Content = "Clear history", Padding = new Thickness(6, 2, 6, 2), HorizontalAlignment = HorizontalAlignment.Right };
                clear.Click += delegate { Wrap(ClearHistoryAsync()); };
                DockPanel.SetDock(clear, Dock.Right);
                head.Children.Add(clear);
            }
            box.Children.Add(head);
            box.Children.Add(new TextBlock
            {
                Text = "Everything that finished, newest first. This list stays on this laptop; the activity log only ever records counts, never names.",
                Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8)
            });
            if (!h.Ok || h.Items.Count == 0) { box.Children.Add(new TextBlock { Text = "Nothing yet.", Foreground = Brushes.Gray }); return card; }
            int shown = 0;
            foreach (BeamHistoryItem i in h.Items)
            {
                if (++shown > 40) break;
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                TextBlock pill = new TextBlock { Text = ResultLabel(i.Result), FontSize = 11, Foreground = i.Result == "done" ? Brushes.SeaGreen : Brushes.IndianRed, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(pill, Dock.Right);
                row.Children.Add(pill);
                string sub = (i.Dir == "up" ? "Received from " : "Sent to ") + i.Device + " - " + SizeText(i.Size) + (i.Speed > 0 ? " - " + SpeedText(i.Speed) : "");
                row.Children.Add(new StackPanel { Children = { new TextBlock { Text = i.Name, FontWeight = FontWeights.SemiBold }, new TextBlock { Text = sub, Foreground = Brushes.Gray, FontSize = 11 } } });
                box.Children.Add(row);
            }
            return card;
        }

        private static string ResultLabel(string result)
        {
            switch (result)
            {
                case "done": return "Done";
                case "held": return "Held";
                case "cancelled": return "Cancelled";
                default: return "Failed";
            }
        }

        private async System.Threading.Tasks.Task ClearHistoryAsync()
        {
            try { await client.ClearBeamHistoryAsync(); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private UIElement SetupCard()
        {
            Border card = Card();
            StackPanel box = new StackPanel();
            card.Child = box;
            box.Children.Add(new TextBlock { Text = "Beam is off", FontWeight = FontWeights.Bold });
            box.Children.Add(new TextBlock
            {
                Text = "Beam sends any file between a paired phone and this laptop over the phone's hotspot, with no internet and no cable. Switch it on, choose an Inbox folder, and phones you paired can send files here (you are asked every time).",
                Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8)
            });
            Button setup = new Button { Content = "Set up Beam", Padding = new Thickness(8, 4, 8, 4), HorizontalAlignment = HorizontalAlignment.Left };
            setup.Click += delegate { Wrap(SetupBeamAsync()); };
            box.Children.Add(setup);
            return card;
        }

        private async System.Threading.Tasks.Task SetupBeamAsync()
        {
            BeamStatus s;
            try { s = await client.GetBeamStatusAsync(); }
            catch (Exception ex) { Program.LogError("BeamPage.Setup", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            if (string.IsNullOrEmpty(s.Inbox))
            {
                status.Text = "Look for Velora's own window to choose the Beam Inbox folder...";
                PromptAnswer a;
                try { a = await client.AskBeamInboxAsync(); }
                catch (Exception ex) { Program.LogError("BeamPage.Inbox", ex); status.Text = "Something went wrong: " + ex.Message; return; }
                if (a.State != "allowed") { status.Text = string.IsNullOrEmpty(a.Message) ? "Not set up." : a.Message; return; }
            }
            try { await client.SetBeamEnabledAsync(true); status.Text = "Beam is on."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private UIElement HeroCard(BeamStatus s)
        {
            Border card = Card();
            StackPanel box = new StackPanel();
            card.Child = box;
            box.Children.Add(new TextBlock { Text = "Send files to a phone", FontWeight = FontWeights.Bold });
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
            Button pick = new Button { Content = "Choose files to send...", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
            pick.Click += delegate { Wrap(PickFilesAsync()); };
            Button open = new Button { Content = "Open the Inbox", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
            open.Click += delegate { Wrap(OpenInboxAsync()); };
            TextBlock speedResult = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 11, Foreground = Brushes.Gray };
            Button speed = new Button { Content = "Check link speed", Padding = new Thickness(8, 4, 8, 4) };
            speed.Click += delegate { Wrap(RunSpeedCheckAsync(speedResult)); };
            row.Children.Add(pick);
            row.Children.Add(open);
            row.Children.Add(speed);
            row.Children.Add(speedResult);
            box.Children.Add(row);
            box.Children.Add(new TextBlock
            {
                Text = "Files from phones are saved in the Inbox: " + (s.Inbox ?? "(not chosen yet)") + (s.Gentle ? " - Gentle mode is on (speed is capped)." : ""),
                Foreground = Brushes.Gray, FontSize = 11, TextWrapping = TextWrapping.Wrap
            });
            string wifiText = WifiText(s);
            if (!string.IsNullOrEmpty(wifiText)) box.Children.Add(new TextBlock { Text = wifiText, Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            return card;
        }

        private async System.Threading.Tasks.Task RunSpeedCheckAsync(TextBlock target)
        {
            target.Text = "Measuring...";
            try
            {
                BeamSpeedResult r = await client.RunBeamSpeedCheckAsync(t => target.Text = t);
                target.Text = "Laptop to phone: " + r.Down.ToString("0.0") + " MB/s  -  phone to laptop: " + r.Up.ToString("0.0") + " MB/s";
            }
            catch (Exception ex) { Program.LogError("BeamPage.Speed", ex); target.Text = ex.Message; }
        }

        private static string WifiText(BeamStatus s)
        {
            if (s.Wifis.Count > 1)
            {
                List<string> parts = new List<string>();
                foreach (BeamWifi w in s.Wifis) parts.Add(w.Adapter + " - " + BandText(w));
                return "This laptop's Wi-Fi: " + string.Join("; ", parts) + ".";
            }
            if (s.Wifi != null) return "This laptop's Wi-Fi: " + BandText(s.Wifi) + (s.Wifi.Band == "2.4 GHz" ? " (slower - switch the phone's hotspot to 5 GHz for big files)" : "") + ".";
            return "";
        }

        private static string BandText(BeamWifi w)
        {
            if (w == null) return "";
            string t = w.Band ?? "";
            if (w.Rate > 0) t += " - link " + w.Rate + " Mbps";
            if (w.Signal > 0) t += " - signal " + w.Signal + "%";
            return t;
        }

        private async System.Threading.Tasks.Task PickFilesAsync()
        {
            status.Text = "Look for Velora's own window on this screen...";
            PromptAnswer a;
            try { a = await client.AskBeamPickAsync(); }
            catch (Exception ex) { Program.LogError("BeamPage.Pick", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            status.Text = a.State == "allowed" ? "Offered to the phone. Open Beam on the phone and tap Accept." : (a.State == "error" ? (string.IsNullOrEmpty(a.Message) ? "Those files could not be offered." : a.Message) : "");
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task OpenInboxAsync()
        {
            PromptAnswer a;
            try { a = await client.AskBeamOpenAsync(); }
            catch (Exception ex) { Program.LogError("BeamPage.Open", ex); status.Text = "Something went wrong: " + ex.Message; return; }
            if (a.State == "error") status.Text = string.IsNullOrEmpty(a.Message) ? "Could not open the Inbox." : a.Message;
        }

        private UIElement HeldCard(BeamStatus s)
        {
            Border card = Card();
            StackPanel box = new StackPanel();
            card.Child = box;
            box.Children.Add(new TextBlock { Text = "Program files held aside", FontWeight = FontWeights.Bold });
            box.Children.Add(new TextBlock
            {
                Text = "These look like programs or scripts. Beam keeps them separate and does NOT put them in the Inbox until you say so.",
                Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8)
            });
            foreach (BeamHeldFile f in s.Held)
            {
                DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
                StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
                Button release = new Button { Content = "Release", Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 0, 6, 0) };
                BeamHeldFile captured = f;
                release.Click += delegate { Wrap(ReleaseAsync(captured)); };
                Button discard = new Button { Content = "Delete", Padding = new Thickness(6, 2, 6, 2) };
                discard.Click += delegate { Wrap(DiscardAsync(captured)); };
                buttons.Children.Add(release);
                buttons.Children.Add(discard);
                DockPanel.SetDock(buttons, Dock.Right);
                row.Children.Add(buttons);
                row.Children.Add(new TextBlock { Text = f.Name + "  (" + SizeText(f.Size) + ")", VerticalAlignment = VerticalAlignment.Center });
                box.Children.Add(row);
            }
            return card;
        }

        private async System.Threading.Tasks.Task ReleaseAsync(BeamHeldFile f)
        {
            MessageBoxResult r = MessageBox.Show("It will be moved into the Inbox. Do not open it unless you trust where it came from.", "Release \"" + f.Name + "\"?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.ReleaseHeldAsync(f.Name); status.Text = "Moved to the Inbox."; }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private async System.Threading.Tasks.Task DiscardAsync(BeamHeldFile f)
        {
            MessageBoxResult r = MessageBox.Show("It is deleted from this laptop.", "Delete \"" + f.Name + "\"?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.DiscardHeldAsync(f.Name); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }

        private UIElement BatchCard(BeamBatch b)
        {
            Border card = Card();
            StackPanel box = new StackPanel();
            card.Child = box;
            bool toPhone = b.Dir != "up";     // laptop's own view: "up" = a phone sent this TO the laptop, otherwise the laptop is sending
            string title = toPhone ? "To " + (b.Device ?? "a phone") : "From " + (b.Device ?? "a phone");
            box.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold });
            box.Children.Add(new TextBlock { Text = b.FilesTotal + (b.FilesTotal == 1 ? " file" : " files") + " - " + SizeText(b.Total), Foreground = Brushes.Gray, FontSize = 11 });

            string stateText = StateText(b);
            box.Children.Add(new TextBlock { Text = stateText + (!string.IsNullOrEmpty(b.Msg) ? " - " + b.Msg : ""), Margin = new Thickness(0, 4, 0, 4), TextWrapping = TextWrapping.Wrap });

            bool showBar = b.Total > 0 && b.State != "asking" && b.State != "refused" && b.State != "offered";
            if (showBar)
            {
                double pct = Pct(b.Bytes, b.Total);
                Grid barGrid = new Grid { Height = 10, Margin = new Thickness(0, 0, 0, 4) };
                Border track = new Border { Background = Brushes.Gainsboro, CornerRadius = new CornerRadius(5) };
                barGrid.Children.Add(track);
                Border fill = new Border { Background = Brushes.SteelBlue, CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(2, 300 * pct / 100.0) };
                barGrid.Children.Add(fill);
                box.Children.Add(barGrid);
                box.Children.Add(new TextBlock { Text = ProgressText(b.Bytes, b.Total) + "  (" + pct.ToString("0.0") + "%)" + (b.Speed > 0 ? "  -  " + SpeedText(b.Speed) : ""), FontSize = 11, Foreground = Brushes.Gray });
            }

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            BeamBatch captured = b;
            if (b.State == "running")
            {
                Button pause = new Button { Content = "Pause", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
                pause.Click += delegate { Wrap(PauseAsync(captured)); };
                buttons.Children.Add(pause);
                buttons.Children.Add(CancelButton(captured, "Cancel"));
            }
            else if (b.State == "queued")
            {
                if (b.Pos > 1)
                {
                    Button runNext = new Button { Content = "Run next", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
                    runNext.Click += delegate { Wrap(RunNextAsync(captured)); };
                    buttons.Children.Add(runNext);
                }
                buttons.Children.Add(CancelButton(captured, "Cancel"));
            }
            else if (b.State == "paused" || b.State == "interrupted")
            {
                Button go = new Button { Content = "Continue", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
                go.Click += delegate { Wrap(ResumeAsync(captured)); };
                buttons.Children.Add(go);
                buttons.Children.Add(CancelButton(captured, "Cancel"));
            }
            else if (b.State == "asking")
            {
                buttons.Children.Add(CancelButton(captured, "Cancel"));
            }
            else if (b.State == "offered")
            {
                buttons.Children.Add(CancelButton(captured, "Withdraw the offer"));
            }
            else if (b.State == "done" || b.State == "cancelled" || b.State == "failed" || b.State == "refused")
            {
                Button clear = new Button { Content = "Clear", Padding = new Thickness(8, 4, 8, 4) };
                clear.Click += delegate { Wrap(ForgetAsync(captured)); };
                buttons.Children.Add(clear);
            }
            if (buttons.Children.Count > 0) box.Children.Add(buttons);
            return card;
        }

        private Button CancelButton(BeamBatch b, string label)
        {
            Button cancel = new Button { Content = label };
            cancel.Padding = new Thickness(8, 4, 8, 4);
            cancel.Click += delegate { Wrap(CancelAsync(b)); };
            return cancel;
        }

        private static string StateText(BeamBatch b)
        {
            switch (b.State)
            {
                case "asking": return "Waiting for your answer in the Velora window";
                case "ready": return "The phone accepted - starting...";
                case "queued": return "Waiting - starts after " + (b.Pos > 1 ? "the transfer that is moving" : "a moment");
                case "running": return "Sending";
                case "paused": return "Paused";
                case "interrupted": return "Connection lost - continues by itself";
                case "done": return "Done";
                case "cancelled": return "Cancelled";
                case "refused": return "The phone said no";
                case "failed": return "Did not finish";
                case "offered": return "Offered - waiting for the phone to accept";
                default: return b.State;
            }
        }

        private static double Pct(long done, long total) { return total > 0 ? Math.Min(100, Math.Floor(done * 1000.0 / total) / 10.0) : (done > 0 ? 100 : 0); }

        private static string ProgressText(long done, long total)
        {
            long unit = total >= 1048576 ? 1048576 : total >= 1024 ? 1024 : 1;
            string name = unit == 1048576 ? " MB" : unit == 1024 ? " KB" : " B";
            return (done / unit) + " of " + (total / unit) + name;
        }

        private static string SpeedText(double bps) { return bps > 0 ? (bps / 1048576 >= 10 ? (bps / 1048576).ToString("0") : (bps / 1048576).ToString("0.0")) + " MB/s" : ""; }

        private static string SizeText(long n)
        {
            double gb = 1073741824, mb = 1048576;
            if (n >= 10 * gb) return (n / gb).ToString("0.0") + " GB";
            if (n >= gb) return (n / gb).ToString("0.00") + " GB";
            if (n >= mb) return Math.Round(n / mb) + " MB";
            if (n >= 1024) return Math.Round(n / 1024.0) + " KB";
            return n + " B";
        }

        private async System.Threading.Tasks.Task PauseAsync(BeamBatch b) { try { await client.PauseBeamAsync(b.Id); } catch (ApiException ex) { status.Text = ex.Message; } await RefreshAsync(); }
        private async System.Threading.Tasks.Task ResumeAsync(BeamBatch b) { try { await client.ResumeBeamAsync(b.Id); } catch (ApiException ex) { status.Text = ex.Message; } await RefreshAsync(); }
        private async System.Threading.Tasks.Task RunNextAsync(BeamBatch b) { try { await client.RunNextBeamAsync(b.Id); } catch (ApiException ex) { status.Text = ex.Message; } await RefreshAsync(); }
        private async System.Threading.Tasks.Task ForgetAsync(BeamBatch b) { try { await client.ForgetBeamAsync(b.Id); } catch (ApiException ex) { status.Text = ex.Message; } await RefreshAsync(); }

        private async System.Threading.Tasks.Task CancelAsync(BeamBatch b)
        {
            MessageBoxResult r = MessageBox.Show(
                b.Dir == "up" ? "What already arrived is thrown away on the laptop. Files that are complete stay." : "Nothing already saved on the phone is removed.",
                "Cancel this transfer?", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
            try { await client.CancelBeamAsync(b.Id); }
            catch (ApiException ex) { status.Text = ex.Message; }
            await RefreshAsync();
        }
    }
}
