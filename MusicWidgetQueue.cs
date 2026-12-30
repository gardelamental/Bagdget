using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

sealed partial class MusicWidget
{
    static readonly Lazy<BitmapSource?> SpotifyLogo = new(LoadSpotifyLogo);
    readonly StackPanel queueRows = new();
    readonly TextBlock queueCaption = Text("", 13, true);
    readonly TextBlock queueHint = Text("", 11);
    readonly Button queueFlat = new();
    readonly Button queueDepth = new();
    readonly UniformGrid queueOptions = new() { Rows = 1 };
    readonly StackPanel queueHeading = new() { RenderTransformOrigin = new Point(.5, .5) };
    readonly DockPanel queueToolbar = new() { RenderTransformOrigin = new Point(.5, .5) };
    Border? queue;
    Button? spotifyAttribution;
    Button? manualEdit;
    ScrollViewer? queueScroll;
    PlayingTrack? queueTrack;
    SpotifyQueueSnapshot? spotifyQueue;
    YouTubeQueueSnapshot? youtubeQueue;
    string? spotifyError;
    DateTimeOffset spotifyNextRead;
    bool spotifyReading;
    Brush? queueAccent;
    const int MinimumQueuePlaces = 5;

    void AddQueue(StackPanel body, Theme theme, Action<Window>? editQueue, Action? toggleBackground)
    {
        queueAccent = Windows11.Brush(theme.Accent);
        var toggle = new Button();
        StyleQueueButton(toggle, "File d’attente  ▾");
        toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        queueToolbar.Margin = new Thickness(0, 7, 0, 0);
        queueToolbar.RenderTransform = optionsAngle;
        if (compactLayout && toggleBackground is not null)
        {
            var background = Control("\uE790", "Basculer le fond du mode Sans 3D", toggleBackground);
            backgroundShortcut = background;
            background.Height = 25;
            background.Margin = new Thickness(7, 0, 0, 0);
            DockPanel.SetDock(background, System.Windows.Controls.Dock.Right);
            queueToolbar.Children.Add(background);
        }
        queueToolbar.Children.Add(toggle);
        body.Children.Add(queueToolbar);

        var header = new StackPanel();
        StyleQueueButton(queueDepth, "3D");
        StyleQueueButton(queueFlat, "Sans 3D");
        queueDepth.Click += (_, _) => SetQueuePerspective(true);
        queueFlat.Click += (_, _) => SetQueuePerspective(false);
        queueOptions.Children.Add(queueDepth);
        queueOptions.Children.Add(queueFlat);
        if (editQueue is not null)
        {
            manualEdit = new Button { Visibility = Visibility.Collapsed };
            StyleQueueButton(manualEdit, "Éditer la file");
            manualEdit.Click += (_, _) => editQueue(this);
            queueOptions.Children.Add(manualEdit);
        }
        queueDepth.Margin = queueFlat.Margin = new Thickness(0, 0, 5, 0);
        queueHeading.RenderTransform = optionsAngle;
        header.Children.Add(queueHeading);
        queueHeading.Children.Add(queueOptions);
        queueCaption.Margin = new Thickness(1, 8, 0, 0);
        queueHeading.Children.Add(queueCaption);
        spotifyAttribution = new Button();
        StyleQueueButton(spotifyAttribution, "Ouvrir Spotify");
        spotifyAttribution.HorizontalAlignment = HorizontalAlignment.Left;
        spotifyAttribution.Margin = new Thickness(0, 5, 0, 0);
        spotifyAttribution.Visibility = Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(spotifyAttribution, "Ouvrir Spotify");
        spotifyAttribution.Click += (_, _) => OpenSpotify(new Uri("https://open.spotify.com/"));
        queueHeading.Children.Add(spotifyAttribution);
        queueHint.TextWrapping = TextWrapping.Wrap;
        queueHint.Foreground = Windows11.Brush("#CDD1DE");
        queueHint.Margin = new Thickness(1, 3, 0, 6);
        queueHeading.Children.Add(queueHint);
        queueScroll = new ScrollViewer
        {
            Content = queueRows, MaxHeight = 267, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false
        };
        FitQueueToScreen();
        chrome.StyleScrollbar(queueScroll);
        header.Children.Add(queueScroll);
        queue = new Border
        {
            Child = header, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8),
            BorderBrush = Windows11.Brush("#37DCE0F0"), BorderThickness = new Thickness(1),
            Background = MainWindow.Metal("#4D535E75", "#B21B202B"),
            CornerRadius = new CornerRadius(10), Visibility = Visibility.Collapsed
        };
        body.Children.Add(queue);

