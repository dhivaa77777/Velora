// Velora (native) - GalleryPage.cs: milestone 1's page, moved out of the old single-window MainWindow.cs so the
// shell can hold more than one page. Behaviour is unchanged: see your protected folders, open one with its Open
// password (typed into Velora's own existing native window), see that folder's photos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VeloraNative
{
    public sealed class GalleryPage : INativePage
    {
        private readonly VeloraClient client;
        private readonly DockPanel root;
        private readonly TextBlock status;
        private readonly ListBox folderList;
        private readonly Button openButton;
        private readonly WrapPanel photoPanel;
        private readonly TextBlock photoCaption;
        private List<FolderSummary> folders = new List<FolderSummary>();
        private bool loadedOnce;

        public string NavLabel { get { return "Gallery"; } }
        public FrameworkElement Root { get { return root; } }

        public GalleryPage(VeloraClient client)
        {
            this.client = client;
            root = new DockPanel();

            status = new TextBlock();
            status.Margin = new Thickness(0, 0, 0, 10);
            status.FontSize = 13;
            status.TextWrapping = TextWrapping.Wrap;
            status.Text = "...";
            DockPanel.SetDock(status, Dock.Top);
            root.Children.Add(status);

            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(body);

            StackPanel left = new StackPanel();
            left.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(left, 0);
            body.Children.Add(left);

            TextBlock foldersLabel = new TextBlock();
            foldersLabel.Text = "Your protected folders";
            foldersLabel.FontWeight = FontWeights.Bold;
            foldersLabel.Margin = new Thickness(0, 0, 0, 6);
            left.Children.Add(foldersLabel);

            folderList = new ListBox();
            folderList.Height = 420;
            folderList.DisplayMemberPath = "Display";
            folderList.SelectionChanged += delegate { openButton.IsEnabled = folderList.SelectedItem != null; };
            left.Children.Add(folderList);

            openButton = new Button();
            openButton.Content = "Open this folder";
            openButton.Margin = new Thickness(0, 10, 0, 0);
            openButton.Padding = new Thickness(10, 6, 10, 6);
            openButton.IsEnabled = false;
            openButton.Click += OpenButton_Click;
            left.Children.Add(openButton);

            Button refresh = new Button();
            refresh.Content = "Refresh list";
            refresh.Margin = new Thickness(0, 6, 0, 0);
            refresh.Padding = new Thickness(10, 6, 10, 6);
            refresh.Click += delegate { Wrap(RefreshFoldersAsync()); };
            left.Children.Add(refresh);

            DockPanel rightPanel = new DockPanel();
            Grid.SetColumn(rightPanel, 1);
            body.Children.Add(rightPanel);

            photoCaption = new TextBlock();
            photoCaption.Margin = new Thickness(0, 0, 0, 8);
            photoCaption.FontWeight = FontWeights.Bold;
            DockPanel.SetDock(photoCaption, Dock.Top);
            rightPanel.Children.Add(photoCaption);

            ScrollViewer scroller = new ScrollViewer();
            scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            rightPanel.Children.Add(scroller);

            photoPanel = new WrapPanel();
            scroller.Content = photoPanel;
        }

        public System.Threading.Tasks.Task OnShowAsync()
        {
            if (loadedOnce) return System.Threading.Tasks.Task.CompletedTask;
            loadedOnce = true;
            return RefreshFoldersAsync();
        }

        private async void Wrap(System.Threading.Tasks.Task t)
        {
            try { await t; }
            catch (Exception ex) { Program.LogError("GalleryPage", ex); status.Text = "Something went wrong: " + ex.Message; }
        }

        // WPF's DisplayMemberPath binds through reflection to real CLR properties only, never plain public fields -
        // with fields here the row was still selectable (ListBox just holds objects) but its text never drew, which
        // is why the list looked empty even once folders really were loaded.
        private sealed class FolderRow
        {
            public FolderSummary Folder { get; set; }
            public string Display { get; set; }
        }

        private async System.Threading.Tasks.Task RefreshFoldersAsync()
        {
            status.Text = "Reading your folder list...";
            folders = await client.GetFoldersAsync();
            folderList.Items.Clear();
            foreach (FolderSummary f in folders)
            {
                string state = f.State == "open" ? "open" : f.State == "missing" ? "not found" : "locked";
                folderList.Items.Add(new FolderRow { Folder = f, Display = f.Name + "  (" + state + ")" });
            }
            status.Text = folders.Count == 0
                ? "You have no protected folders yet."
                : "Choose a folder, then \"Open this folder\".";
        }

        private async void OpenButton_Click(object sender, RoutedEventArgs e)
        {
            FolderRow row = folderList.SelectedItem as FolderRow;
            if (row == null) return;
            openButton.IsEnabled = false;
            try { await OpenSelectedAsync(row); }
            catch (Exception ex)
            {
                Program.LogError("GalleryPage.OpenButton_Click", ex);
                status.Text = "Something went wrong opening \"" + row.Folder.Name + "\": " + ex.Message;
            }
            openButton.IsEnabled = true;
        }

        private async System.Threading.Tasks.Task OpenSelectedAsync(FolderRow row)
        {
            if (row.Folder.State == "open")
            {
                await LoadGalleryAsync(row.Folder);
                return;
            }

            status.Text = "Asking you for \"" + row.Folder.Name + "\"'s Open password - look for Velora's own window on this screen...";
            PromptAnswer answer = await client.OpenFolderAsync(row.Folder.Id);
            if (answer.State == "allowed")
            {
                status.Text = "Opened. Reading its photos...";
                row.Folder.State = "open";
                await LoadGalleryAsync(row.Folder);
            }
            else if (answer.State == "refused" || answer.State == "cancelled")
            {
                status.Text = "Not opened: " + (string.IsNullOrEmpty(answer.Message) ? "you did not finish the password window." : answer.Message);
            }
            else
            {
                status.Text = "Could not open \"" + row.Folder.Name + "\": " + (string.IsNullOrEmpty(answer.Message) ? answer.State : answer.Message);
            }
        }

        private async System.Threading.Tasks.Task LoadGalleryAsync(FolderSummary folder)
        {
            photoPanel.Children.Clear();
            photoCaption.Text = "\"" + folder.Name + "\" - loading photos...";
            List<PhotoEntry> photos;
            try { photos = await client.GetLibraryAsync(delegate(string s) { photoCaption.Text = "\"" + folder.Name + "\" - " + s; }); }
            catch (Exception ex) { photoCaption.Text = "Could not read the photos: " + ex.Message; return; }

            photoCaption.Text = "\"" + folder.Name + "\" - " + photos.Count + " photo" + (photos.Count == 1 ? "" : "s");
            const int cap = 200;        // milestone 1: a plain grid, not yet the full gallery - a sensible limit for now
            int shown = 0;
            foreach (PhotoEntry p in photos)
            {
                if (shown++ >= cap) break;
                Border tile = new Border();
                tile.Width = 150;
                tile.Height = 150;
                tile.Margin = new Thickness(4);
                tile.Background = Brushes.Gainsboro;
                photoPanel.Children.Add(tile);
                LoadThumbnailAsync(p.Key, tile);
            }
            if (photos.Count > cap) photoCaption.Text += " (showing the first " + cap + ")";
        }

        private async void LoadThumbnailAsync(string key, Border tile)
        {
            byte[] bytes;
            try { bytes = await client.GetImageAsync(key, 'g'); }
            catch { bytes = null; }
            if (bytes == null) return;
            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                Image img = new Image();
                img.Source = bmp;
                img.Stretch = Stretch.UniformToFill;
                tile.Child = img;
            }
            catch { /* a photo that fails to decode just stays a blank tile */ }
        }
    }
}
