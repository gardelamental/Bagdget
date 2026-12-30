using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    static readonly string GuideSettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Atelier", "guide-video.json");
    MediaElement? guideVideo;

    void GuidePage()
    {
        CloseGuideVideo();
        var source = GuideSource();
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var choose = ButtonFor(source is null ? "Choisir un fichier MP4" : "Changer de vidéo", SelectGuideVideo);
        DockPanel.SetDock(choose, System.Windows.Controls.Dock.Right);
        toolbar.Children.Add(choose);
        var fileName = Label(source is null ? "Vidéo explicative" : Path.GetFileName(source), 16, Ink, FontWeights.SemiBold);
        fileName.VerticalAlignment = VerticalAlignment.Center;
        fileName.Margin = new Thickness(0, 0, 15, 0);
        toolbar.Children.Add(fileName);
        page.Children.Add(toolbar);

        var frame = new Border
        {
            Height = 355, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Background = Metal("#282C3C", "#12141C"),
            ClipToBounds = true
        };
        page.Children.Add(frame);

        if (source is null)
        {
            var empty = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(20, 0, 20, 0)
            };
            var playIcon = Glyph("\uE768", 26, Windows11.Brush("#D1BEFF"));
            playIcon.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(new Border
            {
                Child = playIcon, Width = 60, Height = 60, CornerRadius = new CornerRadius(30),
                Background = Metal("#54456D", "#302844"), BorderBrush = Windows11.Brush("#7C70AD"),
                BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center
            });
            var message = Label("La vidéo du guide est à ajouter", 21, Ink, FontWeights.SemiBold);
            message.TextAlignment = TextAlignment.Center;
            message.Margin = new Thickness(0, 13, 0, 0);
            empty.Children.Add(message);
            var detail = Label("Choisis un MP4 depuis ton ordinateur.", 13, Muted);
            detail.TextAlignment = TextAlignment.Center;
            detail.Margin = new Thickness(0, 5, 0, 0);
            empty.Children.Add(detail);
            frame.Child = empty;
            return;
        }

        var media = new MediaElement
        {
            Source = new Uri(source, UriKind.Absolute), LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close, Stretch = Stretch.Uniform, ScrubbingEnabled = true
        };
        guideVideo = media;
        frame.Background = Brushes.Black;
        frame.Child = media;

        var controls = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var playback = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(playback, System.Windows.Controls.Dock.Left);
        controls.Children.Add(playback);

        var readout = Label("Vidéo locale", 13, Muted);
        readout.Margin = new Thickness(13, 0, 0, 0);
        readout.VerticalAlignment = VerticalAlignment.Center;
        controls.Children.Add(readout);
        bool playing = false;
        Button play = null!;
        // Make playback explicit so that opening the category never starts audio on its own.
        play = ButtonFor("Lire", () =>
        {
            if (playing) media.Pause();
            else media.Play();
            playing = !playing;
            play.Content = playing ? "Pause" : "Lire";
        }, SelectedSurface);
        play.Margin = new Thickness(0, 0, 8, 0);
        playback.Children.Add(play);
        playback.Children.Add(ButtonFor("Recommencer", () =>
        {
            media.Stop();
            media.Play();
            playing = true;
            play.Content = "Pause";
        }));
        media.MediaOpened += (_, _) =>
        {
            if (media.NaturalDuration.HasTimeSpan)
                readout.Text = "Durée · " + media.NaturalDuration.TimeSpan.ToString(@"hh\:mm\:ss");
        };
        media.MediaEnded += (_, _) =>
        {
            media.Stop();
            playing = false;
            play.Content = "Lire";
        };
        media.MediaFailed += (_, _) =>
        {
            playing = false;
            play.Content = "Lire";
            readout.Text = "Windows ne peut pas lire ce fichier. Choisis un autre MP4.";
            readout.Foreground = Windows11.Brush("#F2BFAD");
        };
        page.Children.Add(controls);
    }

    static string? GuideSource()
    {
        try
        {
            string? saved = JsonSerializer.Deserialize<string>(File.ReadAllText(GuideSettingsFile));
            if (IsLocalMp4(saved)) return saved;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return null;
    }

    static bool IsLocalMp4(string? path) => path is not null && Path.IsPathFullyQualified(path)
        && string.Equals(Path.GetExtension(path), ".mp4", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    void SelectGuideVideo()
    {
        var picker = new OpenFileDialog
        {
            Title = "Choisir la vidéo du guide", Filter = "Vidéos MP4 (*.mp4)|*.mp4",
            CheckFileExists = true, Multiselect = false
        };
        if (picker.ShowDialog(this) != true) return;
        if (!IsLocalMp4(picker.FileName)) throw new InvalidOperationException("Choisis un fichier MP4 accessible.");
        Directory.CreateDirectory(Path.GetDirectoryName(GuideSettingsFile)!);
        string temporary = GuideSettingsFile + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(picker.FileName));
        File.Move(temporary, GuideSettingsFile, overwrite: true);
        ShowPage("Guide vidéo");
    }

    void CloseGuideVideo()
    {
        guideVideo?.Close();
        guideVideo = null;
    }

    internal void ShowReleaseNotes() => ShowPage("Patch Notes");

    void PatchNotes()
    {
        var entries = new StackPanel { Margin = new Thickness(22, 18, 22, 20) };
        entries.Children.Add(Label("Bagdget 1.20.0", 22, Ink, FontWeights.SemiBold));
        Add("Packs par application", "Associe un pack à une application ou un jeu. Bagdget suit le premier plan et remet tes curseurs habituels quand tu changes de fenêtre.");
        var manageUpdate = Label("Bagdget 1.19.0", 19, Ink, FontWeights.SemiBold);
        manageUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(manageUpdate);
        Add("Gestion des packs", "Renomme, mets à jour ou supprime tes packs de curseurs depuis Bagdget.");
        var shareUpdate = Label("Bagdget 1.18.0", 19, Ink, FontWeights.SemiBold);
        shareUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(shareUpdate);
        Add("Partage de packs", "Importe ou exporte un pack de curseurs avec ses fichiers, ses quatre rôles, ses tailles et ses vitesses.");
        var packsUpdate = Label("Bagdget 1.17.0", 19, Ink, FontWeights.SemiBold);
        packsUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(packsUpdate);
        Add("Packs de curseurs", "Enregistre les quatre rôles, leurs tailles et les vitesses de tes ANI, puis applique le pack en un clic.");
        var rolesUpdate = Label("Bagdget 1.16.0", 19, Ink, FontWeights.SemiBold);
        rolesUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(rolesUpdate);
        Add("Rôles du pointeur", "Choisis et mémorise un curseur pour la flèche normale, les liens, le texte et le chargement. Les fichiers ANI fonctionnent pour les quatre rôles.");
        var speedUpdate = Label("Bagdget 1.15.0", 19, Ink, FontWeights.SemiBold);
        speedUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(speedUpdate);
        Add("Vitesse des curseurs animés", "Règle chaque curseur ANI de 0,5× à 2× avec effet immédiat dans l’aperçu et dans Windows.");
        var aniUpdate = Label("Bagdget 1.14.0", 19, Ink, FontWeights.SemiBold);
        aniUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(aniUpdate);
        Add("Curseurs animés", "Importe tes fichiers ANI et retrouve leur animation dans l’aperçu et sur le pointeur Windows.");
        var pointerUpdate = Label("Bagdget 1.13.0", 19, Ink, FontWeights.SemiBold);
        pointerUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(pointerUpdate);
        Add("Taille et import de curseurs", "Règle la taille du pointeur avec aperçu en direct, importe tes fichiers CUR ou PNG et place le point de clic sur tes PNG.");
        var cursorUpdate = Label("Bagdget 1.12.0", 19, Ink, FontWeights.SemiBold);
        cursorUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(cursorUpdate);
        Add("Curseur", "Cinq pointeurs à appliquer directement depuis Bagdget, avec aperçu sur fond clair et sombre et retour au pointeur Windows.");
        var widgetsUpdate = Label("Bagdget 1.11.0", 19, Ink, FontWeights.SemiBold);
        widgetsUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(widgetsUpdate);
        Add("Horloge du bureau", "Affiche l’heure et la date au centre de l’écran choisi avec les couleurs du thème.");
        Add("Widget Musique", "Agrandis séparément le lecteur, les textes et les commandes.");
        var folderUpdate = Label("Bagdget 1.10.1", 19, Ink, FontWeights.SemiBold);
        folderUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(folderUpdate);
        Add("Dossier Bureau", "Un seul panneau en graphite satiné garde les raccourcis lisibles sur tous les thèmes. La tuile du bureau revient quand le dossier se ferme.");
        var imageUpdate = Label("Bagdget 1.10.0", 19, Ink, FontWeights.SemiBold);
        imageUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(imageUpdate);
        Add("Thèmes personnels", "Importe une image pour créer un fond animé et extraire sa palette. Les thèmes se cadrent sur l’écran choisi et mémorisent leur cadence.");
        var artworkUpdate = Label("Bagdget 1.9.0", 19, Ink, FontWeights.SemiBold);
        artworkUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(artworkUpdate);
        Add("Thèmes", "Mercure et Spectre recolorent et animent les deux nouveaux visuels. Cadence au choix dans Fonds animés.");
        Add("Bureau", "Les coins du dossier révèlent maintenant le fond d’écran.");
        var designUpdate = Label("Bagdget 1.8.0", 19, Ink, FontWeights.SemiBold);
        designUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(designUpdate);
        Add("Interface", "Nouvelle navigation latérale, surfaces graphite et commandes communes aux pages Bagdget.");
        Add("Flocons", "Un seul réglage dans la barre du haut contrôle les flocons sur toutes les pages et les fenêtres Bagdget.");
        var launcherUpdate = Label("Bagdget 1.7.0", 19, Ink, FontWeights.SemiBold);
        launcherUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(launcherUpdate);
        Add("Menu Windows", "Retrouve les applications, les réglages rapides, la personnalisation et les commandes d’alimentation dans le menu Bagdget.");
        var calendarUpdate = Label("Bagdget 1.6.0", 19, Ink, FontWeights.SemiBold);
        calendarUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(calendarUpdate);
        Add("Date et heure", "Un clic sur l’horloge du dock ouvre le calendrier mensuel.");
        var systemUpdate = Label("Bagdget 1.5.0", 19, Ink, FontWeights.SemiBold);
        systemUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(systemUpdate);
        Add("Son et Wi-Fi", "Le dock ouvre les panneaux de volume, de sortie audio et de connexion Wi-Fi.");
        var desktopUpdate = Label("Bagdget 1.4.0", 19, Ink, FontWeights.SemiBold);
        desktopUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(desktopUpdate);
        Add("Bureau", "Le dossier reste sur le calque du Bureau et sa grille laisse plus de place aux icônes.");
        var homeUpdate = Label("Bagdget 1.3.0", 19, Ink, FontWeights.SemiBold);
        homeUpdate.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(homeUpdate);
        Add("Accueil", "La page d’accueil regroupe les accès rapides et propose des flocons configurables.");
        var wallpaperVerification = Label("Bagdget 1.2.8", 19, Ink, FontWeights.SemiBold);
        wallpaperVerification.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(wallpaperVerification);
        Add("Fonds animés", "Bagdget attend que les icônes du Bureau soient prêtes et retrouve son calque si l’Explorateur le recrée. Le statut de la vidéo indique quand la lecture démarre.");
        var wallpaperFix = Label("Bagdget 1.2.7", 19, Ink, FontWeights.SemiBold);
        wallpaperFix.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(wallpaperFix);
        Add("Fonds animés", "Les thèmes s’affichent directement au choix et leurs vagues sont visibles dans l’aperçu. Le Bureau Windows reprend l’animation en quittant le plein écran.");
        var wallpapers = Label("Bagdget 1.2.6", 19, Ink, FontWeights.SemiBold);
        wallpapers.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(wallpapers);
        Add("Fonds animés", "Aurora, Ember et Ice ont des vagues animées. Importe une vidéo locale à 30 FPS sans son, choisis son écran et retrouve l’animation après la partie.");
        var crosshair = Label("Bagdget 1.2.5", 19, Ink, FontWeights.SemiBold);
        crosshair.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(crosshair);
        Add("Crosshair", "Choisis un point, une croix, un cercle ou une image importée. Ajuste la taille, l’épaisseur, l’écart de la croix, l’opacité et la couleur RGB avec l’aperçu en direct.");
        var screenTools = Label("Bagdget 1.2.4", 19, Ink, FontWeights.SemiBold);
        screenTools.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(screenTools);
        Add("Visuel PC", "Choisis l’écran du dock, du menu, du dossier Bureau, du lecteur et des effets. Règle la taille et la couleur du crosshair ou l’intensité du filtre de couleur.");
        Add("Widget Musique", "Les libellés, messages et sections de la file suivent la perspective du mode 3D.");
        var perspective = Label("Bagdget 1.2.3", 19, Ink, FontWeights.SemiBold);
        perspective.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(perspective);
        Add("Widget Musique", "Le mode 3D affiche le lecteur, les commandes étirées et les titres inclinés sans panneaux de fond.");
        var youtube = Label("Bagdget 1.2.2", 19, Ink, FontWeights.SemiBold);
        youtube.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(youtube);
        Add("YouTube et YouTube Music", "L’extension navigateur lit les cinq prochains titres affichés dans ta playlist ou ton mix. Le bouton Connecter YouTube se trouve dans Widgets.");
        var fix = Label("Bagdget 1.2.1", 19, Ink, FontWeights.SemiBold);
        fix.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(fix);
        Add("Widget Musique", "Le lecteur s’ouvre dans l’exécutable autonome et le logo Spotify se charge à l’affichage de la file en direct.");
        var streaming = Label("Bagdget 1.2.0", 19, Ink, FontWeights.SemiBold);
        streaming.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(streaming);
        Add("Spotify", "Une fois le compte autorisé, la file suit les cinq prochains titres du lecteur Spotify.");
        Add("Lecteur", "Le mode 3D incline aussi le lecteur. Les pochettes sont centrées et gardent leurs proportions.");
        Add("Apple Music", "Les liens de playlists Apple Music sont reconnus et le widget peut piloter la lecture exposée à Windows.");
        var previous = Label("Bagdget 1.1.1", 19, Ink, FontWeights.SemiBold);
        previous.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(previous);
        Add("Lecteur", "Le fond du widget est réglable jusqu’à 0 %. La pochette peut être masquée séparément.");
        Add("File d’attente", "Cinq emplacements numérotés s’affichent d’emblée. Les titres à suivre sont éditables directement depuis le widget.");
        Add("Bureau", "Le dossier affiche des icônes plus grandes, une grille aérée et des réglages de taille et d’opacité.");
        var history = Label("Bagdget 1.1.0", 19, Ink, FontWeights.SemiBold);
        history.Margin = new Thickness(0, 22, 0, 0);
        entries.Children.Add(history);
        Add("Accueil", "Les catégories Visuel PC, Guide vidéo et Patch Notes sont accessibles depuis le nouveau menu principal.");
        Add("Widget Musique", "La taille se règle et la liste des titres se déplie en perspective 3D ou à plat. Importe une liste M3U, M3U8 ou TXT pour afficher les titres à venir. Windows transmet le titre en cours des services de streaming. Le mode premier plan s’applique aux jeux en plein écran sans bordure.");
        Add("Dossier Bureau", "Les raccourcis sont accessibles depuis un dossier flottant avec aperçu. Les icônes du bureau Windows sont masquées pendant l’activation du dossier.");
        Add("Guide vidéo", "Sélectionne un MP4 local pour le lire directement dans Bagdget.");
        page.Children.Add(new Border
        {
            Child = entries, Background = Surface, BorderBrush = Line,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14)
        });

        void Add(string name, string detail)
        {
            var label = Label(name, 15, Ink, FontWeights.SemiBold);
            label.Margin = new Thickness(0, 15, 0, 3);
            entries.Children.Add(label);
            entries.Children.Add(Label(detail, 14, Muted));
        }
    }
}
