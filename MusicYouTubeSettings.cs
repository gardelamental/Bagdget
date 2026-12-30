using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

namespace Atelier;

partial class MainWindow
{
    static readonly string[] YouTubeFiles =
        ["manifest.json", "queue.js", "content.js", "background.js", "popup.html", "popup.css", "popup.js"];

    void AddYouTubeQueueSettings(Panel sources)
    {
        sources.Children.Add(MusicSourceCard("YouTube", YouTubeQueueBridge.Instance.Fresh is null
            ? "Playlists et mixes du navigateur" : "File du navigateur détectée", ShowYouTubeConnection));
    }

    void ShowYouTubeConnection()
    {
        var preferences = MusicPreferences.Current;
        string key = preferences.YouTubePairingCode is { Length: 32 } stored ? stored
            : Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        YouTubeQueueBridge.Instance.Start(key);
        if (key != preferences.YouTubePairingCode)
            MusicPreferences.Save(preferences with { YouTubePairingCode = key });

        var dialog = new Window
        {
            Owner = this, Title = "Bagdget · File YouTube", Width = 570, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = Metal("#30343D", "#1C1F27"), Foreground = Ink
        };
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(Label("File YouTube automatique", 24, Ink, FontWeights.SemiBold));
        var install = Label("1. Ouvre le dossier de l’extension. Dans Opera, va sur opera://extensions, active le mode développeur et choisis « Charger l’extension non empaquetée ». Sélectionne ce dossier.", 13, Muted);
        install.Margin = new Thickness(0, 9, 0, 8);
        body.Children.Add(install);
        var export = ButtonFor("Ouvrir le dossier de l’extension", () => OpenYouTubeExtensionDirectory());
        export.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(export);
        var pair = Label("2. Ouvre l’extension « Bagdget · File YouTube », colle ce code et clique sur « Associer à Bagdget ».", 13, Muted);
        pair.Margin = new Thickness(0, 14, 0, 8);
        body.Children.Add(pair);

        var actions = new DockPanel();
        var copy = ButtonFor("Copier", () => Clipboard.SetText(key), SelectedSurface);
        copy.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(copy, System.Windows.Controls.Dock.Right);
        actions.Children.Add(copy);
        var code = new TextBox
        {
            Text = key, IsReadOnly = true, Padding = new Thickness(9, 0, 9, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Windows11.Brush("#171921"), Foreground = Ink, BorderBrush = Line
        };
        System.Windows.Automation.AutomationProperties.SetName(code, "Code de connexion locale");
        actions.Children.Add(code);
        body.Children.Add(actions);
        var watch = Label("3. Recharge ton onglet YouTube si l’extension vient d’être installée. Lance ton mix ou ta playlist. Dans YouTube Music, ouvre « À suivre » si le lecteur ne montre pas encore sa file.", 13, Muted);
        watch.Margin = new Thickness(0, 13, 0, 0);
        body.Children.Add(watch);

        dialog.Content = BagdgetSnow.Dialog(body, AccentColor);
        dialog.ShowDialog();
        if (current == "Widgets") ShowPage(current);
    }

    void OpenYouTubeExtensionDirectory()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Atelier", "Extension YouTube");
        Directory.CreateDirectory(directory);
        foreach (var name in YouTubeFiles)
        {
            using var source = typeof(MainWindow).Assembly.GetManifestResourceStream("Bagdget.YouTubeExtension." + name)
                ?? throw new InvalidOperationException("L’extension YouTube est incomplète dans cette version.");
            using var destination = File.Create(Path.Combine(directory, name));
            source.CopyTo(destination);
        }
        using var explorer = Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true });
    }
}
