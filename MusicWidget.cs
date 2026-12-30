using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Atelier;

record PlaylistLink(string Name, string Provider, string Address, MusicQueueTrack[]? Tracks = null)
{
    internal static PlaylistLink? Parse(string name, string address)
    {
        if (name.Trim().Length is < 1 or > 70 || address.Length > 2048 ||
            !Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0) return null;

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        bool PathHasPlaylist() => Array.IndexOf(parts, "playlist") is var i && i >= 0 && i < parts.Length - 1;
        string? provider = uri.IdnHost switch
        {
            "open.spotify.com" when PathHasPlaylist() => "Spotify",
            "spotify.link" when parts.Length == 1 => "Spotify",
            "www.deezer.com" or "deezer.com" when PathHasPlaylist() => "Deezer",
            "link.deezer.com" or "deezer.page.link" when parts.Length > 0 => "Deezer",
            "music.apple.com" when PathHasPlaylist() => "Apple Music",
            "music.youtube.com" or "www.youtube.com" or "youtube.com" when parts.FirstOrDefault() is "playlist" or "watch"
                && uri.Query.TrimStart('?').Split('&').Any(part => part.StartsWith("list=", StringComparison.Ordinal) && part.Length > 5)
                => "YouTube Music",
            _ => null
        };
        return provider is null ? null : new PlaylistLink(name.Trim(), provider, uri.AbsoluteUri);
    }
}

record MusicPreferences(bool ShowWidget, bool Compact, PlaylistLink[] Playlists, bool KeepOnTop = false,
    int SizePercent = 100, bool QueueIn3D = true, string? ActivePlaylist = null,
    int BackgroundOpacity = 100, bool ShowArtwork = true, MusicQueueTrack[]? LocalQueue = null,
    int LastVisibleBackgroundOpacity = 100, string? YouTubePairingCode = null,
    int TextPercent = 100, int ButtonsPercent = 100)
{
    internal static readonly int[] Sizes = [80, 90, 100, 110, 120, 130, 140, 160, 180, 200];
    internal static readonly int[] TextSizes = [100, 110, 125, 140, 160];
    internal static readonly int[] ButtonSizes = [100, 115, 130, 150, 175];
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "musique.json");
    internal static MusicPreferences Current { get; private set; } = Load();

    static MusicPreferences Load()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<MusicPreferences>(File.ReadAllText(FilePath));
            if (saved is not null) return saved with
            {
                SizePercent = Sizes.Contains(saved.SizePercent) ? saved.SizePercent : 100,
                TextPercent = TextSizes.Contains(saved.TextPercent) ? saved.TextPercent : 100,
                ButtonsPercent = ButtonSizes.Contains(saved.ButtonsPercent) ? saved.ButtonsPercent : 100,
                BackgroundOpacity = Math.Clamp(saved.BackgroundOpacity, 0, 100),
                LastVisibleBackgroundOpacity = Math.Clamp(saved.LastVisibleBackgroundOpacity, 5, 100),
                LocalQueue = ValidTracks(saved.LocalQueue),
                Playlists = (saved.Playlists ?? []).Where(link => link is not null)
                    .Select(link => PlaylistLink.Parse(link.Name ?? "", link.Address ?? "") is { } validated
                        ? validated with
                        {
                            Tracks = ValidTracks(link.Tracks)
                        } : null).OfType<PlaylistLink>().ToArray()
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return new(false, false, []);
    }

    static MusicQueueTrack[]? ValidTracks(MusicQueueTrack[]? tracks) => tracks?.Where(
        track => track is not null && track.Title is { Length: > 0 and <= 250 } && track.Seconds is null or >= 0)
        .Take(MusicQueueImport.MaximumTracks).ToArray();

    internal static void Save(MusicPreferences preferences)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(preferences));
        File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        Current = preferences;
    }
}

partial class MainWindow
{
    MusicWidget? musicWidget;
    bool manualListsExpanded;

