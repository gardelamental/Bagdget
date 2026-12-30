using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Atelier;

static class ArtworkResampler
{
    // Resample in premultiplied space so transparent edges never pick up a dark fringe.
    public static BitmapSource Enlarge(BitmapSource image, int width, int height)
    {
        int sw = image.PixelWidth, sh = image.PixelHeight;
        if (width <= sw || height <= sh) return image;
        var source = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var input = new byte[sw * sh * 4];
        source.CopyPixels(input, sw * 4, 0);
        var horizontal = Weights(sw, width);
        var vertical = Weights(sh, height);
        var rows = new float[sh * width * 4];
        for (int y = 0; y < sh; y++)
        for (int x = 0; x < width; x++)
        {
            var (offsets, values) = horizontal[x];
            int target = (y * width + x) * 4;
            for (int k = 0; k < offsets.Length; k++)
            {
                int address = (y * sw + offsets[k]) * 4;
                for (int channel = 0; channel < 4; channel++)
                    rows[target + channel] += input[address + channel] * values[k];
            }
        }
        var output = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            var (offsets, values) = vertical[y];
            for (int x = 0; x < width; x++)
            {
                int target = (y * width + x) * 4;
                byte alpha = Sample(3);
                output[target + 3] = alpha;
                for (int channel = 0; channel < 3; channel++)
                    output[target + channel] = Math.Min(alpha, Sample(channel));

                byte Sample(int channel)
                {
                    float sum = 0;
                    for (int k = 0; k < offsets.Length; k++)
                        sum += rows[(offsets[k] * width + x) * 4 + channel] * values[k];
                    return (byte)Math.Clamp((int)(sum + .5f), 0, 255);
                }
            }
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, output, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    static (int[] Offsets, float[] Values)[] Weights(int source, int target)
    {
        var result = new (int[], float[])[target];
        for (int i = 0; i < target; i++)
        {
            double center = (i + .5) * source / target - .5;
            int first = (int)Math.Floor(center) - 2;
            var indices = new int[6];
            var weights = new float[6];
            float sum = 0;
            for (int j = 0; j < indices.Length; j++)
            {
                double distance = center - first - j;
                weights[j] = (float)(Sinc(distance) * Sinc(distance / 3));
                indices[j] = Math.Clamp(first + j, 0, source - 1);
                sum += weights[j];
            }
            for (int j = 0; j < weights.Length; j++) weights[j] /= sum;
            result[i] = (indices, weights);
        }
        return result;

        static double Sinc(double x) => Math.Abs(x) < 1e-8 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
    }
}
