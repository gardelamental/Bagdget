using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

partial class MainWindow
{
    FrameworkElement BrandMark()
    {
        var uri = new Uri("pack://application:,,,/Bagdget.ico", UriKind.Absolute);
        var decoder = BitmapDecoder.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var image = decoder.Frames.OrderBy(frame => Math.Abs(frame.PixelWidth - 64)).First();
        Icon = image;
        var mark = new Image { Width = 37, Height = 37, Source = image };
        RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        return mark;
    }

    Button NavigationButton(string label, string icon, bool selected)
    {
        var row = new Grid();
        var marker = new Border
        {
            Width = 3, Height = 16, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(AccentColor),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Visibility = selected ? Visibility.Visible : Visibility.Hidden
        };
        row.Children.Add(marker);
        var caption = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(11, 0, 0, 0) };
        caption.Children.Add(Glyph(icon, 14, selected ? Ink : Muted));
        var text = Label(label, 13, selected ? Ink : Muted, selected ? FontWeights.SemiBold : FontWeights.Normal);
        text.Margin = new Thickness(9, 0, 0, 0);
        caption.Children.Add(text);
        row.Children.Add(caption);
        var button = ButtonFor(row, () => ShowPage(label), selected ? SelectionMetal() : Brushes.Transparent, label);
        button.Padding = new Thickness(0, 0, 10, 0);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        return button;
    }

    void Home()
    {
        var hero = new Grid { Height = 315, Background = Windows11.Brush("#1B1E2C") };
        hero.Children.Add(new AuroraArtwork(Selected));
        hero.Children.Add(new Border
        {
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(245, 13, 16, 29), 0),
                new(Color.FromArgb(202, 15, 19, 34), .34),
                new(Color.FromArgb(64, 15, 19, 34), .77),
                new(Color.FromArgb(35, 18, 19, 30), 1)
            }, new Point(0, .8), new Point(1, .2))
        });
        var desktop = DesktopIllustration();
        desktop.HorizontalAlignment = HorizontalAlignment.Right;
        desktop.VerticalAlignment = VerticalAlignment.Center;
        desktop.Margin = new Thickness(0, 0, 34, 0);
        desktop.Opacity = .90;
        hero.Children.Add(desktop);
        var copy = new StackPanel { Margin = new Thickness(27, 24, 22, 24), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        var theme = Label($"Thème · {Selected.Name}", 13, Windows11.Brush("#CCD9FF"), FontWeights.SemiBold);
        theme.Margin = new Thickness(0, 0, 0, 10);
        copy.Children.Add(theme);
        var heading = Label("Personnaliser\nle bureau", 39, Ink, FontWeights.SemiBold);
        heading.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        copy.Children.Add(heading);
        var action = ButtonFor("Ouvrir Visuel PC  →", () => ShowPage("Visuel PC"), SelectionMetal());
        action.HorizontalAlignment = HorizontalAlignment.Left;
        action.Margin = new Thickness(0, 18, 0, 0);
        copy.Children.Add(action);
        hero.Children.Add(copy);
        hero.SizeChanged += (_, e) =>
        {
            hero.Clip = new RectangleGeometry(new Rect(e.NewSize), 20, 20);
            desktop.Visibility = e.NewSize.Width >= 645 ? Visibility.Visible : Visibility.Collapsed;
        };
        GlassLight.Add(hero, AccentColor, 20);
        page.Children.Add(new Border
        {
            Child = hero, BorderBrush = Metal("#9CA9C7F0", "#464B618F"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20), ClipToBounds = true
        });

        var links = new UniformGrid { Rows = 1, Margin = new Thickness(0, 8, 0, 0) };
        var title = Label("Accès rapides", 21, Ink, FontWeights.SemiBold);
        title.Margin = new Thickness(0, 19, 0, 0);
        page.Children.Add(title);
        foreach (var (name, description, glyph) in new[]
        {
            ("Fonds animés", "Vagues et vidéos", "\uEB9F"),
            ("Widgets", "Lecteur Musique", "\uE8FD"),
            ("Bureau", "Dossier de raccourcis", "\uE8B7")
        })
        {
            var face = new StackPanel();
            face.Children.Add(Glyph(glyph, 19, Windows11.Brush("#C9D8F9")));
            var label = Label(name, 16, Ink, FontWeights.SemiBold);
            label.Margin = new Thickness(0, 5, 0, 2);
            face.Children.Add(label);
            face.Children.Add(Label(description, 12, Muted));
            var link = ButtonFor(face, () => ShowPage(name), Surface, name);
            link.Padding = new Thickness(13, 8, 8, 8);
            link.HorizontalContentAlignment = HorizontalAlignment.Left;
            link.MinHeight = 91;
            link.Margin = new Thickness(0, 0, 8, 0);
            links.Children.Add(link);
        }
        page.Children.Add(links);
        page.Children.Add(ThemeActions());
    }

    static FrameworkElement DesktopIllustration()
    {
        var unit = new Grid { Width = 334, Height = 217, IsHitTestVisible = false };
        var frame = new Border
        {
            Height = 180, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(15),
            BorderBrush = Metal("#D4D9EBFF", "#677C91C0"), BorderThickness = new Thickness(1),
            Background = Metal("#475269", "#1C2537"), Padding = new Thickness(6)
        };
        var screen = new Grid();
        screen.SizeChanged += (_, e) => screen.Clip = new RectangleGeometry(new Rect(e.NewSize), 10, 10);
        screen.Children.Add(new AuroraArtwork(Selected));
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var glyph in new[] { "\uE71D", "\uE8B7", "\uE8D6", "\uE701" })
        {
            var icon = Glyph(glyph, 11);
            icon.Margin = new Thickness(5, 0, 5, 0);
            bar.Children.Add(icon);
        }
        screen.Children.Add(new Border
        {
            Child = bar, Background = Windows11.Brush("#AD171C2C"), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(9, 5, 9, 5), BorderThickness = new Thickness(1),
            BorderBrush = Windows11.Brush("#7CAFCAE7"), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 8)
        });
        frame.Child = screen;
        unit.Children.Add(frame);
        unit.Children.Add(new Border
        {
            Width = 49, Height = 26, CornerRadius = new CornerRadius(0, 0, 10, 10),
            Background = Metal("#8C9FBF", "#27304F"), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 13)
        });
        unit.Children.Add(new Border
        {
            Width = 102, Height = 4, CornerRadius = new CornerRadius(2), Background = Windows11.Brush("#A8AFCBEA"),
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12)
        });
        return unit;
    }
}
