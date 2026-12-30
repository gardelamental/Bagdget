using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Atelier;

sealed class LiveWallpaper : IDisposable
{
    readonly DispatcherTimer watch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
    readonly ArtworkClock drawing;
    readonly WallpaperGame games = new();
    DesktopWallpaperHost? host;
    Grid? canvas;
    WaveMotion? waves;
    MediaElement? video;
    WallpaperClip? clip;
    DisplayTarget? display;
    Theme? theme;
    TimeSpan resumeAt;
    int clearSamples;
    bool paused;
    bool playbackFailed;
    DateTime retryAt;
    public event Action<string>? StatusChanged;
    public string Status { get; private set; } = "Animation désactivée";

    public LiveWallpaper()
    {
        watch.Tick += (_, _) => Check();
        drawing = new ArtworkClock(phase =>
        {
            if (waves is not null) waves.Phase = phase;
        });
    }

    public void Refresh(Theme selected)
    {
        var prefs = WallpaperPreferences.Current;
        if (!prefs.Enabled)
        {
            Dispose();
            SetStatus("Animation désactivée");
            return;
        }
        var monitor = DisplayTarget.All.FirstOrDefault(item => item.Id == prefs.DisplayId) ?? DisplayTarget.Selected;
        var next = prefs.Videos.FirstOrDefault(item => item.Id == prefs.VideoId && File.Exists(item.Video) && File.Exists(item.Poster));
        drawing.Rate = prefs.FrameRate(selected);
        if (display != monitor || clip != next || theme != selected || playbackFailed)
        {
            CloseHost();
            display = monitor;
            clip = next;
            theme = selected;
            resumeAt = TimeSpan.Zero;
            paused = false;
        }
        retryAt = DateTime.MinValue;
        Check();
        if (waves is not null && !paused) ThemeStatus();
        watch.Start();
    }

    void Check()
    {
        if (display is null || theme is null) return;
        bool blocked = games.RequiresStillFrame(WallpaperPreferences.Current.Games);
        if (blocked) clearSamples = 0;
        else clearSamples = Math.Min(2, clearSamples + 1);
        bool nextPaused = blocked || (paused && clearSamples < 2);
        if (host is null || !host.IsAlive)
        {
            if (DateTime.UtcNow < retryAt) return;
            CloseHost();
            paused = nextPaused;
            try
            {
                canvas = MakeCanvas(theme, clip);
                host = new DesktopWallpaperHost(canvas, display);
                UpdatePlayback();
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or IOException or
                UnauthorizedAccessException or NotSupportedException or FormatException)
            {
                CloseHost();
                retryAt = DateTime.UtcNow.AddSeconds(5);
                SetStatus(error.Message);
            }
        }
        else
        {
            host.MaintainOrder();
            if (playbackFailed) return;
            if (paused != nextPaused)
            {
                paused = nextPaused;
                UpdatePlayback();
            }
        }
    }

    Grid MakeCanvas(Theme t, WallpaperClip? selected)
    {
        var root = new Grid { ClipToBounds = true, Background = Windows11.Brush(t.Background) };
        if (selected is not null)
        {
            var poster = new Image
            {
                Stretch = Stretch.UniformToFill, Source = LoadPoster(selected.Poster)
            };
            RenderOptions.SetBitmapScalingMode(poster, BitmapScalingMode.HighQuality);
            root.Children.Add(poster);
        }
        else
        {
            if (t.Artwork is null) root.Children.Add(new AuroraArtwork(t, showWaves: false));
            waves = new WaveMotion(t);
            root.Children.Add(waves);
        }
        return root;
    }

