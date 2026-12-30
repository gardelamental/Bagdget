using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Atelier;

record YouTubeQueueSnapshot(string Service, string Current, MusicQueueTrack[] Upcoming)
{
    internal bool Matches(PlayingTrack? session) =>
        session is null || session.Source is ("YouTube Music" or "Lecture Windows") &&
        string.Equals(Current.Trim(), session.Title.Trim(), StringComparison.OrdinalIgnoreCase);
}

sealed class YouTubeQueueBridge
{
    internal const int Port = 47835;
    internal static YouTubeQueueBridge Instance { get; } = new();
    readonly object gate = new();
    TcpListener? listener;
    CancellationTokenSource? lifetime;
    YouTubeQueueSnapshot? latest;
    DateTimeOffset seen;

    internal YouTubeQueueSnapshot? Fresh
    {
        get { lock (gate) return DateTimeOffset.UtcNow - seen < TimeSpan.FromSeconds(15) ? latest : null; }
    }

    internal void Start(string? key)
    {
        if (key is null || key.Length != 32 || !key.All(Uri.IsHexDigit)) return;
        lock (gate)
        {
            if (listener is not null) return;
            var server = new TcpListener(IPAddress.Loopback, Port);
            server.Start();
            listener = server;
            lifetime = new CancellationTokenSource();
            _ = Run(server, key, lifetime.Token);
        }
    }

    internal void Stop()
    {
        lock (gate)
        {
            lifetime?.Cancel();
            listener?.Stop();
            lifetime?.Dispose();
            lifetime = null;
            listener = null;
            latest = null;
            seen = default;
        }
    }

    async Task Run(TcpListener server, string key, CancellationToken lifetimeToken)
    {
        while (!lifetimeToken.IsCancellationRequested)
        {
            try
            {
                using var client = await server.AcceptTcpClientAsync(lifetimeToken).ConfigureAwait(false);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(lifetimeToken);
                requestTimeout.CancelAfter(TimeSpan.FromSeconds(2));
                await Process(client.GetStream(), key, requestTimeout.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException or SocketException)
            {
                if (lifetimeToken.IsCancellationRequested) return;
            }
        }
    }

    async Task Process(NetworkStream stream, string key, CancellationToken cancellation)
    {
        byte[] buffer = new byte[12288];
        int total = 0, split = -1;
        while (split < 0 && total < 4096)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total, 4096 - total), cancellation).ConfigureAwait(false);
            if (read == 0) return;
            total += read;
            split = buffer.AsSpan(0, total).IndexOf("\r\n\r\n"u8);
        }
        if (split < 0) return;

        var lines = Encoding.ASCII.GetString(buffer, 0, split).Split("\r\n");
        string? Header(string name) => lines.Skip(1).FirstOrDefault(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))
            ?[(name.Length + 1)..].Trim();
        if (!string.Equals(Header("Host"), $"127.0.0.1:{Port}", StringComparison.Ordinal) ||
            Header("Transfer-Encoding") is not null) { await Reply(stream, 400, cancellation); return; }
        var auth = Header("Authorization");
        if (auth is null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(auth), Encoding.ASCII.GetBytes("Bearer " + key)))
        { await Reply(stream, 401, cancellation); return; }
        if (lines[0] == "POST /pair HTTP/1.1") { await Reply(stream, 204, cancellation); return; }
        if (lines[0] != "POST /queue HTTP/1.1") { await Reply(stream, 404, cancellation); return; }
        if (!int.TryParse(Header("Content-Length"), out int length) || length is < 2 or > 8192)
        { await Reply(stream, 400, cancellation); return; }

        int start = split + 4, end = start + length;
        while (total < end)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(total, end - total), cancellation).ConfigureAwait(false);
            if (read == 0) return;
            total += read;
        }
        var next = Parse(buffer.AsMemory(start, length));
        if (next is null) { await Reply(stream, 400, cancellation); return; }
        lock (gate)
        {
            if (cancellation.IsCancellationRequested) return;
            if (latest is null || latest.Service != next.Service || latest.Current != next.Current || !latest.Upcoming.SequenceEqual(next.Upcoming))
                latest = next;
            seen = DateTimeOffset.UtcNow;
        }
        await Reply(stream, 204, cancellation);
    }

    internal static YouTubeQueueSnapshot? Parse(ReadOnlyMemory<byte> data)
    {
        try
        {
            using var json = JsonDocument.Parse(data);
            var value = json.RootElement;
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("service", out var service) ||
                service.ValueKind != JsonValueKind.String || service.GetString() is not ("YouTube" or "YouTube Music") ||
                !value.TryGetProperty("current", out var current) || current.ValueKind != JsonValueKind.String ||
                current.GetString()?.Trim() is not { Length: > 0 and <= 240 } title ||
                !value.TryGetProperty("upcoming", out var queue) || queue.ValueKind != JsonValueKind.Array || queue.GetArrayLength() > 5)
                return null;
            var tracks = queue.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("title", out var entry) && entry.ValueKind == JsonValueKind.String &&
                entry.GetString()?.Trim() is { Length: > 0 and <= 240 } track
                ? new MusicQueueTrack(track, item.TryGetProperty("seconds", out var duration) &&
                    duration.ValueKind == JsonValueKind.Number && duration.TryGetInt32(out int seconds) && seconds is >= 0 and <= 86400
                        ? seconds : null)
                : null).ToArray();
            if (tracks.Any(track => track is null)) return null;
            return new YouTubeQueueSnapshot(service.GetString()!, title, tracks.OfType<MusicQueueTrack>().ToArray());
        }
        catch (JsonException) { return null; }
    }

    static ValueTask Reply(NetworkStream stream, int status, CancellationToken cancellation) =>
        stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 204 ? "No Content" : "Error")}\r\nContent-Length: 0\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n"), cancellation);
}
