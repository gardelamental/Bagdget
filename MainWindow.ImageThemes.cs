using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Atelier;

partial class MainWindow
{
    bool importingImageTheme;

    static StackPanel ThemeSwatches(Theme theme)
    {
        var colors = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (string tone in new[] { theme.Background, theme.Accent, theme.Second })
        {
            var chip = new Border
            {
                Width = 19, Height = 10, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 5, 0),
                Background = Windows11.Brush(tone), BorderBrush = Line, BorderThickness = new Thickness(1), ToolTip = tone
            };
            System.Windows.Automation.AutomationProperties.SetName(chip, tone);
            colors.Children.Add(chip);
        }
        return colors;
    }

    Button ImageThemeImportButton()
    {
        var button = ButtonFor(importingImageTheme ? "Préparation du thème…" : "Importer une image…", ImportThemeImage, SelectedSurface);
        button.IsEnabled = !importingImageTheme;
        button.MinHeight = 35;
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 6, 0, 3);
        return button;
    }

    async void ImportThemeImage()
    {
        if (importingImageTheme) return;
        var picker = new OpenFileDialog
        {
            Title = "Créer un thème Bagdget à partir d’une image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp;*.avif|Tous les fichiers|*.*",
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) != true) return;
        importingImageTheme = true;
        ShowPage(current);
        try
        {
            string[] names = AllThemes.Select(theme => theme.Name).ToArray();
            var imported = await Task.Run(() => ImageThemes.Prepare(picker.FileName, names));
            if (!IsLoaded)
            {
                ImageThemes.Discard(imported);
                return;
            }
            ImageThemes.Register(imported);
            var prefs = WallpaperPreferences.Current;
            ConfigureWallpaper(prefs with { Theme = imported.AsTheme().Key, VideoId = null });
            if (current == "Thèmes") ShowPage("Fonds animés");
        }
        catch (Exception error) when (error is IOException or NotSupportedException or FormatException or ArgumentException or
            UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            if (IsLoaded)
                MessageBox.Show(this, "Bagdget n’a pas pu lire cette image. Essaie un PNG ou un JPEG." +
                    Environment.NewLine + error.Message, "Bagdget");
        }
        finally
        {
            importingImageTheme = false;
            if (IsLoaded && (current is "Thèmes" or "Fonds animés")) ShowPage(current);
        }
    }
}
