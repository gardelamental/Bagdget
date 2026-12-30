using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media.Animation;

namespace Atelier;

sealed record AnimatedPointerStep(PointerArtwork Frame, uint FrameIndex, uint Jiffies);

sealed record AnimatedPointer(string Path, AnimatedPointerStep[] Steps, byte[] Source)
{
    internal const int MinSpeed = 50, MaxSpeed = 200, DefaultSpeed = 100;
    const uint Riff = 0x46464952, Acon = 0x4e4f4341, Header = 0x68696e61, Rate = 0x65746172,
        Sequence = 0x20716573, List = 0x5453494c, FrameList = 0x6d617266, Icon = 0x6e6f6369;
    const uint WithImages = 1, WithSequence = 2;
    const int MaxFrames = 256, MaxSteps = 2048;

    internal static AnimatedPointer Decode(byte[] file, string path)
    {
        if (file.Length < 12 || Read(file, 0) != Riff || Read(file, 8) != Acon) throw Invalid();
        uint length = Read(file, 4);
        if (length < 4 || length > file.Length - 8) throw Invalid();
        ReadOnlyMemory<byte> header = default, rates = default, sequence = default;
        var frames = new List<ReadOnlyMemory<byte>>();
        foreach (var (kind, data) in Chunks(file.AsMemory(12, (int)length - 4)))
        {
            switch (kind)
            {
                case Header:
                    if (!header.IsEmpty || data.Length != 36 || Read(data.Span, 0) != 36) throw Invalid();
                    header = data;
                    break;
                case Rate: rates = data; break;
                case Sequence: sequence = data; break;
                case List when data.Length >= 4 && Read(data.Span, 0) == FrameList:
                    foreach (var (frameKind, frameData) in Chunks(data[4..]))
                    {
                        if (frameKind != Icon) continue;
                        if (frames.Count >= MaxFrames) throw Invalid();
                        frames.Add(frameData);
                    }
                    break;
            }
        }
        if (header.IsEmpty) throw Invalid();
        uint frameCount = Read(header.Span, 4), steps = Read(header.Span, 8);
        uint defaultDelay = Math.Max(1, Read(header.Span, 28)), flags = Read(header.Span, 32);
        bool ordered = (flags & WithSequence) != 0;
        if ((flags & WithImages) == 0 || frameCount != frames.Count || frameCount < 1 ||
            steps is 0 or > MaxSteps || (ordered ? sequence.Length != steps * 4 : steps != frameCount) ||
            (!rates.IsEmpty && rates.Length != steps * 4))
            throw Invalid();

        var artwork = frames.Select(frame =>
        {
            var (bitmap, tip) = PointerLibrary.DecodeCursor(frame.Span, allowIcon: true);
            return PointerLibrary.ToArtwork(bitmap, tip);
        }).ToArray();
        var result = new AnimatedPointerStep[(int)steps];
        for (int step = 0; step < result.Length; step++)
        {
            uint frame = ordered ? Read(sequence.Span, step * 4) : (uint)step;
            uint delay = rates.IsEmpty ? defaultDelay : Read(rates.Span, step * 4);
            if (frame >= frameCount) throw Invalid();
            result[step] = new(artwork[frame], frame, delay == 0 ? defaultDelay : delay);
        }
        return new(path, result, file);
    }

    internal static int LimitSpeed(int percent) => Math.Clamp(percent, MinSpeed, MaxSpeed);

    uint[] PlaybackRates(int speed)
    {
        speed = LimitSpeed(speed);
        var rates = new uint[Steps.Length];
        double targetEnd = 0;
        long previousEnd = 0;
        for (int step = 0; step < Steps.Length; step++)
        {
            double exact = Steps[step].Jiffies * 100.0 / speed;
            // Round cumulative times to retain the overall cadence when a frame needs a fractional jiffy.
            targetEnd += Math.Clamp(exact, 1, uint.MaxValue);
            long end = (long)Math.Round(targetEnd, MidpointRounding.AwayFromZero);
            rates[step] = (uint)(end - previousEnd);
            previousEnd = end;
        }
        return rates;
    }

    internal ObjectAnimationUsingKeyFrames PreviewTimeline(int speed = DefaultSpeed)
    {
        var timeline = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var images = new Dictionary<PointerArtwork, System.Windows.Media.ImageSource>();
        var rates = PlaybackRates(speed);
        long elapsed = 0;
        for (int index = 0; index < Steps.Length; index++)
        {
            var step = Steps[index];
            if (!images.TryGetValue(step.Frame, out var image))
                images[step.Frame] = image = step.Frame.Preview();
            timeline.KeyFrames.Add(new DiscreteObjectKeyFrame(image, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(elapsed / 60.0))));
            elapsed += rates[index];
        }
        timeline.Duration = TimeSpan.FromSeconds(elapsed / 60.0);
        timeline.Freeze();
        return timeline;
    }

    internal void WriteRetimed(Stream stream, int speed)
    {
        var chunks = Chunks(Source.AsMemory(12, (int)Read(Source, 4) - 4));
        var header = chunks.First(chunk => chunk.Kind == Header).Data.ToArray();
        var rates = PlaybackRates(speed);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), rates[0]);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(32), Read(header, 32) | WithSequence);
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Riff);
        writer.Write(0u);
        writer.Write(Acon);
        WriteChunk(Header, header);
        writer.Write(Rate);
        writer.Write(rates.Length * sizeof(uint));
        foreach (uint delay in rates) writer.Write(delay);
        writer.Write(Sequence);
        writer.Write(Steps.Length * sizeof(uint));
        foreach (var step in Steps) writer.Write(step.FrameIndex);
        foreach (var (kind, data) in chunks)
            if (kind is not (Header or Rate or Sequence)) WriteChunk(kind, data.Span);
        var end = stream.Position;
        stream.Position = 4;
        writer.Write((uint)(end - 8));
        stream.Position = end;

        void WriteChunk(uint kind, ReadOnlySpan<byte> payload)
        {
            writer.Write(kind);
            writer.Write(payload.Length);
            writer.Write(payload);
            if ((payload.Length & 1) != 0) writer.Write((byte)0);
        }
    }

    static IEnumerable<(uint Kind, ReadOnlyMemory<byte> Data)> Chunks(ReadOnlyMemory<byte> chunk)
    {
        int position = 0;
        while (position < chunk.Length)
        {
            if (chunk.Length - position < 8) throw Invalid();
            uint kind = Read(chunk.Span, position), length = Read(chunk.Span, position + 4);
            position += 8;
            if (length + (length & 1L) > chunk.Length - position) throw Invalid();
            yield return (kind, chunk.Slice(position, (int)length));
            position += (int)length + ((int)length & 1);
        }
    }

    static uint Read(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    static InvalidDataException Invalid() => new("Ce fichier ANI ne contient pas une animation de curseur Windows valide.");
}
