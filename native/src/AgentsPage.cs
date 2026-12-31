// Velora (native) - AgentsPage.cs: the agents (core/AgentBoard.cs), each with its own on/off switch, and anything
// one currently wants to say with its own buttons - same data and calls as app/js/core/agents.js and
// app/js/views/settings/agents.js. "No AI and no internet. They rest when Velora rests, and they only look inside
// a folder while it is open" (the web page's own words, kept here).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VeloraNative
{
    public sealed class AgentsPage : INativePage
    {
        private readonly VeloraClient client;
        private readonly ScrollViewer root;
        private readonly StackPanel content;
        private readonly TextBlock status;
        private bool loadedOnce;

        public string NavLabel { get { return "Agents"; } }
        public FrameworkElement Root { get { return root; } }

        public AgentsPage(VeloraClient client)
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
            catch (Exception ex) { Program.LogError("AgentsPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        private async System.Threading.Tasks.Task RefreshAsync()
        {
            status.Text = "Reading your agents...";
            AgentsResult r;
            try { r = await client.GetAgentsAsync(); }
            catch (Exception ex) { Program.LogError("AgentsPage.Refresh", ex); status.Text = "Could not read the agents: " + ex.Message; return; }
            status.Text = "";
            Draw(r);
        }

        private void Draw(AgentsResult r)
        {
            while (content.Children.Count > 2) content.Children.RemoveAt(2);

            if (r.Notices.Count > 0)
            {
                content.Children.Add(new TextBlock { Text = "From your agents", FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, 0, 0, 6) });
                foreach (AgentNotice n in r.Notices) content.Children.Add(NoticeCard(n));
            }

            content.Children.Add(new TextBlock { Text = "Agents", FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(0, 10, 0, 6) });
            foreach (AgentInfo a in r.Agents) content.Children.Add(AgentRow(a));
            content.Children.Add(new TextBlock
            {
                Text = "Small parts inside Velora itself: no AI and no internet. They rest when Velora rests, and they only look inside a folder while it is open.",
                Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0)
            });
        }

        private UIElement AgentRow(AgentInfo a)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            CheckBox sw = new CheckBox { IsChecked = a.On, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 10, 0) };
            sw.Click += delegate { Wrap(ToggleAsync(a, sw.IsChecked == true)); };
            DockPanel.SetDock(sw, Dock.Left);
            row.Children.Add(sw);
            StackPanel text = new StackPanel();
            text.Children.Add(new TextBlock { Text = a.Name, FontWeight = FontWeights.SemiBold });
            text.Children.Add(new TextBlock { Text = a.What, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(text);
            return row;
        }

        private UIElement NoticeCard(AgentNotice n)
        {
            Border b = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
            StackPanel s = new StackPanel();
            b.Child = s;
            s.Children.Add(new TextBlock { Text = n.Text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (!string.IsNullOrEmpty(n.Detail)) s.Children.Add(new TextBlock { Text = n.Detail, Foreground = Brushes.Gray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            foreach (AgentNoticeButton btn in n.Buttons)
            {
                Button ui = new Button { Content = btn.Label, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 8, 0) };
                AgentNotice capturedNotice = n;
                AgentNoticeButton capturedButton = btn;
                ui.Click += delegate
                {
                    if (capturedButton.Id.StartsWith("#"))
                    {
                        // a page jump: no page router of our own yet to send it to - the folder/settings pages it
                        // points at (e.g. a particular vault) are reachable from their own nav entries already.
                        status.Text = "Open \"" + NavLabelFor(capturedButton.Id) + "\" from the left to see this.";
                        return;
                    }
                    Wrap(PressAsync(capturedNotice, capturedButton));
                };
                buttons.Children.Add(ui);
            }
            s.Children.Add(buttons);
            return b;
        }

        private static string NavLabelFor(string hashRoute)
        {
            if (hashRoute.IndexOf("activity", StringComparison.OrdinalIgnoreCase) >= 0) return "Activity";
            if (hashRoute.IndexOf("device", StringComparison.OrdinalIgnoreCase) >= 0) return "Devices";
            return hashRoute;
        }

        private async System.Threading.Tasks.Task ToggleAsync(AgentInfo a, bool on)
        {
            AgentsResult r;
            try { r = await client.SetAgentOnAsync(a.Id, on); }
            catch (ApiException ex) { status.Text = ex.Message; return; }
            Draw(r);
        }

        private async System.Threading.Tasks.Task PressAsync(AgentNotice n, AgentNoticeButton b)
        {
            AgentsResult r;
            try { r = await client.PressAgentButtonAsync(n.Agent, n.Id, b.Id); }
            catch (ApiException ex) { status.Text = ex.Message; return; }
            Draw(r);
        }
    }
}
