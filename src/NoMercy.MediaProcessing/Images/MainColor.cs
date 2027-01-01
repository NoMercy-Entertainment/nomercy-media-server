// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

namespace NoMercy.MediaProcessing.Images;

/// <summary>
/// The color a picture is made of: the hue that fills most of it, counted by how colorful each
/// pixel is. A picture without real color answers a plain gray.
/// </summary>
internal static class MainColor
{
    private const int HueBins = 36;
    private const int NearBins = 2;
    private const int BytesPerPixel = 4;
    private const byte MinAlpha = 128;
    private const double MinSaturation = 0.12;

    // Below this share of full color the picture is black and white with a camera or JPEG tint.
    private const double MinColorShare = 0.008;

    // Clients skip a color past 0.08 or 0.90 lightness as the ink or the paper of the picture.
    private const double DarkestLightness = 0.12;
    private const double LightestLightness = 0.86;

    public static (byte R, byte G, byte B) Of(ReadOnlySpan<byte> rgba)
    {
        HueBin[] bins = new HueBin[HueBins];
        int visible = 0;
        double brightness = 0;
        double color = 0;

        for (int offset = 0; offset + 3 < rgba.Length; offset += BytesPerPixel)
        {
            if (rgba[offset + 3] < MinAlpha)
                continue;

            Pixel pixel = new(
                rgba[offset] / 255.0,
                rgba[offset + 1] / 255.0,
                rgba[offset + 2] / 255.0
            );
            visible++;
            brightness += pixel.Brightness;

            if (!pixel.IsColorful)
                continue;

            color += pixel.Chroma;
            bins[pixel.Bin].Add(pixel);
        }

        if (visible == 0 || color / visible < MinColorShare)
            return Gray(brightness / Math.Max(1, visible));

        return AverageAround(bins, FullestBin(bins));
    }

    // A hue on the border of two bins counts in both, so the neighbors weigh in by their distance.
    private static int FullestBin(HueBin[] bins) =>
        Enumerable
            .Range(0, HueBins)
            .MaxBy(index =>
                Near()
                    .Sum(step =>
                        bins[Wrapped(index + step)].Weight * (NearBins + 1 - Math.Abs(step))
                    )
            );

    private static (byte R, byte G, byte B) AverageAround(HueBin[] bins, int center)
    {
        HueBin[] near = [.. Near().Select(step => bins[Wrapped(center + step)])];
        double weight = near.Sum(bin => bin.Weight);

        return Visible(
            near.Sum(bin => bin.R) / weight,
            near.Sum(bin => bin.G) / weight,
            near.Sum(bin => bin.B) / weight
        );
    }

    private static IEnumerable<int> Near() => Enumerable.Range(-NearBins, 2 * NearBins + 1);

    private static int Wrapped(int index) => (index + HueBins) % HueBins;

    private static (byte R, byte G, byte B) Gray(double level)
    {
        double shown = Math.Clamp(level, DarkestLightness, LightestLightness);
        return (ToByte(shown), ToByte(shown), ToByte(shown));
    }

    // Scaling every channel alike keeps the hue.
    private static (byte R, byte G, byte B) Visible(double r, double g, double b)
    {
        double lightness = (Math.Max(r, Math.Max(g, b)) + Math.Min(r, Math.Min(g, b))) / 2;
        double factor = Math.Clamp(lightness, DarkestLightness, LightestLightness) / lightness;
        return (ToByte(r * factor), ToByte(g * factor), ToByte(b * factor));
    }

    private static byte ToByte(double share) => (byte)Math.Round(Math.Clamp(share, 0, 1) * 255);

    private readonly record struct Pixel(double R, double G, double B)
    {
        private double Highest => Math.Max(R, Math.Max(G, B));

        public double Chroma => Highest - Math.Min(R, Math.Min(G, B));

        public double Brightness => 0.2126 * R + 0.7152 * G + 0.0722 * B;

        public bool IsColorful => Chroma > 0 && Chroma >= MinSaturation * Highest;

        public int Bin => (int)(Sixth() / 6 * HueBins) % HueBins;

        private double Sixth()
        {
            if (R >= G && R >= B)
                return (G - B) / Chroma + 6;
            if (G >= B)
                return (B - R) / Chroma + 2;

            return (R - G) / Chroma + 4;
        }
    }

    private struct HueBin
    {
        public double Weight { get; private set; }
        public double R { get; private set; }
        public double G { get; private set; }
        public double B { get; private set; }

        public void Add(Pixel pixel)
        {
            Weight += pixel.Chroma;
            R += pixel.R * pixel.Chroma;
            G += pixel.G * pixel.Chroma;
            B += pixel.B * pixel.Chroma;
        }
    }
}