    internal static BitmapSource LoadPoster(string path)
    {
        using var source = File.OpenRead(path);
        var image = BitmapFrame.Create(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze();
        return image;
    }

    void UpdatePlayback()
    {
        if (canvas is null) return;
        if (paused)
        {
            StopMotion(keepPosition: true);
            SetStatus("Image fixe · jeu ou plein écran");
            return;
        }
        if (waves is not null)
        {
            drawing.Start();
            ThemeStatus();
        }
        else if (clip is not null && video is null)
        {
            var player = new MediaElement
            {
                Source = new Uri(clip.Video), LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close,
                Stretch = Stretch.UniformToFill, IsMuted = true, Volume = 0, Opacity = 0
            };
            video = player;
            player.MediaOpened += (_, _) =>
            {
                if (video != player) return;
                if (resumeAt > TimeSpan.Zero && player.NaturalDuration.HasTimeSpan && resumeAt < player.NaturalDuration.TimeSpan)
                    player.Position = resumeAt;
                player.Opacity = 1;
                SetStatus("Animation active · 30 FPS · sans son");
            };
            player.MediaEnded += (_, _) =>
            {
                if (video != player) return;
                player.Position = TimeSpan.Zero;
                player.Play();
            };
            player.MediaFailed += (_, _) =>
            {
                if (video != player) return;
                playbackFailed = true;
                StopMotion(keepPosition: false);
                SetStatus("Lecture indisponible · image fixe");
            };
            canvas.Children.Add(player);
            SetStatus("Chargement de la vidéo…");
            player.Play();
        }
    }

    void StopMotion(bool keepPosition)
    {
        drawing.Stop(keepPosition);
        if (video is not { } player) return;
        video = null;
        resumeAt = keepPosition ? player.Position : TimeSpan.Zero;
        player.Close();
        canvas?.Children.Remove(player);
    }

    void CloseHost()
    {
        StopMotion(keepPosition: false);
        host?.Dispose();
        host = null;
        canvas = null;
        waves = null;
        playbackFailed = false;
    }

    public void Dispose()
    {
        watch.Stop();
        CloseHost();
        display = null;
    }

    void SetStatus(string value)
    {
        if (value == Status) return;
        Status = value;
        StatusChanged?.Invoke(value);
    }

    void ThemeStatus() => SetStatus($"Animation active · jusqu’à {drawing.Rate} FPS · sans son");
}

sealed class WaveMotion : FrameworkElement
{
    readonly Theme theme;
    readonly Color shade;
    readonly bool fitArtwork;
    double phase;

    public WaveMotion(Theme theme, bool fitArtwork = false)
    {
        this.theme = theme;
        this.fitArtwork = fitArtwork;
        shade = (Color)ColorConverter.ConvertFromString(theme.Second);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }
    public double Phase
    {
        set { phase = value; InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0) return;
        if (ThemeArtwork.Draw(dc, theme, new Size(width, height), VisualTreeHelper.GetDpi(this), phase, fitArtwork)) return;
        double roll = Math.Sin(phase * .58) * .083;
        double sweep = Math.Cos(phase * .41) * .12;
        var ribbon = new StreamGeometry();
        using (var context = ribbon.Open())
        {
            for (int line = 0; line < 16; line++)
            {
                double gap = line * .0068;
                context.BeginFigure(new Point(-width * .11, height * (.90 + gap)), false, false);
                context.BezierTo(new Point(width * .29, height * (.84 + gap + roll)),
                    new Point(width * (.27 + sweep), height * (.19 + gap - roll)),
                    new Point(width * .49, height * (.37 + gap + roll)), true, false);
                context.BezierTo(new Point(width * (.70 - sweep), height * (.48 + gap + roll)),
                    new Point(width * .84, height * (.84 + gap - roll)),
                    new Point(width * 1.12, height * (.39 + gap)), true, false);
            }
        }
        var shine = new LinearGradientBrush(Color.FromArgb(0, shade.R, shade.G, shade.B),
            Color.FromArgb(135, shade.R, shade.G, shade.B), 6);
        shine.GradientStops.Insert(1, new GradientStop(Color.FromArgb(111, 205, 215, 255), .49 + sweep));
        dc.DrawGeometry(null, new Pen(shine, 1.1), ribbon);
    }
}
