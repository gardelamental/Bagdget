using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

record SpotifyQueueSnapshot(string Title, string Artist, MusicQueueTrack[] Upcoming)
{
    internal bool Matches(PlayingTrack? session)
    {
        if (session is null || session.Source is not ("Spotify" or "Lecture Windows") ||
            !string.Equals(Title.Trim(), session.Title.Trim(), StringComparison.OrdinalIgnoreCase)) return false;
        return session.Source == "Spotify" ||
            (Artist.Length > 0 && session.Artist.Length > 0 &&
             string.Equals(Artist.Trim(), session.Artist.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}

sealed class SpotifyQueueClient
{
    internal const string RedirectToRegister = "http://127.0.0.1:8000/spotify/callback";
    const string CallbackPath = "/spotify/callback";
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(10) };

    static readonly string TokenFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Atelier", "spotify-queue.dat");
    internal static SpotifyQueueClient Current { get; } = new();

    readonly SemaphoreSlim access = new(1, 1);
    StoredConnection? connection = Load();
    string? accessToken;
    DateTimeOffset expires;
    DateTimeOffset retryAfter;

    internal bool Connected => connection is not null;
    internal string? ClientId => connection?.ClientId;

    internal async Task ConnectAsync(string clientId, CancellationToken cancellation = default)
    {
        clientId = clientId.Trim();
        if (clientId.Length != 32 || !clientId.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Indique le Client ID de ton application Spotify Developer.");

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        cancel.CancelAfter(TimeSpan.FromMinutes(3));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var redirect = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{CallbackPath}");
            string verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
            string state = Base64Url(RandomNumberGenerator.GetBytes(32));
            string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var authorize = new Uri("https://accounts.spotify.com/authorize?" + Query(
                ("client_id", clientId), ("response_type", "code"), ("redirect_uri", redirect.AbsoluteUri),
                ("code_challenge_method", "S256"), ("code_challenge", challenge), ("state", state),
                ("scope", "user-read-playback-state")));
            using var browser = Process.Start(new ProcessStartInfo(authorize.AbsoluteUri) { UseShellExecute = true });
            string code = await ReadAuthorizationAsync(listener, state, cancel.Token);
            var pair = await TokensAsync(("grant_type", "authorization_code"), ("client_id", clientId),
                ("code", code), ("redirect_uri", redirect.AbsoluteUri), ("code_verifier", verifier));

            cancellation.ThrowIfCancellationRequested();
            await access.WaitAsync();
            try
            {
                if (string.IsNullOrEmpty(pair.Refresh))
                    throw new InvalidOperationException("Spotify n’a pas donné de jeton pour mémoriser la connexion.");
                var next = new StoredConnection(clientId, pair.Refresh);
                Save(next);
                connection = next;
                SetAccessToken(pair);
                retryAfter = default;
            }
            finally { access.Release(); }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        { throw new InvalidOperationException("Le délai de connexion Spotify est dépassé."); }
        finally { listener.Stop(); }
    }

    internal async Task DisconnectAsync()
    {
        await access.WaitAsync();
        try
        {
            File.Delete(TokenFile);
            connection = null;
            accessToken = null;
            expires = retryAfter = default;
        }
        finally { access.Release(); }
    }

    internal async Task<SpotifyQueueSnapshot?> ReadAsync()
    {
        await access.WaitAsync();
        try
        {
            if (connection is null || DateTimeOffset.UtcNow < retryAfter) return null;
            if (accessToken is null || DateTimeOffset.UtcNow >= expires) await RefreshAsync();
            using var response = await GetQueueAsync();
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                await RefreshAsync();
                using var retry = await GetQueueAsync();
                return await ReadQueueResponseAsync(retry);
            }
            return await ReadQueueResponseAsync(response);
        }
        finally { access.Release(); }
    }

    async Task<SpotifyQueueSnapshot?> ReadQueueResponseAsync(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.NoContent) return null;
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var next = response.Headers.RetryAfter;
            retryAfter = next?.Date ?? DateTimeOffset.UtcNow.Add(next?.Delta ?? TimeSpan.FromSeconds(30));
            return null;
        }
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("Spotify refuse l’accès à la file. Vérifie le compte autorisé et les conditions du mode développeur.");
        response.EnsureSuccessStatusCode();
        return ParseQueue(await response.Content.ReadAsStringAsync());
    }

    async Task RefreshAsync()
    {
        var current = connection!;
        var pair = await TokensAsync(("grant_type", "refresh_token"), ("client_id", current.ClientId),
            ("refresh_token", current.RefreshToken));
        if (!string.IsNullOrWhiteSpace(pair.Refresh) && pair.Refresh != current.RefreshToken)
        {
            var next = current with { RefreshToken = pair.Refresh };
            Save(next);
            connection = next;
        }
        SetAccessToken(pair);
    }

