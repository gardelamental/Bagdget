using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Atelier;

partial class MainWindow
{
    void AddSpotifyQueueSettings(Panel sources)
    {
        var connection = SpotifyQueueClient.Current;
        sources.Children.Add(MusicSourceCard("Spotify", connection.Connected ? "File automatique active" : "Autorisation Spotify", ShowSpotifyConnection));
    }

    void ShowSpotifyConnection()
    {
        var service = SpotifyQueueClient.Current;
        var dialog = new Window
        {
            Owner = this, Title = "Bagdget · Connexion Spotify", Width = 560, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Background = Metal("#30343D", "#1C1F27"), Foreground = Ink
        };
        var content = new StackPanel { Margin = new Thickness(24) };
        content.Children.Add(Label("File Spotify en direct", 24, Ink, FontWeights.SemiBold));
        var instructions = Label("Crée ou ouvre ton application Web API dans Spotify Developer. Ajoute cette adresse de retour, puis colle le Client ID. Un compte Premium est requis pour créer l’application.", 13, Muted);
        instructions.Margin = new Thickness(0, 9, 0, 11);
        content.Children.Add(instructions);
        var callback = new TextBox
        {
            Text = SpotifyQueueClient.RedirectToRegister, IsReadOnly = true, Padding = new Thickness(9, 6, 9, 6),
            Background = Windows11.Brush("#171921"), Foreground = Ink, BorderBrush = Line
        };
        System.Windows.Automation.AutomationProperties.SetName(callback, "Adresse de retour Spotify à copier");
        content.Children.Add(callback);
        var field = MusicField("Client ID Spotify", 64);
        field.Input.Text = service.ClientId ?? "";
        field.Container.Margin = new Thickness(0, 14, 0, 0);
        content.Children.Add(field.Container);

        var actions = new WrapPanel { Margin = new Thickness(0, 13, 0, 0) };
        var status = Label("", 13, Muted);
        status.Margin = new Thickness(0, 8, 0, 0);
        using var cancellation = new CancellationTokenSource();
        dialog.Closed += (_, _) => cancellation.Cancel();

        var dashboard = ButtonFor("Tableau de bord Spotify", () =>
        {
            using var browser = Process.Start(new ProcessStartInfo("https://developer.spotify.com/dashboard") { UseShellExecute = true });
        });
        dashboard.Margin = new Thickness(0, 0, 8, 6);
        actions.Children.Add(dashboard);
        Button connect = null!, disconnect = null!;
        connect = ButtonFor("Autoriser la file", () => _ = ChangeConnection(true), SelectedSurface);
        connect.Margin = new Thickness(0, 0, 8, 6);
        actions.Children.Add(connect);
        disconnect = ButtonFor("Déconnecter", () => _ = ChangeConnection(false));
        disconnect.IsEnabled = service.Connected;
        disconnect.Margin = new Thickness(0, 0, 0, 6);
        actions.Children.Add(disconnect);
        content.Children.Add(actions);
        content.Children.Add(status);
        dialog.Content = BagdgetSnow.Dialog(content, AccentColor);
        dialog.ShowDialog();

        async Task ChangeConnection(bool authorize)
        {
            connect.IsEnabled = disconnect.IsEnabled = false;
            status.Text = authorize ? "En attente de l’autorisation dans le navigateur…" : "";
            try
            {
                if (authorize) await service.ConnectAsync(field.Input.Text, cancellation.Token);
                else await service.DisconnectAsync();
                musicWidget?.WakeSpotifyQueue();
                if (current == "Widgets") ShowPage(current);
                if (dialog.IsVisible) dialog.DialogResult = true;
            }
            catch (Exception error) when (error is InvalidOperationException or HttpRequestException or SocketException or
                IOException or UnauthorizedAccessException or CryptographicException or System.Text.Json.JsonException or
                OperationCanceledException or System.ComponentModel.Win32Exception)
            {
                if (!dialog.IsVisible) return;
                status.Text = error is HttpRequestException or SocketException or OperationCanceledException
                    ? "Impossible de joindre Spotify ou de recevoir le retour du navigateur." : error.Message;
                connect.IsEnabled = true;
                disconnect.IsEnabled = service.Connected;
            }
        }
    }
}
