using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    readonly LiveWallpaper liveWallpaper = new();
    CancellationTokenSource? wallpaperImport;
    TextBlock? wallpaperStatus;

    void RefreshWallpaper()
    {
        var theme = ResolveTheme(WallpaperPreferences.Current.Theme);
        liveWallpaper.Refresh(theme);
    }

    void WallpaperPage()
    {
        var prefs = WallpaperPreferences.Current;
        var selectedTheme = ResolveTheme(prefs.Theme);
        var clip = prefs.Videos.FirstOrDefault(item => item.Id == prefs.VideoId && File.Exists(item.Poster) && File.Exists(item.Video));
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        page.Children.Add(layout);

        var left = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        layout.Children.Add(left);
        var right = new StackPanel();
        Grid.SetColumn(right, 1);
        layout.Children.Add(right);

        var artwork = new Grid { Height = 234, ClipToBounds = true, Background = Windows11.Brush(selectedTheme.Background) };
        if (clip is not null || selectedTheme.Artwork is null)
            artwork.Children.Add(new AuroraArtwork(selectedTheme, showWaves: clip is not null));
        if (clip is null) AddWallpaperPreview(artwork, selectedTheme, prefs.FrameRate(selectedTheme));
        if (clip is not null)
        {
            try
            {
                artwork.Children.Add(new Image { Source = LiveWallpaper.LoadPoster(clip.Poster), Stretch = Stretch.UniformToFill });
            }
            catch (Exception error) when (error is IOException or NotSupportedException or FormatException)
            { System.Diagnostics.Trace.TraceWarning(error.Message); }
        }
        artwork.SizeChanged += (_, e) => artwork.Clip = new RectangleGeometry(new Rect(e.NewSize), 13, 13);
        var caption = new StackPanel { Margin = new Thickness(15), VerticalAlignment = VerticalAlignment.Bottom };
        caption.Children.Add(Label(clip?.Name ?? selectedTheme.Name, 23, Ink, FontWeights.SemiBold));
        if (clip is null && selectedTheme.Artwork is not null)
        {
            var palette = ThemeSwatches(selectedTheme);
            palette.Margin = new Thickness(0, 4, 0, 4);
            caption.Children.Add(palette);
        }
        wallpaperStatus = Label(liveWallpaper.Status, 12, Ink);
        caption.Children.Add(wallpaperStatus);
        artwork.Children.Add(new Border
        {
            Child = caption, VerticalAlignment = VerticalAlignment.Bottom,
            Background = new LinearGradientBrush(Color.FromArgb(0, 11, 12, 21), Color.FromArgb(222, 11, 12, 21), 90)
        });
        left.Children.Add(CrosshairCard(artwork));

        var source = new StackPanel { Margin = new Thickness(14) };
        source.Children.Add(Label("Fonds Bagdget", 15, Ink, FontWeights.SemiBold));
        var themes = new WrapPanel { Margin = new Thickness(0, 8, 0, 10) };
        AddThemes(Themes, themes);
        source.Children.Add(themes);
        var personalHeading = Label("Mes thèmes", 15, Ink, FontWeights.SemiBold);
        source.Children.Add(personalHeading);
        var personal = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        AddThemes(ImageThemes.All, personal);
        source.Children.Add(personal);
        source.Children.Add(ImageThemeImportButton());

        void AddThemes(System.Collections.Generic.IEnumerable<Theme> entries, WrapPanel panel)
        {
            foreach (var item in entries)
            {
                bool selected = clip is null && selectedTheme == item;
                var button = ButtonFor(item.Name, () => ConfigureWallpaper(WallpaperPreferences.Current with
                {
                    Theme = item.Key, VideoId = null, Enabled = true
                }), selected ? SelectedSurface : Surface, $"Appliquer {item.Name} animé");
                button.MinHeight = 34;
                button.Margin = new Thickness(0, 0, 6, 3);
                if (selected) button.BorderBrush = Windows11.Brush(item.Accent);
                panel.Children.Add(button);
            }
        }
        var videosHeading = Label("Mes vidéos", 15, Ink, FontWeights.SemiBold);
        videosHeading.Margin = new Thickness(0, 10, 0, 0);
        source.Children.Add(videosHeading);
        foreach (var item in prefs.Videos.Where(item => File.Exists(item.Video) && File.Exists(item.Poster)))
        {
            var video = ButtonFor(Path.GetFileNameWithoutExtension(item.Name),
                () => ConfigureWallpaper(WallpaperPreferences.Current with { VideoId = item.Id, Enabled = true }),
                clip == item ? SelectedSurface : Surface);
            video.MinHeight = 32;
            video.Margin = new Thickness(0, 5, 0, 0);
            source.Children.Add(video);
        }
        bool importing = wallpaperImport is not null;
        var import = ButtonFor(importing ? "Annuler la préparation" : "Importer une vidéo…", () =>
        {
            if (wallpaperImport is { } pending) pending.Cancel();
            else ImportWallpaper();
        });
        import.HorizontalAlignment = HorizontalAlignment.Left;
        import.MinHeight = 36;
        import.Margin = new Thickness(0, 8, 0, 0);
        source.Children.Add(import);
        var importHint = Label(importing ? "Préparation locale du MP4 à 30 FPS, sans piste audio." : "MP4, MOV, WMV et AVI compatibles Windows", 12, Muted);
        importHint.Margin = new Thickness(0, 6, 0, 0);
        source.Children.Add(importHint);
        left.Children.Add(CrosshairCard(source));

        var output = new StackPanel { Margin = new Thickness(14) };
        var toggle = ButtonFor(prefs.Enabled ? "Désactiver le fond animé" : "Activer le fond animé",
            () => ConfigureWallpaper(WallpaperPreferences.Current with { Enabled = !prefs.Enabled }), SelectedSurface);
        output.Children.Add(toggle);
        var fps = Label("Cadence du fond", 15, Ink, FontWeights.SemiBold);
        fps.Margin = new Thickness(0, 12, 0, 6);
        output.Children.Add(fps);
        if (clip is null)
        {
            var choices = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
            foreach (int rate in WallpaperPreferences.Rates)
            {
                bool selected = prefs.FrameRate(selectedTheme) == rate;
                var button = ButtonFor($"{rate} FPS",
                    () => ConfigureWallpaper(WallpaperPreferences.Current.WithFrameRate(selectedTheme, rate)),
                    selected ? SelectedSurface : Surface);
                button.MinHeight = 34;
                button.Padding = new Thickness(6, 0, 6, 0);
                button.Margin = new Thickness(0, 0, 4, 0);
                if (selected) button.BorderBrush = Windows11.Brush(selectedTheme.Accent);
                choices.Children.Add(button);
            }
            output.Children.Add(choices);
            var note = Label("Recadrage automatique. La cadence visible dépend de l’écran.", 12, Muted);
            note.Margin = new Thickness(0, 5, 0, 0);
            output.Children.Add(note);
        }
        else output.Children.Add(Label("Vidéo importée · 30 FPS", 13, Muted));
        var label = Label("Écran du fond d’écran", 15, Ink, FontWeights.SemiBold);
        label.Margin = new Thickness(0, 12, 0, 7);
        output.Children.Add(label);
        var auto = ButtonFor("Suivre l’écran choisi dans Bagdget",
            () => ConfigureWallpaper(WallpaperPreferences.Current with { DisplayId = null }), prefs.DisplayId is null ? SelectedSurface : Surface);
        auto.MinHeight = 33;
        output.Children.Add(auto);
        for (int index = 0; index < DisplayTarget.All.Count; index++)
        {
            var monitor = DisplayTarget.All[index];
            string name = $"Écran {index + 1} · {monitor.PixelWidth} × {monitor.PixelHeight}";
            var button = ButtonFor(name, () => ConfigureWallpaper(WallpaperPreferences.Current with { DisplayId = monitor.Id }),
                prefs.DisplayId == monitor.Id ? SelectedSurface : Surface);
            button.MinHeight = 32;
            button.Margin = new Thickness(0, 5, 0, 0);
            output.Children.Add(button);
        }
        right.Children.Add(CrosshairCard(output));

        var pause = new StackPanel { Margin = new Thickness(14) };
        pause.Children.Add(Label("Pause automatique en jeu", 15, Ink, FontWeights.SemiBold));
        var detail = Label("Image fixe en plein écran. Pour un jeu en fenêtre, ajoute son fichier .exe.", 13, Muted);
        detail.Margin = new Thickness(0, 6, 0, 8);
        pause.Children.Add(detail);
        foreach (string game in prefs.Games)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var remove = ButtonFor("Retirer", () => ConfigureWallpaper(WallpaperPreferences.Current with
            {
                Games = WallpaperPreferences.Current.Games.Where(item => !string.Equals(item, game, StringComparison.OrdinalIgnoreCase)).ToArray()
            }), accessibleName: $"Retirer {Path.GetFileNameWithoutExtension(game)}");
            remove.MinHeight = 29;
            DockPanel.SetDock(remove, System.Windows.Controls.Dock.Right);
            row.Children.Add(remove);
            var gameName = Label(Path.GetFileNameWithoutExtension(game), 12, Ink);
            gameName.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(gameName);
            pause.Children.Add(row);
        }
        var add = ButtonFor("Ajouter un jeu…", SelectWallpaperGame);
        add.MinHeight = 33;
        add.HorizontalAlignment = HorizontalAlignment.Left;
        pause.Children.Add(add);
        right.Children.Add(CrosshairCard(pause));
    }

    void AddWallpaperPreview(Grid preview, Theme theme, int rate)
    {
        var waves = new WaveMotion(theme, fitArtwork: true);
        preview.Children.Add(waves);
        var clock = new ArtworkClock(phase => waves.Phase = phase) { Rate = rate };
        void Start(object? sender, EventArgs args) { if (IsActive) clock.Start(); }
        void Stop(object? sender, EventArgs args) => clock.Stop(keepPosition: true);
        preview.Loaded += (_, _) =>
        {
            Activated += Start;
            Deactivated += Stop;
            Start(this, EventArgs.Empty);
        };
        preview.Unloaded += (_, _) =>
        {
            Activated -= Start;
            Deactivated -= Stop;
            Stop(this, EventArgs.Empty);
        };
    }

    void ConfigureWallpaper(WallpaperPreferences preferences)
    {
        WallpaperPreferences.Save(preferences);
        RefreshWallpaper();
        if (current == "Fonds animés") ShowPage(current);
    }

    async void ImportWallpaper()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importer un fond d’écran vidéo",
            Filter = "Vidéos compatibles Windows|*.mp4;*.m4v;*.mov;*.wmv;*.avi",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        using var cancellation = new CancellationTokenSource();
        wallpaperImport = cancellation;
        ShowPage("Fonds animés");
        try
        {
            var clip = await WallpaperPreferences.Import(dialog.FileName, cancellation.Token);
            var previous = WallpaperPreferences.Current;
            ConfigureWallpaper(previous with { VideoId = clip.Id, Videos = [.. previous.Videos, clip], Enabled = true });
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (IsLoaded && !cancellation.IsCancellationRequested)
                MessageBox.Show(this, $"La vidéo n’a pas pu être préparée. Essaie un MP4 H.264.{Environment.NewLine}{error.Message}", "Bagdget");
        }
        finally
        {
            wallpaperImport = null;
            if (IsLoaded && current == "Fonds animés") ShowPage(current);
        }
    }

    void SelectWallpaperGame()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choisir l’exécutable du jeu", Filter = "Jeux Windows (*.exe)|*.exe", CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var prefs = WallpaperPreferences.Current;
        if (!prefs.Games.Contains(dialog.FileName, StringComparer.OrdinalIgnoreCase))
            ConfigureWallpaper(prefs with { Games = [.. prefs.Games, dialog.FileName] });
    }
}