    void SetAccessToken(TokenReply pair)
    {
        accessToken = pair.Access;
        expires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(0, pair.ExpiresIn - 45));
    }

    async Task<HttpResponseMessage> GetQueueAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.spotify.com/v1/me/player/queue");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await Http.SendAsync(request);
    }

    internal static SpotifyQueueSnapshot? ParseQueue(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("currently_playing", out var current) || current.ValueKind != JsonValueKind.Object)
            return null;
        string? title = ReadText(current, "name");
        if (string.IsNullOrWhiteSpace(title)) return null;
        string artist = "";
        if (current.TryGetProperty("artists", out var artists) && artists.ValueKind == JsonValueKind.Array)
            artist = string.Join(", ", artists.EnumerateArray().Select(entry => ReadText(entry, "name")).OfType<string>());
        var upcoming = new List<MusicQueueTrack>(5);
        if (root.TryGetProperty("queue", out var queue) && queue.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in queue.EnumerateArray())
            {
                string? name = ReadText(entry, "name");
                if (string.IsNullOrWhiteSpace(name)) continue;
                int? seconds = entry.TryGetProperty("duration_ms", out var duration) &&
                    duration.ValueKind == JsonValueKind.Number && duration.TryGetInt32(out int ms) && ms > 0
                    ? ms / 1000 : null;
                var link = entry.TryGetProperty("external_urls", out var links) ? ReadText(links, "spotify") : null;
                var address = Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
                    uri.Host == "open.spotify.com" && uri.IsDefaultPort && uri.UserInfo.Length == 0 ? uri : null;
                upcoming.Add(new MusicQueueTrack(name, seconds, address));
                if (upcoming.Count == 5) break;
            }
        }
        return new SpotifyQueueSnapshot(title, artist, upcoming.ToArray());
    }

    static string? ReadText(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static async Task<TokenReply> TokensAsync(params (string Name, string Value)[] fields)
    {
        using var form = new FormUrlEncodedContent(fields.Select(field => KeyValuePair.Create(field.Name, field.Value)));
        using var response = await Http.PostAsync("https://accounts.spotify.com/api/token", form);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Spotify n’a pas validé la connexion. Vérifie le Client ID, l’adresse de retour et le compte autorisé.");
        var result = JsonSerializer.Deserialize<TokenReply>(await response.Content.ReadAsStringAsync());
        if (result is null || string.IsNullOrWhiteSpace(result.Access))
            throw new InvalidOperationException("La réponse de connexion Spotify est incomplète.");
        return result;
    }

    static async Task<string> ReadAuthorizationAsync(TcpListener listener, string state, CancellationToken cancellation)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellation);
            using var stream = client.GetStream();
            string line = await ReadRequestLineAsync(stream, cancellation);
            var parts = line.Split(' ');
            if (parts.Length != 3 || parts[0] != "GET" || !parts[1].StartsWith(CallbackPath + "?", StringComparison.Ordinal))
            {
                await ReplyAsync(stream, 404, "Adresse inconnue.", cancellation);
                continue;
            }

            var fields = parts[1][(CallbackPath.Length + 1)..].Split('&')
                .Select(item => item.Split('=', 2)).Where(item => item.Length == 2).ToList();
            string? Find(string key) => fields.Where(field => field[0] == key)
                .Select(field => Uri.UnescapeDataString(field[1])).FirstOrDefault();
            var responseState = Find("state");
            if (!string.Equals(state, responseState, StringComparison.Ordinal))
            {
                await ReplyAsync(stream, 400, "Cette connexion ne correspond pas à Bagdget.", cancellation);
                continue;
            }
            var code = Find("code");
            bool accepted = !string.IsNullOrWhiteSpace(code);
            await ReplyAsync(stream, accepted ? 200 : 400, accepted
                ? "Autorisation reçue. Reviens dans Bagdget pour terminer la connexion."
                : "Spotify n’a pas autorisé la connexion.", cancellation);
            return accepted ? code! : throw new InvalidOperationException("La connexion Spotify a été annulée.");
        }
    }

    static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken cancellation)
    {
        byte[] bytes = new byte[4096];
        int total = 0;
        while (total < bytes.Length)
        {
            int read = await stream.ReadAsync(bytes.AsMemory(total), cancellation);
            if (read == 0) break;
            int newline = Array.IndexOf(bytes, (byte)'\n', total, read);
            if (newline >= 0) return Encoding.ASCII.GetString(bytes, 0, newline).TrimEnd('\r');
            total += read;
        }
        return "";
    }

    static Task ReplyAsync(NetworkStream stream, int status, string message, CancellationToken cancellation)
    {
        var body = Encoding.UTF8.GetBytes(message);
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\n" +
            $"Content-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        return stream.WriteAsync(new ReadOnlyMemory<byte>([.. header, .. body]), cancellation).AsTask();
    }

    static string Query(params (string Name, string Value)[] fields) =>
        string.Join("&", fields.Select(field => field.Name + "=" + Uri.EscapeDataString(field.Value)));
    static string Base64Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    static StoredConnection? Load()
    {
        try
        {
            byte[] data = UserSecret.Unprotect(File.ReadAllBytes(TokenFile));
            try { return JsonSerializer.Deserialize<StoredConnection>(data); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or CryptographicException)
        { return null; }
    }

    static void Save(StoredConnection value)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TokenFile)!);
            string staging = TokenFile + ".tmp";
            File.WriteAllBytes(staging, UserSecret.Protect(data));
            File.Move(staging, TokenFile, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    record StoredConnection(string ClientId, string RefreshToken);
    record TokenReply([property: JsonPropertyName("access_token")] string Access,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("refresh_token")] string? Refresh);
}