        toggle.Click += (_, _) =>
        {
            bool open = queue.Visibility != Visibility.Visible;
            queue.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggle.Content = open ? "File d’attente  ▴" : "File d’attente  ▾";
            if (open)
            {
                PollYouTubeQueue();
                RefreshQueue();
                WakeSpotifyQueue();
            }
        };
    }

    double ControlHeightBudget => (compactLayout ? 168 : 220)
        + 88 * (textScale - 1) + 100 * (buttonScale - 1);

    void FitQueueToScreen()
    {
        if (queueScroll is not null)
        {
            double space = Math.Max(1, DisplayTarget.Selected.WorkArea.Height - 16) / scale.ScaleY - ControlHeightBudget;
            if (!compactLayout && picture.Visibility == Visibility.Visible)
            {
                picture.Height = Math.Clamp(space - 60, 65, 225);
                space -= picture.Height;
            }
            queueScroll.MaxHeight = Math.Clamp(space, 34 * textScale, 267 + 105 * (textScale - 1));
        }
    }

    void ApplyQueueOpacity(double opacity)
    {
        if (queue is null) return;
        queue.Background.Opacity = opacity;
        queue.BorderBrush.Opacity = opacity;
    }

    void ApplyQueuePerspective(bool enabled)
    {
        optionsAngle.AngleY = enabled ? -6 : 0;
        queueOptions.HorizontalAlignment = enabled ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        queueOptions.Margin = enabled ? new Thickness(0, 4, 0, 7) : new Thickness(0);
        queueHeading.Margin = enabled ? new Thickness(0, 0, 0, 6) : new Thickness(0);
        queueToolbar.Margin = enabled ? new Thickness(0, 7, 0, 7) : new Thickness(0, 7, 0, 0);
        queueCaption.Effect = queueHint.Effect = enabled ? textContrast : null;
        if (queue is not null)
            queue.Padding = enabled ? new Thickness(1, 7, 1, 0) : new Thickness(8);
    }

    void SetQueueTrack(PlayingTrack? track)
    {
        bool changed = queueTrack?.Title != track?.Title || queueTrack?.Artist != track?.Artist || queueTrack?.Source != track?.Source ||
            queueTrack?.DurationSeconds != track?.DurationSeconds;
        queueTrack = track;
        if (changed) RefreshQueue();
    }

    void PollYouTubeQueue()
    {
        var active = YouTubeQueueBridge.Instance.Fresh;
        if (ReferenceEquals(youtubeQueue, active)) return;
        youtubeQueue = active;
        RefreshQueue();
    }

    internal void WakeSpotifyQueue()
    {
        spotifyNextRead = default;
        if (!SpotifyQueueClient.Current.Connected) { spotifyQueue = null; spotifyError = null; }
        RefreshQueue();
        _ = PollSpotifyQueue();
    }

    async System.Threading.Tasks.Task PollSpotifyQueue()
    {
        if (closed || spotifyReading || queue?.Visibility != Visibility.Visible ||
            queueTrack?.Source is not ("Spotify" or "Lecture Windows") ||
            !SpotifyQueueClient.Current.Connected || DateTimeOffset.UtcNow < spotifyNextRead) return;
        spotifyReading = true;
        spotifyNextRead = DateTimeOffset.UtcNow.AddSeconds(7);
        try
        {
            var snapshot = await SpotifyQueueClient.Current.ReadAsync();
            if (!SpotifyQueueClient.Current.Connected) return;
            bool same = Equals(spotifyQueue?.Title, snapshot?.Title) && Equals(spotifyQueue?.Artist, snapshot?.Artist) &&
                ((spotifyQueue?.Upcoming ?? []).SequenceEqual(snapshot?.Upcoming ?? []));
            if (same && spotifyError is null) return;
            spotifyQueue = snapshot;
            spotifyError = null;
            if (!closed) RefreshQueue();
        }
        catch (Exception error) when (error is InvalidOperationException or System.Net.Http.HttpRequestException or
            System.Text.Json.JsonException or System.IO.IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or OperationCanceledException)
        {
            spotifyQueue = null;
            spotifyError = error is InvalidOperationException ? error.Message : "La file Spotify est momentanément indisponible.";
            spotifyNextRead = DateTimeOffset.UtcNow.AddSeconds(30);
            if (!closed) RefreshQueue();
        }
        finally { spotifyReading = false; }
    }

    void SetQueuePerspective(bool perspective)
    {
        var current = MusicPreferences.Current;
        if (current.QueueIn3D == perspective) return;
        try
        {
            MusicPreferences.Save(current with { QueueIn3D = perspective });
            ApplyPlayerPerspective(perspective, current.BackgroundOpacity / 100.0);
            RefreshQueue();
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, error.Message, "Bagdget");
        }
    }

    void RefreshQueue(MusicPreferences? current = null)
    {
        if (queue?.Visibility != Visibility.Visible) return;
        var preferences = current ?? MusicPreferences.Current;
        var playlist = preferences.Playlists.FirstOrDefault(item => item.Address == preferences.ActivePlaylist);
        PlayingTrack? playing = queueTrack is { Title.Length: > 0 } ? queueTrack : null;
        bool liveYouTube = youtubeQueue?.Matches(playing) == true;
        bool liveSpotify = !liveYouTube && spotifyQueue?.Matches(playing) == true;
        bool live = liveYouTube || liveSpotify;
        bool waitingYouTube = !live && (playing?.Source == "YouTube Music" ||
            (playing?.Source is null or "Lecture Windows") && preferences.YouTubePairingCode is not null);
        if (manualEdit is not null)
            manualEdit.Visibility = !live && !waitingYouTube && (playlist is not null || preferences.LocalQueue is { Length: > 0 })
                ? Visibility.Visible : Visibility.Collapsed;
        if (spotifyAttribution is not null)
        {
            if (liveSpotify && spotifyAttribution.Content is string && SpotifyLogo.Value is { } bitmap)
            {
                var mark = new Image { Source = bitmap, Width = 75, Height = 25, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
                spotifyAttribution.Content = mark;
            }
            spotifyAttribution.Visibility = liveSpotify ? Visibility.Visible : Visibility.Collapsed;
        }
        var tracks = liveYouTube ? youtubeQueue!.Upcoming : liveSpotify ? spotifyQueue!.Upcoming
            : waitingYouTube ? [] : (playlist is null ? preferences.LocalQueue : playlist.Tracks) ?? [];
        bool perspective = preferences.QueueIn3D;
        queueDepth.BorderBrush = perspective ? queueAccent : Windows11.Brush("#40EBEDF5");
        queueFlat.BorderBrush = !perspective ? queueAccent : Windows11.Brush("#40EBEDF5");
        queueDepth.Tag = perspective ? "sélectionné" : null;
        queueFlat.Tag = perspective ? null : "sélectionné";
        queueRows.Margin = perspective ? new Thickness(4, 22, 6, 22) : new Thickness(0, 3, 0, 2);
        queueRows.Children.Clear();
        queueScroll?.ScrollToTop();

        int index = !live && playing is not null ? Array.FindIndex(tracks, candidate => candidate.IsCurrent(playing)) : -1;
        int start = index + 1;
        int remaining = tracks.Length - start;
        string count = remaining == 1 ? "1 titre" : $"{remaining} titres";
        queueCaption.Text = liveYouTube ? $"{youtubeQueue!.Service} en direct  ·  {count}"
            : liveSpotify ? $"Spotify en direct  ·  {count}"
            : waitingYouTube ? "File YouTube"
            : remaining > 0 ? $"{playlist?.Name ?? "À suivre"}  ·  {count}" : playlist?.Name ?? "À suivre";
        queueHint.Text = live ? (remaining == 0 ? "Le lecteur n’affiche aucun titre à suivre." : "")
            : waitingYouTube ? (preferences.YouTubePairingCode is null ? "Ouvre Widgets → Connecter YouTube."
                : "Attente du mix ou de la file « À suivre » dans le navigateur.")
            : playing?.Source == "Spotify" && spotifyError is not null ? spotifyError
            : remaining == 0 ? "Aucune file active disponible."
            : index < 0 ? "Ordre de la liste enregistrée" : "";
        queueHint.Visibility = queueHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < Math.Max(MinimumQueuePlaces, remaining); i++)
            queueRows.Children.Add(QueueRow(i < remaining ? tracks[start + i] : null, perspective, i));
    }

    Border QueueRow(MusicQueueTrack? track, bool perspective, int depth)
    {
        var body = new DockPanel();
        var duration = Text(track?.Duration ?? "—", 11 * textScale, true);
        duration.FontFamily = new FontFamily("Consolas");
        duration.VerticalAlignment = VerticalAlignment.Center;
        duration.Foreground = Windows11.Brush(track is null ? "#8F98AC" : "#ECE8FC");
        duration.Margin = new Thickness(9, 0, 0, 0);
        DockPanel.SetDock(duration, System.Windows.Controls.Dock.Right);
        body.Children.Add(duration);

        var position = Text((depth + 1).ToString("00"), 11 * textScale, true);
        position.FontFamily = new FontFamily("Consolas");
        position.Foreground = Windows11.Brush(track is not null && depth == 0 ? "#F0E7FF" : "#A8AFC5");
        position.Width = 22 * textScale;
        position.VerticalAlignment = VerticalAlignment.Center;
        position.Margin = new Thickness(0, 0, 7, 0);
        DockPanel.SetDock(position, System.Windows.Controls.Dock.Left);
        body.Children.Add(position);
        var label = Text(track?.Title ?? "—", 12 * textScale, track is not null);
        if (track?.SpotifyLink is { } address)
        {
            label.Inlines.Clear();
            var link = new Hyperlink(new Run(track.Title)) { NavigateUri = address, Foreground = label.Foreground };
            link.RequestNavigate += (_, e) => { e.Handled = true; OpenSpotify(e.Uri); };
            label.Inlines.Add(link);
        }
        if (track is null) label.Foreground = Windows11.Brush("#A9AFC1");
        label.VerticalAlignment = VerticalAlignment.Center;
        body.Children.Add(label);
        var slab = new Grid();
        slab.Children.Add(body);
        var edge = new Border
        {
            Background = perspective && depth != 0 ? MainWindow.Metal("#799EACE1", "#25C2CDFA")
                : depth == 0 && track is not null ? queueAccent : Windows11.Brush("#3D9EAAD2"),
            Height = perspective && depth == 0 ? 2 : 1,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(-4, 0, -4, -4),
            IsHitTestVisible = false
        };
        slab.Children.Add(edge);
        var row = new Border
        {
            Child = slab, Background = perspective ? null : track is null ? MainWindow.Metal("#80494E64", "#85252A3A")
                : depth == 0 ? MainWindow.Metal("#EA655889", "#EC35304D") : MainWindow.Metal("#D3545A70", "#ED272D40"),
            BorderBrush = depth == 0 && track is not null ? queueAccent : Windows11.Brush("#68ACB6D4"),
            BorderThickness = new Thickness(perspective ? 0 : 1), CornerRadius = new CornerRadius(7),
            Height = 34 * textScale, Margin = new Thickness(0, 0, 0, perspective ? 8 : 5),
            Padding = new Thickness(8, 4, 8, 5),
            ToolTip = track is null ? null : chrome.Tooltip(track.Title)
        };
        if (perspective)
        {
            row.RenderTransformOrigin = new Point(.5, .5);
            double recession = Math.Min(6, depth) * .018;
            row.RenderTransform = new SkewTransform(0, -7);
            row.Opacity = 1 - recession;
            row.Effect = textContrast;
        }
        return row;
    }

    void OpenSpotify(Uri address)
    {
        try { using var browser = Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        { MessageBox.Show(this, error.Message, "Bagdget"); }
    }

    static BitmapSource? LoadSpotifyLogo()
    {
        try
        {
            using var stream = typeof(MusicWidget).Assembly.GetManifestResourceStream("Bagdget.SpotifyLogo.png");
            if (stream is null) return null;
            var logo = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            logo.Freeze();
            return logo;
        }
        catch (Exception error) when (error is System.IO.IOException or FormatException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    void StyleQueueButton(Button button, string label)
    {
        button.Content = label;
        button.Template = MainWindow.ButtonTemplate;
        button.Background = MainWindow.Metal("#4B5366", "#2B3140");
        button.Foreground = Windows11.Brush("#EEF0F8");
        button.BorderBrush = Windows11.Brush("#40EBEDF5");
        button.BorderThickness = new Thickness(1);
        button.Padding = new Thickness(8, 2, 8, 2);
        button.FontSize = 11;
        button.MinHeight = 23;
        button.Cursor = Cursors.Hand;
        musicButtons.Add(button);
    }
}
