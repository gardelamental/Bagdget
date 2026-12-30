using System.Windows;
using System.Windows.Controls;

namespace Atelier;

partial class MainWindow
{
    readonly DesktopClock desktopClock = new();

    void RefreshDesktopClock() =>
        desktopClock.Apply(Settings.Current.ClockOnDesktop, Selected, DisplayTarget.Selected);

    FrameworkElement DesktopClockSettings()
    {
        var content = new DockPanel { Margin = new Thickness(17) };
        var preview = new Viewbox
        {
            Width = 193, Height = 86, Margin = new Thickness(20, 0, 0, 0),
            Child = new DesktopClockFace(Selected) { Width = 390, Height = 174 }
        };
        DockPanel.SetDock(preview, System.Windows.Controls.Dock.Right);
        content.Children.Add(preview);

        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        details.Children.Add(Label("Horloge du bureau", 19, Ink, FontWeights.SemiBold));
        var description = Label("Heure et date au centre de l’écran choisi.", 13, Muted);
        description.Margin = new Thickness(0, 4, 0, 9);
        details.Children.Add(description);
        bool enabled = Settings.Current.ClockOnDesktop;
        var toggle = ButtonFor(enabled ? "Masquer l’horloge" : "Afficher au centre", () =>
        {
            Settings.Current = Settings.Current with { ClockOnDesktop = !Settings.Current.ClockOnDesktop };
            Settings.Save();
            RefreshDesktopClock();
            ShowPage(current);
        }, enabled ? SelectedSurface : Surface);
        toggle.HorizontalAlignment = HorizontalAlignment.Left;
        toggle.MinHeight = 32;
        details.Children.Add(toggle);
        content.Children.Add(details);
        var card = CrosshairCard(content);
        card.Margin = new Thickness(0, 0, 0, 13);
        return card;
    }
}
