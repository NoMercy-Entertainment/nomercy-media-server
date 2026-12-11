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

using NoMercy.NmSystem.Images;
using NoMercy.Problems;
using NoMercy.Storage;

namespace NoMercy.Pages.Pictures;

public sealed record Picture(byte[] Data, string MimeType);

/// <summary>Gives a stored picture at a width of its screen class: resized once, then served from the cache.</summary>
public sealed class PictureRenditions(
    IStorage storage,
    IImageService images,
    PictureOptions options
)
{
    private static readonly char[] Separators = ['/', '\\', ':', '\0'];

    public async Task<Picture> For(
        string screen,
        int width,
        string type,
        string name,
        CancellationToken ct
    )
    {
        int size = Snap(screen, width);

        // Checked before any storage call: a type or name is one folder entry, never a path out of the source folder.
        if (!IsPlainSegment(type) || !IsPlainSegment(name))
            throw new ServerError(ProblemCatalogue.Picture.NotFound);

        string source = Path.Join(options.SourceRoot, type, name);
        if (!storage.Exists(source))
            throw new ServerError(ProblemCatalogue.Picture.NotFound);

        string mimeType = $"image/{options.Format}";
        string cached = Path.Join(
            options.CacheRoot,
            $"{type}-{size}-{Path.GetFileNameWithoutExtension(name)}.{options.Format}"
        );
        if (storage.Exists(cached))
            return new(await storage.ReadAsync(cached, ct), mimeType);

        (byte[] data, string resizedType) = images.ResizeMagickNet(
            source,
            size,
            null,
            options.Format,
            null
        );
        await storage.WriteAsync(cached, data, ct);

        return new(data, resizedType);
    }

    private int Snap(string screen, int width)
    {
        if (!options.Widths.TryGetValue(screen, out int[]? sizes) || sizes.Length == 0)
            throw new ServerError(
                ProblemCatalogue.Picture.ScreenUnknown,
                context: new Dictionary<string, string> { ["screen"] = screen }
            );

        return sizes.Where(size => size >= width).DefaultIfEmpty(sizes.Max()).Min();
    }

    private static bool IsPlainSegment(string segment) =>
        segment.Trim('.').Length > 0 && segment.IndexOfAny(Separators) < 0;
}
