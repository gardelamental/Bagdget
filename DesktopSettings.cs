using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Atelier;

partial class MainWindow
{
    void DesktopSettings()
    {
        var face = new Grid { Height = 153, ClipToBounds = true };
        face.Children.Add(new AuroraArtwork(Selected));
        face.Children.Add(new Border { Background = Metal("#EF151B2D", "#7820334D") });
        var details = new StackPanel { Margin = new Thickness(21, 17, 15, 17), VerticalAlignment = VerticalAlignment.Center };
        details.Children.Add(Glyph("\uE8B7", 25, Windows11.Brush("#D7E3FF")));
        var title = Label("Dossier de raccourcis", 22, Ink, FontWeights.SemiBold);
        title.Margin = new Thickness(0, 7, 0, 4);
        details.Children.Add(title);
        details.Children.Add(Label("Le dossier s’affiche sur le bureau quand le thème Bagdget est actif.", 13, Ink));
        face.Children.Add(details);
        face.SizeChanged += (_, e) => face.Clip = new RectangleGeometry(new Rect(e.NewSize), 17, 17);
        GlassLight.Add(face, AccentColor, 17);
        page.Children.Add(new Border
        {
            Child = face, CornerRadius = new CornerRadius(17), ClipToBounds = true,
            BorderThickness = new Thickness(1), BorderBrush = Line, Margin = new Thickness(0, 0, 0, 8)
        });

        Toggle("Regrouper les raccourcis du bureau", Settings.Current.DesktopFolder,
            enabled => Settings.Current = Settings.Current with { DesktopFolder = enabled });
        Range("Taille du dossier", .8, 1.3, Settings.Current.DesktopFolderScale, v => $"{v:P0}",
            value => Settings.Current = Settings.Current with { DesktopFolderScale = value });
        Range("Opacité de la tuile Bureau", .25, 1, Settings.Current.DesktopFolderOpacity, v => $"{v:P0}",
            value => Settings.Current = Settings.Current with { DesktopFolderOpacity = value });

        var open = ButtonFor("Ouvrir les fichiers du Bureau", () =>
        {
            using var explorer = Process.Start(new ProcessStartInfo("explorer.exe", "shell:Desktop"));
        });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new Thickness(0, 16, 0, 0);
        page.Children.Add(open);
    }
}
