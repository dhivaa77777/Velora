// Velora (native) - MainWindow.cs: the shell. Connects once (the native "Allow this window?" question, exactly
// like a browser tab asks - see VeloraClient.cs), then shows a row of pages down the left (Gallery, Activity, and
// more to come) and swaps the content area between them. Each page is its own class (GalleryPage.cs,
// ActivityPage.cs, ...) implementing INativePage.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace VeloraNative
{
    public sealed class MainWindow : Window
    {
        private readonly VeloraClient client;
        private readonly TextBlock connectStatus;
        private readonly Button retryButton;
        private readonly StackPanel navPanel;
        private readonly ContentControl content;
        private readonly List<INativePage> pages = new List<INativePage>();
        private INativePage current;
        private bool connected;

        public MainWindow()
        {
            Title = "Velora (native, early build)";
            Width = 1050;
            Height = 700;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            client = new VeloraClient(VeloraClient.DiscoverPort());

            DockPanel root = new DockPanel();
            Content = root;

            DockPanel topBar = new DockPanel { Margin = new Thickness(12, 12, 12, 8) };
            DockPanel.SetDock(topBar, Dock.Top);
            root.Children.Add(topBar);

            connectStatus = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap };

            retryButton = new Button
            {
                Content = "Try again",
                Margin = new Thickness(0, 6, 0, 0),
                Padding = new Thickness(10, 4, 10, 4),
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed
            };
            retryButton.Click += delegate { ConnectAsync(); };

            StackPanel topStack = new StackPanel();
            topStack.Children.Add(connectStatus);
            topStack.Children.Add(retryButton);
            topBar.Children.Add(topStack);

            Grid body = new Grid { Margin = new Thickness(12, 0, 12, 12) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(body);

            navPanel = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
            Grid.SetColumn(navPanel, 0);
            body.Children.Add(navPanel);

            Border contentBorder = new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, 0) };
            Grid.SetColumn(contentBorder, 1);
            body.Children.Add(contentBorder);

            content = new ContentControl();
            contentBorder.Child = content;

            pages.Add(new GalleryPage(client));
            pages.Add(new ActivityPage(client));
            pages.Add(new DevicesPage(client));
            pages.Add(new AgentsPage(client));
            pages.Add(new BeamPage(client));
            pages.Add(new SettingsPage(client));
            foreach (INativePage p in pages)
            {
                INativePage page = p;
                Button navButton = new Button
                {
                    Content = page.NavLabel,
                    Margin = new Thickness(0, 0, 0, 6),
                    Padding = new Thickness(10, 8, 10, 8),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    IsEnabled = false,
                    Tag = page
                };
                navButton.Click += delegate { ShowPage(page); };
                navPanel.Children.Add(navButton);
            }

            Loaded += delegate { ConnectAsync(); };
        }

        private async void ConnectAsync()
        {
            retryButton.Visibility = Visibility.Collapsed;
            connectStatus.Text = "Connecting to Velora on this PC...";
            SetNavEnabled(false);
            try
            {
                bool ok = await client.EnsureSessionAsync(delegate(string s) { connectStatus.Text = s; });
                if (!ok)
                {
                    retryButton.Visibility = Visibility.Visible;
                    return;
                }
                connected = true;
                connectStatus.Text = "Connected.";
                SetNavEnabled(true);
                if (current == null) ShowPage(pages[0]);
            }
            catch (Exception ex)
            {
                Program.LogError("MainWindow.ConnectAsync", ex);
                connectStatus.Text = "Could not reach Velora: " + ex.Message + " (is Velora running on this PC?)";
                retryButton.Visibility = Visibility.Visible;
            }
        }

        private void SetNavEnabled(bool enabled)
        {
            foreach (object o in navPanel.Children)
            {
                Button b = o as Button;
                if (b != null) b.IsEnabled = enabled;
            }
        }

        private async void ShowPage(INativePage page)
        {
            if (!connected) return;
            current = page;
            content.Content = page.Root;
            foreach (object o in navPanel.Children)
            {
                Button b = o as Button;
                if (b != null) b.FontWeight = ReferenceEquals(b.Tag, page) ? FontWeights.Bold : FontWeights.Normal;
            }
            try { await page.OnShowAsync(); }
            catch (Exception ex) { Program.LogError("MainWindow.ShowPage", ex); connectStatus.Text = "Something went wrong opening that page: " + ex.Message; }
        }
    }
}
