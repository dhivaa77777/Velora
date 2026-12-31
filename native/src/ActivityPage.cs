// Velora (native) - ActivityPage.cs: a folder's sealed activity log, read after its Open password (kept in memory
// only, same as app/js/views/activity.js). Chooser first (pick a folder), then a filterable, searchable list of
// what happened, with an integrity badge and an export-to-text-file button. Live updates poll the same 3-second,
// 10-minute "watch" window the web page uses.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace VeloraNative
{
    public sealed class ActivityPage : INativePage
    {
        private static readonly string[][] Kinds = {
            new[] { "all", "All" }, new[] { "security", "Security" }, new[] { "access", "Openings & locks" },
            new[] { "in", "Added" }, new[] { "out", "Copied / saved out" }, new[] { "beam", "Beam" }, new[] { "settings", "Settings" }
        };

        private readonly VeloraClient client;
        private readonly Grid root;
        private readonly TextBlock status;
        private readonly StackPanel chooserPanel;
        private readonly DockPanel logPanel;
        private readonly TextBlock integrityBadge;
        private readonly TextBlock liveNote;
        private readonly TextBox searchBox;
        private readonly ComboBox kindBox;
        private readonly StackPanel entriesPanel;
        private readonly TextBlock folderTitle;

        private List<FolderSummary> folders = new List<FolderSummary>();
        private ActivityResult current;
        private FolderSummary currentFolder;
        private DispatcherTimer watchTimer;
        private bool loadedOnce;

        public string NavLabel { get { return "Activity"; } }
        public FrameworkElement Root { get { return root; } }

        public ActivityPage(VeloraClient client)
        {
            this.client = client;
            root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            status = new TextBlock { Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(status, 0);
            root.Children.Add(status);

            // ---- chooser: one "Show activity" row per folder ----
            chooserPanel = new StackPanel();
            Grid.SetRow(chooserPanel, 1);
            root.Children.Add(chooserPanel);

            // ---- the log itself, once a folder is chosen ----
            logPanel = new DockPanel { Visibility = Visibility.Collapsed };
            Grid.SetRow(logPanel, 1);
            root.Children.Add(logPanel);

            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(header, Dock.Top);
            logPanel.Children.Add(header);

            Button back = new Button { Content = "< Folders", Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 10, 0) };
            back.Click += delegate { ShowChooser(); };
            DockPanel.SetDock(back, Dock.Left);
            header.Children.Add(back);

            Button export = new Button { Content = "Export...", Padding = new Thickness(8, 4, 8, 4) };
            export.Click += ExportButton_Click;
            DockPanel.SetDock(export, Dock.Right);
            header.Children.Add(export);

            StackPanel titleBlock = new StackPanel();
            header.Children.Add(titleBlock);
            folderTitle = new TextBlock { FontWeight = FontWeights.Bold, FontSize = 15 };
            titleBlock.Children.Add(folderTitle);
            integrityBadge = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            titleBlock.Children.Add(integrityBadge);
            liveNote = new TextBlock { Foreground = Brushes.Gray, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
            titleBlock.Children.Add(liveNote);

            DockPanel filters = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(filters, Dock.Top);
            logPanel.Children.Add(filters);

            kindBox = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 10, 0) };
            foreach (string[] k in Kinds) kindBox.Items.Add(new ComboBoxItem { Content = k[1], Tag = k[0] });
            kindBox.SelectedIndex = 0;
            kindBox.SelectionChanged += delegate { DrawEntries(); };
            DockPanel.SetDock(kindBox, Dock.Left);
            filters.Children.Add(kindBox);

            searchBox = new TextBox { VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(4) };
            searchBox.TextChanged += delegate { DrawEntries(); };
            filters.Children.Add(searchBox);

            ScrollViewer scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            logPanel.Children.Add(scroller);
            entriesPanel = new StackPanel();
            scroller.Content = entriesPanel;
        }

        public System.Threading.Tasks.Task OnShowAsync()
        {
            if (loadedOnce) return System.Threading.Tasks.Task.CompletedTask;
            loadedOnce = true;
            return RefreshFoldersAsync();
        }

        private async System.Threading.Tasks.Task RefreshFoldersAsync()
        {
            status.Text = "Reading your folder list...";
            try { folders = await client.GetFoldersAsync(); }
            catch (Exception ex) { Program.LogError("ActivityPage.RefreshFolders", ex); status.Text = "Could not read the folder list: " + ex.Message; return; }
            status.Text = "Each folder keeps a sealed record of what happened. Reading it needs that folder's password.";
            ShowChooser();
        }

        private void ShowChooser()
        {
            StopWatch();
            logPanel.Visibility = Visibility.Collapsed;
            chooserPanel.Visibility = Visibility.Visible;
            chooserPanel.Children.Clear();
            if (folders.Count == 0)
            {
                chooserPanel.Children.Add(new TextBlock { Text = "Protect a folder first.", Foreground = Brushes.Gray });
                return;
            }
            foreach (FolderSummary f in folders)
            {
                Border row = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(10) };
                DockPanel line = new DockPanel();
                row.Child = line;
                Button show = new Button { Content = "Show activity", Padding = new Thickness(8, 4, 8, 4) };
                FolderSummary captured = f;
                show.Click += delegate { Wrap(ReadFolderAsync(captured)); };
                DockPanel.SetDock(show, Dock.Right);
                line.Children.Add(show);
                line.Children.Add(new TextBlock { Text = f.Name, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
                chooserPanel.Children.Add(row);
            }
        }

        private async void Wrap(System.Threading.Tasks.Task t)
        {
            try { await t; }
            catch (Exception ex) { Program.LogError("ActivityPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        private async System.Threading.Tasks.Task ReadFolderAsync(FolderSummary f)
        {
            status.Text = "Asking you for \"" + f.Name + "\"'s Open password - look for Velora's own window on this screen...";
            ActivityResult result = await client.AskActivityAsync(f.Id);
            if (!result.Ok)
            {
                status.Text = "Could not read the activity for \"" + f.Name + "\": " + result.Message;
                return;
            }
            status.Text = "";
            currentFolder = f;
            current = result;
            folderTitle.Text = f.Name;
            searchBox.Text = "";
            kindBox.SelectedIndex = 0;
            chooserPanel.Visibility = Visibility.Collapsed;
            logPanel.Visibility = Visibility.Visible;
            DrawBadge();
            DrawEntries();
            StartWatch();
        }

        private void DrawBadge()
        {
            bool ok = current.Integrity == "OK";
            integrityBadge.Foreground = ok ? Brushes.DarkGreen : Brushes.DarkRed;
            integrityBadge.Text = ok
                ? "Sealed log verified - nothing was changed or removed"
                : "Log integrity BROKEN" + (string.IsNullOrEmpty(current.Why) ? "" : ": " + current.Why) + ". Someone may have tried to hide what happened.";
        }

        private void DrawEntries()
        {
            if (current == null) return;
            entriesPanel.Children.Clear();
            string kind = ((ComboBoxItem)kindBox.SelectedItem).Tag as string;
            string[] words = (searchBox.Text ?? "").ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            IEnumerable<ActivityEntry> shown = current.Entries.Where(e =>
                (kind == "all" || e.Kind == kind) &&
                words.All(w => (e.Text + " " + e.Detail + " " + e.Folder).ToLowerInvariant().Contains(w)));

            string lastDay = null;
            int count = 0;
            foreach (ActivityEntry e in shown)
            {
                count++;
                string day = e.T.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(e.T.Value).LocalDateTime.ToString("dd-MM-yyyy") : (e.When ?? "");
                if (day != lastDay)
                {
                    lastDay = day;
                    entriesPanel.Children.Add(new TextBlock { Text = day, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 12, 0, 4) });
                }
                StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                string time = e.T.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(e.T.Value).LocalDateTime.ToString("HH:mm:ss") : "";
                line.Children.Add(new TextBlock { Text = time, Width = 70, Foreground = Brushes.Gray });
                string label = e.Text + (!string.IsNullOrEmpty(e.Folder) && e.Folder != currentFolder.Name ? "  (" + e.Folder + ")" : "");
                line.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
                entriesPanel.Children.Add(line);
                if (!string.IsNullOrEmpty(e.Detail) && e.Detail != e.Text)
                    entriesPanel.Children.Add(new TextBlock { Text = e.Detail, Margin = new Thickness(70, 0, 0, 4), Foreground = Brushes.DimGray, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap });
            }
            if (count == 0) entriesPanel.Children.Add(new TextBlock { Text = current.Entries.Count == 0 ? "Nothing recorded yet." : "Nothing matches.", Foreground = Brushes.Gray, Margin = new Thickness(0, 12, 0, 0) });
        }

        /// <summary>Polls /api/v1/activity/live every 3 seconds for up to 10 minutes while this folder's log stays open,
        /// the same window Velora's own watch key allows - mirrors app/js/views/activity.js's watch().</summary>
        private void StartWatch()
        {
            StopWatch();
            if (string.IsNullOrEmpty(current.Watch)) return;
            liveNote.Text = "\u25CF Live: new activity appears here by itself, for 10 minutes.";
            bool busy = false;
            watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            watchTimer.Tick += async delegate
            {
                if (busy || current == null || string.IsNullOrEmpty(current.Watch)) return;
                busy = true;
                try
                {
                    ActivityResult more = await client.GetActivityLiveAsync(current.Watch);
                    if (more == null)
                    {
                        StopWatch();
                        liveNote.Text = "Live updates have stopped (10 minutes).";
                    }
                    else if (more.Entries.Count > 0)
                    {
                        current.Entries.InsertRange(0, more.Entries);
                        current.Integrity = more.Integrity;
                        current.Why = more.Why;
                        DrawBadge();
                        DrawEntries();
                    }
                }
                catch (Exception ex) { Program.LogError("ActivityPage.watch", ex); }
                busy = false;
            };
            watchTimer.Start();
        }

        private void StopWatch()
        {
            if (watchTimer == null) return;
            watchTimer.Stop();
            watchTimer = null;
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (current == null || currentFolder == null) return;
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog();
            string safe = string.Join("_", currentFolder.Name.Split(Path.GetInvalidFileNameChars()));
            dlg.FileName = "Velora activity - " + safe + ".txt";
            dlg.Filter = "Text file (*.txt)|*.txt";
            if (dlg.ShowDialog() != true) return;
            try
            {
                List<string> lines = new List<string> {
                    "Velora activity - " + currentFolder.Name,
                    "Integrity: " + current.Integrity + (string.IsNullOrEmpty(current.Why) ? "" : " (" + current.Why + ")"),
                    "Exported: " + DateTime.Now,
                    ""
                };
                foreach (ActivityEntry en in current.Entries)
                {
                    string when = en.T.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(en.T.Value).LocalDateTime.ToString() : (en.When ?? "");
                    string line = when + "\t" + (string.IsNullOrEmpty(en.Folder) ? "(all)" : en.Folder) + "\t" + en.Text;
                    if (!string.IsNullOrEmpty(en.Detail) && en.Detail != en.Text) line += "\r\n\t" + en.Detail.Replace("\n", "\n\t");
                    lines.Add(line);
                }
                File.WriteAllLines(dlg.FileName, lines);
                status.Text = "Saved to " + dlg.FileName;
            }
            catch (Exception ex) { Program.LogError("ActivityPage.Export", ex); status.Text = "Could not save the export: " + ex.Message; }
        }
    }
}
