using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace Atelier;

static class CoverArtwork
{
    const int MaxDimension = 1200;

    internal static BitmapSource? Decode(Stream source)
    {
        if (source.Length == 0) return null;
        source.Position = 0;
        var original = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
        int width = original.PixelWidth, height = original.PixelHeight;
        source.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        if (Math.Max(width, height) > MaxDimension)
        {
            if (width >= height) image.DecodePixelWidth = MaxDimension;
            else image.DecodePixelHeight = MaxDimension;
        }
        image.StreamSource = source;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
