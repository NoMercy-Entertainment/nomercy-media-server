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

using System.Globalization;
using ImageMagick;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using MimeMapping;
using NoMercy.Authorization;
using NoMercy.NmSystem.Images;
using NoMercy.NmSystem.Information;
using NoMercy.Providers.Helpers;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Storage;

namespace NoMercy.Api.Controllers.File;

[Route("images/{type}/{path}")]
public class ImageController(
    IStorage storage,
    IImageService imageService,
    ILogger<ImageController> logger
) : BaseController
{
    /// <summary>
    /// A miss must never be cached. The long-lived headers used to be written at
    /// the top of the request, before anything had been resolved, so a 404 was
    /// served with <c>max-age=2592000</c> — an image that simply had not been
    /// fetched yet was recorded by every browser and image loader as "this does
    /// not exist" for thirty days. Artwork for anything the server had not
    /// already cached, an episode still among it, could then never appear no
    /// matter how many times the page was reloaded.
    /// </summary>
    private IActionResult ImageMiss(string reason)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers.Remove("Expires");

        return NotFoundResponse(reason);
    }

    private void CacheForThirtyDays()
    {
        Response.Headers["Expires"] = DateTime.UtcNow.AddDays(30).ToString("R");
        Response.Headers["Cache-Control"] = "public, max-age=2592000";
    }

    private string RequestedMimeType(ImageConvertArguments request)
    {
        return ImageService.MimeType(imageService.Parse(request.Type ?? "png"));
    }

    // JPEG cache files use the short extension.
    private string RequestedExtension(ImageConvertArguments request)
    {
        MagickFormat format = imageService.Parse(request.Type ?? "png");
        return format switch
        {
            MagickFormat.Jpeg => "jpg",
            _ => format.ToString().ToLowerInvariant(),
        };
    }

    // Built from what changes the output only. The source size stands in for its content,
    // because its modified time moves every time it is served.
    private string CachedRenditionPath(
        string type,
        string path,
        ImageConvertArguments bounded,
        long sourceSize
    )
    {
        string extension = RequestedExtension(bounded);
        int? quality = ImageService.EffectiveQuality(
            imageService.Parse(extension),
            bounded.Quality
        );
        // Escaped because the file name hash reads ASCII only.
        string source =
            Uri.EscapeDataString(ImageRequestPath.SanitizeSegment(type))
            + "/"
            + Uri.EscapeDataString(ImageRequestPath.SanitizeSegment(path));
        string key = string.Create(
            CultureInfo.InvariantCulture,
            $"{source}|{bounded.Width}|{bounded.AspectRatio}|{extension}|{quality}|{sourceSize}"
        );

        return Path.Join(
            AppFiles.TempImagesPath,
            CacheController.GenerateFileName(key) + "." + extension
        );
    }

    // Public on purpose: clients load artwork through img tags and CSS
    // backgrounds, which carry no Authorization header, and the response is
    // served with Access-Control-Allow-Origin: *. AccessLogMiddleware lists
    // /images among its ignored routes, so it does not gate this either.
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Image(
        string type,
        string path,
        [FromQuery] ImageConvertArguments request
    )
    {
        try
        {
            Response.Headers.Append("Access-Control-Allow-Origin", "*");

            string folder = Path.Join(AppFiles.ImagesPath, ImageRequestPath.SanitizeSegment(type));
            if (!storage.Exists(folder))
                return ImageMiss("Image folder not found");

            string safeSegment = ImageRequestPath.SanitizeSegment(path);
            string filePath = Path.Join(folder, safeSegment);
            try
            {
                if (!storage.Exists(filePath) && type == "original")
                {
                    using MagickImage? downloadedImage = await TmdbImageClient.Download(
                        "/" + safeSegment
                    )!;
                }
            }
            catch (Exception)
            {
                //
            }

            if (!storage.Exists(filePath))
                return ImageMiss("Image not found");

            CacheForThirtyDays();
            storage.TryTouch(filePath);

            long originalFileSize = storage.Size(filePath);
            string originalMimeType = MimeUtility.GetMimeMapping(filePath);

            ImageConvertArguments bounded = request.Bounded();

            bool emptyArguments =
                bounded.Width is null && bounded.Type is null && bounded.Quality is null or 100;

            if (
                emptyArguments
                || path.Contains(".svg")
                || (
                    originalFileSize < bounded.Width
                    && originalMimeType == RequestedMimeType(bounded)
                )
            )
                return PhysicalFile(filePath, originalMimeType);

            string cachedImagePath = CachedRenditionPath(type, path, bounded, originalFileSize);
            if (storage.Exists(cachedImagePath))
            {
                storage.TryTouch(cachedImagePath);
                return PhysicalFile(cachedImagePath, RequestedMimeType(bounded));
            }

            try
            {
                (byte[] magickImage, string mimeType) = imageService.ResizeMagickNet(
                    filePath,
                    bounded.Width,
                    bounded.AspectRatio,
                    bounded.Type,
                    bounded.Quality
                );
                await storage.WriteAsync(cachedImagePath, magickImage, CancellationToken.None);

                return File(magickImage, mimeType);
            }
            catch (Exception e)
            {
                logger.LogWarning(
                    "Image conversion failed for {FilePath}: {Message}",
                    [filePath, e.Message]
                );
                return PhysicalFile(filePath, originalMimeType);
            }
        }
        catch (Exception e)
        {
            logger.LogError(e, "{Message}", e.Message);
            return ImageMiss("Image not found");
        }
    }

    // Purging a cached rendition is server maintenance, not viewing: a viewer
    // with MediaAccess could otherwise evict every cached image. (#292)
    [HttpDelete]
    [Authorize(Policy = MediaPermissionKeys.LibraryManage)]
    public IActionResult DeleteCache(
        string type,
        string path,
        [FromQuery] ImageConvertArguments request
    )
    {
        try
        {
            string filePath = Path.Join(
                AppFiles.ImagesPath,
                ImageRequestPath.SanitizeSegment(type),
                ImageRequestPath.SanitizeSegment(path)
            );
            if (!storage.Exists(filePath))
                return NotFoundResponse("Cache not found");

            string cachedImagePath = CachedRenditionPath(
                type,
                path,
                request.Bounded(),
                storage.Size(filePath)
            );
            if (storage.Exists(cachedImagePath))
            {
                storage.Delete(cachedImagePath);
                return Ok(new { status = "ok", message = "Cache deleted" });
            }

            return NotFoundResponse("Cache not found");
        }
        catch (Exception e)
        {
            logger.LogError(e, "{Message}", e.Message);
            return InternalServerErrorResponse("Image cache operation failed");
        }
    }
}
