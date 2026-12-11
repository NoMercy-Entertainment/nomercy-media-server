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

namespace NoMercy.NmSystem.Images;

/// <summary>The bounds on every resized image the server makes.</summary>
public static class ImageRenditionLimits
{
    public const int MinWidth = 1;
    public const int MaxWidth = 3840;
    public const int MaxHeight = 5760;
    public const long MaxPixels = (long)MaxWidth * MaxHeight;
    public const double MinAspectRatio = 0.25;
    public const double MaxAspectRatio = 4;
    public const int AspectRatioDecimals = 2;
    public const int MinQuality = 1;
    public const int MaxQuality = 100;
    public const int DefaultAvifQuality = 75;
    public const string FallbackType = "png";

    private static readonly HashSet<string> AllowedTypes = new(StringComparer.Ordinal)
    {
        "avif",
        "webp",
        "jpeg",
        "jpg",
        FallbackType,
    };

    public static int? ClampWidth(int? width) =>
        width switch
        {
            null => null,
            _ => Math.Clamp(width.Value, MinWidth, MaxWidth),
        };

    /// <returns>Null, which keeps the source shape, for a ratio that is not a positive number.</returns>
    public static double? ClampAspectRatio(double? aspectRatio)
    {
        if (aspectRatio is not { } ratio || !double.IsFinite(ratio) || ratio <= 0)
            return null;

        return Math.Clamp(Math.Round(ratio, AspectRatioDecimals), MinAspectRatio, MaxAspectRatio);
    }

    public static int? ClampQuality(int? quality) =>
        quality switch
        {
            null => null,
            _ => Math.Clamp(quality.Value, MinQuality, MaxQuality),
        };

    public static string? NormalizeType(string? type)
    {
        if (type is null)
            return null;

        string name = type.Trim().TrimStart('.').ToLowerInvariant();
        return AllowedTypes.Contains(name) switch
        {
            true => name,
            false => FallbackType,
        };
    }

    /// <summary>
    /// The size to render. The height limit applies to an asked ratio only; the pixel limit
    /// applies always. Both shrink the two sides together, so the shape stays.
    /// </summary>
    public static (int width, int height) FitOutput(
        int sourceWidth,
        int sourceHeight,
        int? width,
        double? aspectRatio
    )
    {
        double targetWidth = width ?? sourceWidth;
        double targetHeight = targetWidth * (aspectRatio ?? sourceHeight / (double)sourceWidth);

        if (aspectRatio is not null && targetHeight > MaxHeight)
        {
            targetWidth = targetWidth * MaxHeight / targetHeight;
            targetHeight = MaxHeight;
        }

        double pixels = targetWidth * targetHeight;
        if (pixels > MaxPixels)
        {
            double scale = Math.Sqrt(MaxPixels / pixels);
            targetWidth *= scale;
            targetHeight *= scale;
        }

        int fittedWidth = Math.Max(1, (int)targetWidth);
        int fittedHeight = (int)Math.Clamp(targetHeight, 1, MaxPixels / fittedWidth);

        return (fittedWidth, fittedHeight);
    }
}