    void MusicPage()
    {
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        bool WidgetVisible() => musicWidget is { IsVisible: true, IsDismissing: false };
        var show = ButtonFor(WidgetVisible() ? "Masquer sur le bureau" : "Afficher sur le bureau", () =>
        {
            bool enabled = !WidgetVisible();
            if (enabled) ShowMusicWidget();
            MusicPreferences.Save(MusicPreferences.Current with { ShowWidget = enabled });
            if (!enabled) musicWidget?.Dismiss();
            ShowPage(current);
        }, SelectionMetal());
        DockPanel.SetDock(show, System.Windows.Controls.Dock.Right);
        heading.Children.Add(show);
        var name = Label("Musique", 22, Ink, FontWeights.SemiBold);
        name.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(name);
        page.Children.Add(heading);

        var choices = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (bool compact in new[] { false, true })
        {
            bool selected = MusicPreferences.Current.Compact == compact;
            var panel = new StackPanel();
            var preview = new Grid { Height = 117, ClipToBounds = true, Background = Metal("#34364B", "#1D2030") };
            var sample = new DockPanel { LastChildFill = true };
            var album = new Border
            {
                Height = compact ? 29 : 43, Width = compact ? 29 : double.NaN,
                Background = Metal("#786793", "#3A4B61"), CornerRadius = new CornerRadius(5)
            };
            DockPanel.SetDock(album, compact ? System.Windows.Controls.Dock.Left : System.Windows.Controls.Dock.Top);
            sample.Children.Add(album);
            var lines = new StackPanel
            {
                Margin = compact ? new Thickness(8, 0, 0, 0) : new Thickness(0, 5, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            lines.Children.Add(new Border { Background = Windows11.Brush("#A4EBE8F8"), Width = compact ? 44 : 39, Height = 3, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left });
            lines.Children.Add(new Border { Background = Windows11.Brush("#65EBE8F8"), Width = 25, Height = 2, CornerRadius = new CornerRadius(1), Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
            var transport = Glyph("\uE892  \uE768  \uE893", 9);
            transport.Margin = new Thickness(0, 4, 0, 0);
            lines.Children.Add(transport);
            sample.Children.Add(lines);
            var card = new Border
            {
                Width = compact ? 137 : 92, Height = compact ? 47 : 97,
                Child = sample, Padding = new Thickness(7),
                Background = Metal("#E2606371", "#F61D1F2B"), BorderBrush = Windows11.Brush("#92E7EAF7"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            preview.Children.Add(card);
            panel.Children.Add(preview);
            var label = Label((selected ? "●  " : "○  ") + (compact ? "Compact" : "Lecteur"), 14, Ink, FontWeights.SemiBold);
            label.Margin = new Thickness(3, 9, 0, 2);
            panel.Children.Add(label);
            var button = ButtonFor(panel, () =>
            {
                MusicPreferences.Save(MusicPreferences.Current with { Compact = compact });
                if (musicWidget is not null) { CloseMusicWidget(); ShowMusicWidget(); }
                ShowPage(current);
            }, selected ? SelectedSurface : Surface, label.Text);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(8);
            button.Margin = new Thickness(0, 0, compact ? 0 : 10, 0);
            button.BorderBrush = selected ? Windows11.Brush("#B19AE9") : Line;
            choices.Children.Add(button);
        }
        page.Children.Insert(1, DesktopClockSettings());
        page.Children.Add(choices);
        var appearanceCard = new StackPanel { Margin = new Thickness(17) };
        appearanceCard.Children.Add(Label("Apparence du widget", 19, Ink, FontWeights.SemiBold));
        AddMusicDisplaySettings(appearanceCard);
        var appearanceFrame = CrosshairCard(appearanceCard);
        appearanceFrame.Margin = new Thickness(0, 13, 0, 9);
        page.Children.Add(appearanceFrame);

        var connections = new StackPanel { Margin = new Thickness(17) };
        var connectionsTitle = Label("Sources de la file", 19, Ink, FontWeights.SemiBold);
        connectionsTitle.Margin = new Thickness(0, 0, 0, 9);
        connections.Children.Add(connectionsTitle);
        var sources = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        AddSpotifyQueueSettings(sources);
        AddYouTubeQueueSettings(sources);
        connections.Children.Add(sources);
        page.Children.Add(CrosshairCard(connections));

        var lists = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var manual = new Expander
        {
            Header = "Playlists par lien et listes manuelles", IsExpanded = manualListsExpanded,
            Foreground = Ink, Content = lists, Margin = new Thickness(0, 8, 0, 0)
        };
        manual.Expanded += (_, _) => manualListsExpanded = true;
        manual.Collapsed += (_, _) => manualListsExpanded = false;
        var library = CrosshairCard(manual);
        library.Padding = new Thickness(16, 5, 16, 14);
        page.Children.Add(library);
        var platforms = Label("Ajoute tes liens de partage Spotify, Deezer, YouTube Music ou Apple Music.", 12, Muted);
        platforms.Margin = new Thickness(0, 4, 0, 10);
        lists.Children.Add(platforms);
        var local = ButtonFor("Modifier ma file", () => EditPlaylistTitles(null));
        local.HorizontalAlignment = HorizontalAlignment.Left;
        local.Margin = new Thickness(0, 0, 0, 8);
        lists.Children.Add(local);
        foreach (var playlist in MusicPreferences.Current.Playlists) AddPlaylistRow(lists, playlist);

        var form = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        form.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = MusicField("Nom de la playlist", 70);
        var link = MusicField("Lien de partage", 2048);
        var feedback = Label("", 12, Windows11.Brush("#F2BAC7"));
        feedback.Margin = new Thickness(0, 5, 0, 0);
        var add = ButtonFor("Ajouter", () =>
        {
            var playlist = PlaylistLink.Parse(title.Input.Text, link.Input.Text);
            if (playlist is null)
            {
                feedback.Text = "Entre un nom et un lien de playlist Spotify, Deezer, YouTube Music ou Apple Music.";
                return;
            }
            var saved = MusicPreferences.Current;
            if (saved.Playlists.Any(item => item.Address == playlist.Address))
            {
                feedback.Text = "Cette playlist est déjà enregistrée.";
                return;
            }
            MusicPreferences.Save(saved with { Playlists = [.. saved.Playlists, playlist] });
            ShowPage(current);
        });
        add.VerticalAlignment = VerticalAlignment.Bottom;
        form.Children.Add(title.Container);
        Grid.SetColumn(link.Container, 1); form.Children.Add(link.Container);
        Grid.SetColumn(add, 2); form.Children.Add(add);
        lists.Children.Add(form);
        lists.Children.Add(feedback);
    }

    void AddMusicDisplaySettings(StackPanel controls)
    {
        var preferences = MusicPreferences.Current;
        AddScale("Taille du widget", MusicPreferences.Sizes, preferences.SizePercent,
            (saved, value) => saved with { SizePercent = value });
        AddScale("Taille des textes", MusicPreferences.TextSizes, preferences.TextPercent,
            (saved, value) => saved with { TextPercent = value });
        AddScale("Taille des boutons", MusicPreferences.ButtonSizes, preferences.ButtonsPercent,
            (saved, value) => saved with { ButtonsPercent = value });

        void AddScale(string name, int[] values, int active, Func<MusicPreferences, int, MusicPreferences> change)
        {
            var heading = Label(name, 15, Ink, FontWeights.SemiBold);
            heading.Margin = new Thickness(0, 11, 0, 8);
            controls.Children.Add(heading);
            var sizes = new WrapPanel();
            foreach (int percent in values)
            {
                bool selected = active == percent;
                var choice = ButtonFor($"{percent} %", () =>
                {
                    UpdateMusicPreferences(change(MusicPreferences.Current, percent));
                    foreach (Button button in sizes.Children)
                    {
                        bool currentSize = (int)button.Tag == percent;
                        button.Background = currentSize ? SelectedSurface : Surface;
                        button.BorderBrush = currentSize ? Windows11.Brush("#B19AE9") : Line;
                    }
                }, selected ? SelectedSurface : Surface);
                choice.Tag = percent;
                System.Windows.Automation.AutomationProperties.SetName(choice, $"{name} · {percent} %");
                choice.MinWidth = 62;
                choice.MinHeight = 32;
                choice.Padding = new Thickness(10, 0, 10, 0);
                choice.Margin = new Thickness(0, 0, 6, 6);
                if (selected) choice.BorderBrush = Windows11.Brush("#B19AE9");
                sizes.Children.Add(choice);
            }
            controls.Children.Add(sizes);
        }

        var appearance = new WrapPanel { Margin = new Thickness(0, 6, 0, 5) };
        var artworkSwitch = ButtonFor(MusicPreferences.Current.ShowArtwork ? "Masquer la pochette" : "Afficher la pochette", () =>
        {
            UpdateMusicPreferences(MusicPreferences.Current with { ShowArtwork = !MusicPreferences.Current.ShowArtwork });
            ShowPage(current);
        }, Surface);
        var opacityGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        opacityGroup.Margin = new Thickness(0, 0, 16, 0);
        var opacity = new Slider
        {
            Minimum = 0, Maximum = 100, Width = 125, TickFrequency = 5, IsSnapToTickEnabled = true,
            Value = MusicPreferences.Current.BackgroundOpacity, Margin = new Thickness(12, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(opacity, "Opacité du fond du mode Sans 3D");
        var level = Label($"{opacity.Value:F0} %", 12, Muted);
        opacity.ValueChanged += (_, e) => Report(() =>
        {
            level.Text = $"{e.NewValue:F0} %";
            var saved = MusicPreferences.Current;
            int value = (int)e.NewValue;
            UpdateMusicPreferences(saved with
            {
                BackgroundOpacity = value,
                LastVisibleBackgroundOpacity = value > 0 ? value : saved.LastVisibleBackgroundOpacity
            });
        });
        opacityGroup.Children.Add(Label("Fond · Sans 3D", 14, Ink, FontWeights.SemiBold));
        opacityGroup.Children.Add(opacity);
        opacityGroup.Children.Add(level);
        appearance.Children.Add(opacityGroup);
        appearance.Children.Add(artworkSwitch);
        controls.Children.Add(appearance);

        var top = ButtonFor(MusicPreferences.Current.KeepOnTop ? "Premier plan activé" : "Garder au premier plan", () =>
        {
            UpdateMusicPreferences(MusicPreferences.Current with { KeepOnTop = !MusicPreferences.Current.KeepOnTop });
            ShowPage(current);
        }, MusicPreferences.Current.KeepOnTop ? SelectedSurface : Surface);
        top.HorizontalAlignment = HorizontalAlignment.Left;
        top.Margin = new Thickness(0, 5, 0, 5);
        controls.Children.Add(top);
        var help = Label("Pour les jeux, utilise le mode plein écran sans bordure.", 12, Muted);
        help.Margin = new Thickness(0, 0, 0, 1);
        controls.Children.Add(help);
    }

    void UpdateMusicPreferences(MusicPreferences preferences)
    {
        MusicPreferences.Save(preferences);
        musicWidget?.ApplyPreferences(preferences);
    }

    static (StackPanel Container, TextBox Input) MusicField(string label, int limit)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var input = new TextBox
        {
            Background = Windows11.Brush("#15171D"), Foreground = Ink, CaretBrush = Ink,
            BorderBrush = Line, MinHeight = 42, FontSize = 14, MaxLength = limit,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0),
            Margin = new Thickness(0, 5, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(input, label);
        stack.Children.Add(Label(label, 12, Muted));
        stack.Children.Add(input);
        return (stack, input);
    }

    void AddPlaylistRow(Panel lists, PlaylistLink playlist)
    {
        var entry = new DockPanel { Margin = new Thickness(0, 2, 0, 5) };
        var commands = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(commands, System.Windows.Controls.Dock.Right);
        var open = ButtonFor("Ouvrir", () =>
        {
            Process.Start(new ProcessStartInfo(playlist.Address) { UseShellExecute = true })?.Dispose();
            UpdateMusicPreferences(MusicPreferences.Current with { ActivePlaylist = playlist.Address });
        });
        open.Margin = new Thickness(0, 0, 5, 0);
        commands.Children.Add(open);
        var titles = ButtonFor("Titres", () => EditPlaylistTitles(playlist), Surface, $"Modifier les titres de {playlist.Name}");
        titles.Margin = new Thickness(0, 0, 5, 0);
        commands.Children.Add(titles);
        commands.Children.Add(ButtonFor(Glyph("\uE74D", 13), () =>
        {
            var saved = MusicPreferences.Current;
            UpdateMusicPreferences(saved with
            {
                Playlists = saved.Playlists.Where(item => item.Address != playlist.Address).ToArray(),
                ActivePlaylist = saved.ActivePlaylist == playlist.Address ? null : saved.ActivePlaylist
            });
            ShowPage(current);
        }, Surface, $"Retirer {playlist.Name}"));
        entry.Children.Add(commands);
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        info.Children.Add(Label(playlist.Name, 14, Ink, FontWeights.SemiBold));
        info.Children.Add(Label(playlist.Provider, 12, Muted));
        entry.Children.Add(info);
        lists.Children.Add(entry);
    }

    void EditPlaylistTitles(PlaylistLink? playlist, Window? owner = null)
    {
        var dialog = new Window
        {
            Owner = owner ?? this, Title = "Titres de la file", Width = 620, Height = 470,
            MinWidth = 460, MinHeight = 350, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Background = Metal("#30343D", "#1C1F27"), Foreground = Ink
        };
        var layout = new DockPanel { Margin = new Thickness(23), LastChildFill = true };
        var header = new StackPanel();
        header.Children.Add(Label(playlist?.Name ?? "Ma file", 23, Ink, FontWeights.SemiBold));
        var note = Label("Colle un titre par ligne. Ajoute une tabulation puis la durée si tu la connais, ou importe un fichier M3U.", 13, Muted);
        note.Margin = new Thickness(0, 7, 0, 12);
        header.Children.Add(note);
        DockPanel.SetDock(header, System.Windows.Controls.Dock.Top);
        layout.Children.Add(header);
        var footer = new StackPanel { Margin = new Thickness(0, 11, 0, 0) };
        var feedback = Label("", 12, Windows11.Brush("#F2BAC7"));
        footer.Children.Add(feedback);
        var buttons = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        footer.Children.Add(buttons);
        DockPanel.SetDock(footer, System.Windows.Controls.Dock.Bottom);
        layout.Children.Add(footer);
        var titles = new TextBox
        {
            Text = MusicQueueImport.Format((playlist is null ? MusicPreferences.Current.LocalQueue : playlist.Tracks) ?? []),
            MaxLength = MusicQueueImport.MaximumCharacters,
            AcceptsReturn = true, AcceptsTab = true, FontSize = 14, TextWrapping = TextWrapping.Wrap,
            Foreground = Ink, CaretBrush = Ink, Background = Windows11.Brush("#161820"), BorderBrush = Line,
            Padding = new Thickness(10), VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        System.Windows.Automation.AutomationProperties.SetName(titles, "Titres et durées");
        layout.Children.Add(titles);
        var import = ButtonFor("Importer un fichier…", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Listes de titres (*.m3u;*.m3u8;*.txt)|*.m3u;*.m3u8;*.txt",
                Title = "Importer une liste de titres"
            };
            if (picker.ShowDialog(dialog) != true) return;
            try
            {
                var tracks = MusicQueueImport.ReadFile(picker.FileName);
                feedback.Text = tracks.Length == 0 ? "Aucun titre exploitable dans ce fichier." : "";
                if (tracks.Length > 0) titles.Text = MusicQueueImport.Format(tracks);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                feedback.Text = error.Message;
            }
        });
        import.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(import);
        buttons.Children.Add(ButtonFor("Enregistrer et charger", () =>
        {
            try
            {
                var tracks = MusicQueueImport.Parse(titles.Text);
                var saved = MusicPreferences.Current;
                UpdateMusicPreferences(playlist is null ? saved with { ActivePlaylist = null, LocalQueue = tracks }
                    : saved with
                    {
                        ActivePlaylist = playlist.Address,
                        Playlists = saved.Playlists.Select(item => item.Address == playlist.Address ? item with { Tracks = tracks } : item).ToArray()
                    });
                dialog.DialogResult = true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                feedback.Text = error.Message;
            }
        }, Metal("#6952AE", "#443580")));
        dialog.Content = BagdgetSnow.Dialog(layout, AccentColor);
        if (dialog.ShowDialog() == true && current == "Widgets") ShowPage(current);
    }

    void RefreshMusicWidgetTheme()
    {
        if (musicWidget is not { IsDismissing: false } window) return;
        var position = new Point(window.Left, window.Top);
        CloseMusicWidget();
        ShowMusicWidget(position);
    }

    void ShowMusicWidget(Point? position = null)
    {
        if (musicWidget is { } existing)
        {
            if (!existing.IsDismissing) { existing.Activate(); return; }
            CloseMusicWidget();
        }
        var window = new MusicWidget(Selected, MusicPreferences.Current.Compact, () => Report(() =>
        {
            MusicPreferences.Save(MusicPreferences.Current with { ShowWidget = false });
            musicWidget?.Dismiss();
            if (current == "Widgets") ShowPage(current);
        }), owner => EditPlaylistTitles(MusicPreferences.Current.Playlists.FirstOrDefault(
            item => item.Address == MusicPreferences.Current.ActivePlaylist), owner),
            () => Report(() =>
            {
                var saved = MusicPreferences.Current;
                UpdateMusicPreferences(saved with
                {
                    BackgroundOpacity = saved.BackgroundOpacity == 0 ? saved.LastVisibleBackgroundOpacity : 0,
                    LastVisibleBackgroundOpacity = saved.BackgroundOpacity > 0
                        ? saved.BackgroundOpacity : saved.LastVisibleBackgroundOpacity
                });
                if (current == "Widgets") ShowPage(current);
            }));
        if (position is { } location) { window.Left = location.X; window.Top = location.Y; }
        musicWidget = window;
        window.Closed += (_, _) => { if (musicWidget == window) musicWidget = null; };
        window.Show();
    }

    void CloseMusicWidget()
    {
        musicWidget?.Close();
        musicWidget = null;
    }
}

sealed partial class MusicWidget : Window
{
    readonly WindowsMedia media = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1.4) };
    readonly TextBlock title = Text("En attente de lecture", 16, true);
    readonly TextBlock artist = Text("Lance un titre dans ton appli ou ton navigateur.", 12);
    readonly TextBlock caption = Text("Musique", 13, true);
    readonly Image artwork = new() { Stretch = Stretch.Uniform, IsHitTestVisible = false };
    readonly ProgressBar progress = new() { Minimum = 0, Maximum = 1, Height = 3, IsHitTestVisible = false };
    readonly Button previous;
    readonly Button play;
    readonly Button next;
    readonly Grid picture;
    readonly Border widgetSurface;
    readonly UIElement reflectionLayer;
    readonly PanelMotion motion;
    readonly ThemeChrome chrome;
    readonly ScaleTransform scale = new(1, 1);
    readonly DropShadowEffect textContrast = new() { BlurRadius = 5, ShadowDepth = 0, Opacity = .8 };
    readonly StackPanel playerFace = new();
    readonly SkewTransform playerAngle = new();
    readonly SkewTransform optionsAngle = new();
    readonly DockPanel header = new() { RenderTransformOrigin = new Point(.5, .5) };
    readonly Border playerPlate = new() { RenderTransformOrigin = new Point(.5, .5) };
    readonly UniformGrid transport = new() { Columns = 3, VerticalAlignment = VerticalAlignment.Center };
    readonly List<Button> musicButtons = new();
    readonly ButtonMetrics[] buttonMetrics;
    double textScale = 1, buttonScale = 1;
    record ButtonMetrics(Button Button, double Height, double MinHeight, double MinWidth, Thickness Padding,
        double FontSize, double? IconSize);
    Button? backgroundShortcut;
    readonly double baseWidth;
    readonly bool compactLayout;
    bool reading, sending, closed;
    public bool IsDismissing => motion.IsLeaving;

    public MusicWidget(Theme theme, bool compact, Action hide, Action<Window>? editQueue = null, Action? toggleBackground = null)
    {
        chrome = new ThemeChrome(theme);
        Title = "Bagdget • Musique";
        baseWidth = compact ? 422 : 308;
        compactLayout = compact;
        Width = baseWidth * MusicPreferences.Current.SizePercent / 100;
        SizeToContent = SizeToContent.Height;
        MoveToDisplay();
        ShowInTaskbar = false; ShowActivated = false; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        var body = new StackPanel();

        header.Margin = new Thickness(0, 0, 0, 11);
        header.Background = Brushes.Transparent;
        header.Cursor = Cursors.SizeAll;
        header.RenderTransform = optionsAngle;
        var close = Control("\uE8BB", "Masquer le widget", hide);
        DockPanel.SetDock(close, System.Windows.Controls.Dock.Right); header.Children.Add(close);
        if (!compact && toggleBackground is not null)
        {
            var background = Control("\uE790", "Basculer le fond du mode Sans 3D", toggleBackground);
            backgroundShortcut = background;
            background.Content = "Fond";
            background.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(background, System.Windows.Controls.Dock.Right);
            header.Children.Add(background);
        }
        caption.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(caption);
        caption.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        if (!compact) body.Children.Add(header);

        var details = new DockPanel { LastChildFill = true };
        picture = new Grid { Height = compact ? 50 : 225, Width = compact ? 50 : double.NaN };
        RenderOptions.SetBitmapScalingMode(artwork, BitmapScalingMode.HighQuality);
        picture.Children.Add(artwork);
        picture.SizeChanged += (_, e) => picture.Clip = new RectangleGeometry(new Rect(e.NewSize), 10, 10);
        DockPanel.SetDock(picture, compact ? System.Windows.Controls.Dock.Left : System.Windows.Controls.Dock.Top);
        picture.Margin = compact ? new Thickness(0, 0, 11, 0) : new Thickness(0, 0, 0, 11);
        details.Children.Add(picture);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(title);
        artist.Foreground = Windows11.Brush("#C4C8D1");
        artist.Margin = new Thickness(0, 3, 0, 0);
        labels.Children.Add(artist);
        details.Children.Add(labels);
        title.Cursor = Cursors.SizeAll;
        title.Background = Brushes.Transparent;
        title.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };

        previous = Control("\uE892", "Titre précédent", async () => await Send(MediaCommand.Previous));
        play = Control("\uE768", "Lecture ou pause", async () => await Send(MediaCommand.Toggle));
        next = Control("\uE893", "Titre suivant", async () => await Send(MediaCommand.Next));
        foreach (var button in new[] { previous, play, next })
        {
            button.IsEnabled = false;
            button.Margin = new Thickness(3, 0, 3, 0);
            transport.Children.Add(button);
        }
        if (compact)
        {
            var row = new DockPanel();
            var compactClose = Control("\uE8BB", "Masquer le widget", hide);
            compactClose.MinWidth = 28;
            compactClose.VerticalAlignment = VerticalAlignment.Center;
            compactClose.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(compactClose, System.Windows.Controls.Dock.Right);
            DockPanel.SetDock(transport, System.Windows.Controls.Dock.Right);
            row.Children.Add(compactClose);
            row.Children.Add(transport);
            details.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(details);
            playerFace.Children.Add(row);
        }
        else
        {
            playerFace.Children.Add(details);
            transport.Margin = new Thickness(0, 11, 0, 0);
            playerFace.Children.Add(transport);
        }
        progress.Foreground = Windows11.Brush(theme.Accent);
        progress.Background = Windows11.Brush("#29DCE2EF");
        progress.Margin = new Thickness(0, 10, 0, 0);
        playerFace.Children.Add(progress);
        playerPlate.RenderTransform = playerAngle;
        playerPlate.Child = playerFace;
        body.Children.Add(playerPlate);
        AddQueue(body, theme, editQueue, toggleBackground);
        buttonMetrics = musicButtons.Select(button => new ButtonMetrics(button, button.Height, button.MinHeight,
            button.MinWidth, button.Padding, button.FontSize, (button.Content as TextBlock)?.FontSize)).ToArray();

        var face = new Grid();
        face.Children.Add(body);
        reflectionLayer = GlassLight.Add(face, (Color)ColorConverter.ConvertFromString(theme.Accent), 17, sweep: true);
        BagdgetSnow.Overlay(face, 17, theme.IsLight);
        widgetSurface = new Border
        {
            Child = face, Background = MainWindow.Metal("#F1394356", "#F41C2030"),
            BorderBrush = MainWindow.Metal("#BBE3E8F7", "#715C6F91"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(17)
        };
        body.Margin = new Thickness(14, 10, 14, 14);
        var layout = new Grid { LayoutTransform = scale };
        layout.Children.Add(widgetSurface);
        Content = layout;
        motion = new PanelMotion(widgetSurface, body, new Point(.5, 1), compact ? .73 : .88, compact ? .72 : .85, 10);
        ApplyPreferences(MusicPreferences.Current);
        Loaded += async (_, _) => { motion.Open(); timer.Start(); await Refresh(); };
        timer.Tick += async (_, _) =>
        {
            await Refresh();
            PollYouTubeQueue();
            await PollSpotifyQueue();
        };
        Closed += (_, _) => { closed = true; timer.Stop(); media.Dispose(); };
        SizeChanged += (_, e) =>
        {
            if (!e.HeightChanged) return;
            Rect area = DisplayTarget.Selected.WorkArea;
            if (Left >= area.Left && Left < area.Right && Top >= area.Top && Top < area.Bottom)
                Top = Math.Max(area.Top, Math.Min(Top, area.Bottom - e.NewSize.Height - 8));
        };
    }

    internal void MoveToDisplay()
    {
        Rect area = DisplayTarget.Selected.WorkArea;
        if (picture is not null) ApplyPreferences(MusicPreferences.Current);
        Top = Math.Max(area.Top, Math.Min(area.Top + 48, area.Bottom - ActualHeight - 8));
        Left = Math.Max(area.Left, area.Right - Width - 30);
        FitQueueToScreen();
    }

    internal void ApplyPreferences(MusicPreferences preferences)
    {
        Topmost = preferences.KeepOnTop;
        textScale = preferences.TextPercent / 100.0;
        buttonScale = preferences.ButtonsPercent / 100.0;
        title.FontSize = 16 * textScale;
        artist.FontSize = 12 * textScale;
        caption.FontSize = queueCaption.FontSize = 13 * textScale;
        queueHint.FontSize = 11 * textScale;
        foreach (var metrics in buttonMetrics)
        {
            var button = metrics.Button;
            var pad = metrics.Padding;
            button.Padding = new Thickness(pad.Left * buttonScale, pad.Top * buttonScale,
                pad.Right * buttonScale, pad.Bottom * buttonScale);
            button.MinWidth = metrics.MinWidth * buttonScale;
            button.FontSize = metrics.FontSize * textScale;
            double textHeight = metrics.IconSize is null && textScale != 1
                ? button.FontSize * 1.35 + button.Padding.Top + button.Padding.Bottom : 0;
            button.MinHeight = Math.Max(metrics.MinHeight * buttonScale, textHeight);
            button.Height = double.IsNaN(metrics.Height) ? double.NaN : Math.Max(metrics.Height * buttonScale, textHeight);
            if (metrics.IconSize is double iconSize && button.Content is TextBlock glyph)
                glyph.FontSize = iconSize * buttonScale;
        }

        Rect area = DisplayTarget.Selected.WorkArea;
        double logicalWidth = baseWidth + (compactLayout ? 155 : 110) * (textScale - 1)
            + (compactLayout ? 186 : 110) * (buttonScale - 1);
        double effectiveScale = Math.Min(preferences.SizePercent / 100.0,
            Math.Min(Math.Max(1, area.Width - 16) / logicalWidth,
                Math.Max(1, area.Height - 16) / (ControlHeightBudget + 130)));
        double width = logicalWidth * effectiveScale;
        if (IsLoaded && Width != width)
        {
            if (Left >= area.Left && Left < area.Right)
                Left = Math.Clamp(Left + Width - width, area.Left, Math.Max(area.Left, area.Right - width));
        }
        Width = width;
        scale.ScaleX = scale.ScaleY = effectiveScale;
        double opacity = preferences.BackgroundOpacity / 100.0;
        ApplyPlayerPerspective(preferences.QueueIn3D, opacity);
        UpdateArtworkVisibility(preferences);
        FitQueueToScreen();
        RefreshQueue(preferences);
    }

    public void Dismiss()
    {
        if (!closed) motion.Close(() => { if (!closed) Close(); });
    }

    void ApplyPlayerPerspective(bool enabled, double opacity)
    {
        double surfaceOpacity = enabled ? 0 : opacity;
        widgetSurface.Background.Opacity = widgetSurface.BorderBrush.Opacity = reflectionLayer.Opacity = surfaceOpacity;
        title.Effect = artist.Effect = caption.Effect = surfaceOpacity < .4 ? textContrast : null;
        ApplyQueueOpacity(surfaceOpacity);

        playerAngle.AngleY = enabled ? -6 : 0;
        playerPlate.Margin = enabled ? new Thickness(0, 10, 0, 13) : new Thickness(0);
        transport.HorizontalAlignment = enabled ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
        transport.Width = enabled && compactLayout ? 156 * buttonScale : double.NaN;
        if (backgroundShortcut is not null)
            backgroundShortcut.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        foreach (var button in musicButtons)
        {
            button.Template = enabled ? PerspectiveButtonTemplate : MainWindow.ButtonTemplate;
            button.Effect = enabled ? textContrast : null;
        }
        if (enabled) progress.Template = PerspectiveProgressTemplate;
        else progress.ClearValue(System.Windows.Controls.Control.TemplateProperty);
        ApplyQueuePerspective(enabled);
    }

    static readonly ControlTemplate PerspectiveButtonTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid Background="Transparent">
            <ContentPresenter x:Name="Label" HorizontalAlignment="Center" VerticalAlignment="Center"
                              Margin="{TemplateBinding Padding}"/>
            <Border x:Name="Signal" Height="1.5" Background="{TemplateBinding BorderBrush}"
                    VerticalAlignment="Bottom" Margin="4,0,4,0" CornerRadius="1" Opacity="0"/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="Tag" Value="sélectionné"><Setter TargetName="Signal" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Signal" Property="Opacity" Value=".85"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Signal" Property="Opacity" Value="1"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="Label" Property="Opacity" Value=".65"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Label" Property="Opacity" Value=".35"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    static readonly ControlTemplate PerspectiveProgressTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ProgressBar">
          <Grid ClipToBounds="True">
            <Border x:Name="PART_Track" CornerRadius="1.5" Background="{TemplateBinding Background}"/>
            <Border x:Name="PART_Indicator" CornerRadius="1.5" HorizontalAlignment="Left"
                    Background="{TemplateBinding Foreground}"/>
          </Grid>
        </ControlTemplate>
        """);

    static TextBlock Text(string value, double size, bool strong = false) => new()
    {
        Text = value, FontSize = size, Foreground = Windows11.Brush("#F4F4F8"),
        TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal
    };

    Button Control(string glyph, string name, Action click)
    {
        var button = new Button
        {
            Content = MainWindow.Glyph(glyph, 13), Background = MainWindow.Metal("#59606C", "#303440"),
            Foreground = Brushes.White, BorderBrush = Windows11.Brush("#40EBEDF5"), BorderThickness = new Thickness(1),
            Template = MainWindow.ButtonTemplate, Height = 30, MinWidth = 37, Padding = new Thickness(7, 0, 7, 0),
            Cursor = Cursors.Hand, ToolTip = chrome.Tooltip(name)
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        musicButtons.Add(button);
        return button;
    }

    async Task Refresh()
    {
        if (closed || reading) return;
        reading = true;
        try
        {
            var track = await media.ReadAsync();
            if (!closed) Display(track);
        }
        catch (Exception ex) when (ex is COMException or TimeoutException or OperationCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!closed) Display(null, "La session média Windows est momentanément indisponible.");
        }
        finally { reading = false; }
    }

    void Display(PlayingTrack? track, string? message = null)
    {
        title.Text = string.IsNullOrWhiteSpace(track?.Title) ? "En attente de lecture" : track.Title;
        artist.Text = message ?? (track is null ? "Lance un titre dans ton appli ou ton navigateur."
            : string.IsNullOrWhiteSpace(track.Artist) ? track.Source : track.Artist);
        SetTooltip(title);
        SetTooltip(artist);
        artwork.Source = track?.Artwork;
        UpdateArtworkVisibility(MusicPreferences.Current);
        progress.Value = track?.Progress ?? 0;
        previous.IsEnabled = track?.CanPrevious == true;
        play.IsEnabled = track?.CanToggle == true;
        next.IsEnabled = track?.CanNext == true;
        ((TextBlock)play.Content).Text = track?.Playing == true ? "\uE769" : "\uE768";
        SetQueueTrack(track);
    }

    void UpdateArtworkVisibility(MusicPreferences preferences)
    {
        var visibility = preferences.ShowArtwork && artwork.Source is not null ? Visibility.Visible : Visibility.Collapsed;
        if (picture.Visibility == visibility) return;
        picture.Visibility = visibility;
        FitQueueToScreen();
    }

    void SetTooltip(TextBlock label)
    {
        if (label.ToolTip is ToolTip tooltip) tooltip.Content = label.Text;
        else label.ToolTip = chrome.Tooltip(label.Text);
    }

    async Task Send(MediaCommand command)
    {
        if (closed || sending) return;
        sending = true;
        try
        {
            if (!await media.SendAsync(command) && !closed) artist.Text = "Commande indisponible pour cette lecture.";
            else await Refresh();
        }
        catch (Exception ex) when (ex is COMException or TimeoutException or OperationCanceledException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!closed) artist.Text = "Le lecteur Windows n’a pas répondu.";
        }
        finally { sending = false; }
    }
}
