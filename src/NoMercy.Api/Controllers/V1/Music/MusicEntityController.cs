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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.DTOs.Music;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Music;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.PaletteJobs;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Music;

/// <summary>
/// The actions albums, artists and playlists share: the music read check, the
/// letter pages, like, update answers, cover saves and the refresh events.
/// </summary>
public abstract class MusicEntityController(
    ILogger logger,
    IMusicRepository musicRepository,
    IEventBus eventBus,
    IJobDispatcher jobDispatcher,
    IMusicCoverStore coverStore
) : BaseController
{
    protected const string MultipartForm = "multipart/form-data";

    private const string LolomoVersion = "lolomo";
    private const string NoChangesMessage = "No changes made";

    protected ILogger Logger => logger;

    protected IMusicRepository MusicRepository => musicRepository;

    protected IEventBus EventBus => eventBus;

    protected IJobDispatcher JobDispatcher => jobDispatcher;

    protected async Task<IActionResult> WithMusicReadAsync(
        string action,
        Func<Guid, Task<IActionResult>> run
    )
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MusicRead))
            return UnauthorizedResponse($"You do not have permission to {action}");

        return await run(userId);
    }

    protected static bool IsAllLettersRequest(string letter, string? version) =>
        version == LolomoVersion && letter is "_" or "all";

    protected IActionResult AllLettersResponse<T>(
        string title,
        IEnumerable<T> cards,
        Func<T, string> nameOf,
        Func<T, ComponentEnvelope> toCard
    )
    {
        List<ComponentEnvelope> carousels = cards
            .GroupBy(card => AlphaBucket.LetterFor(nameOf(card)))
            .OrderBy(bucket =>
                bucket.Key switch
                {
                    "#" => "zz",
                    _ => bucket.Key,
                }
            )
            .Select(bucket =>
                CarouselOf(
                    $"{title.ToLowerInvariant()}-{bucket.Key.ToLowerInvariant()}",
                    $"{title}: {bucket.Key}",
                    bucket.Select(toCard)
                )
            )
            .ToList();

        return Ok(
            ComponentResponse.From(LolomoPage($"{title.ToLowerInvariant()}-carousels", carousels))
        );
    }

    protected IActionResult LetterResponse<T>(
        string title,
        string letter,
        string? version,
        IEnumerable<T> cards,
        Func<T, ComponentEnvelope> toCard
    )
    {
        string id = $"{title.ToLowerInvariant()}-{letter}";
        string heading = $"{title}: {DisplayLetter(letter)}";
        IEnumerable<ComponentEnvelope> items = cards.Select(toCard);

        if (version == LolomoVersion)
            return Ok(ComponentResponse.From(LolomoPage(id, [CarouselOf(id, heading, items)])));

        ComponentEnvelope grid = Component
            .Grid()
            .WithId(id)
            .WithTitle(heading.Localize())
            .WithItems(items);

        return Ok(ComponentResponse.From(grid));
    }

    private static string DisplayLetter(string letter) =>
        letter switch
        {
            "_" => "#",
            _ => letter.ToUpperInvariant(),
        };

    private static ComponentEnvelope CarouselOf(
        string id,
        string heading,
        IEnumerable<ComponentEnvelope> items
    ) => Component.Carousel().WithId(id).WithTitle(heading.Localize()).WithItems(items);

    protected void QueueMissingColorPalette(string itemType, Guid id, string? colorPalette)
    {
        if (string.IsNullOrEmpty(colorPalette) || colorPalette == "{}")
            JobDispatcher.QueueColorPaletteInBackground(itemType, id.ToString());
    }

    protected async Task<IActionResult> PublishLikedAsync(
        Guid userId,
        string itemType,
        Guid id,
        string name,
        bool liked
    )
    {
        await PublishRefreshAsync("music", itemType, id);

        await EventBus.PublishAsync(
            new MusicItemLikedEvent
            {
                UserId = userId,
                ItemId = id,
                ItemType = itemType,
                Liked = liked,
            }
        );

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = "{0} {1}",
                Args = new object[]
                {
                    name,
                    liked switch
                    {
                        true => "liked",
                        false => "unliked",
                    },
                },
            }
        );
    }

    protected Task PublishRefreshAsync(params object?[] queryKey) =>
        EventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = queryKey });

    protected async Task<IActionResult> UpdatedAsync(
        int changed,
        string updatedMessage,
        params object?[] queryKey
    )
    {
        await PublishRefreshAsync(queryKey);

        return Ok(
            new StatusResponseDto<string>
            {
                Data = (
                    (changed > 0) switch
                    {
                        true => updatedMessage,
                        false => NoChangesMessage,
                    }
                ).Localize(),
                Status = "ok",
            }
        );
    }

    protected async Task<(SavedMusicCover Saved, IActionResult? Refusal)> ResolveCoverAsync(
        string slug,
        string? requestCover,
        SavedMusicCover current
    )
    {
        if (requestCover is null)
            return (current, null);

        (SavedMusicCover? saved, IActionResult? refusal) = await SaveRequestCoverAsync(
            slug,
            requestCover
        );

        return (saved ?? current, refusal);
    }

    protected async Task<(SavedMusicCover? Saved, IActionResult? Refusal)> SaveRequestCoverAsync(
        string slug,
        string dataUri
    )
    {
        byte[]? binData = ImageDataUri.Decode(dataUri, out string? coverError);
        if (binData is null)
            return (null, BadRequestResponse(coverError!));

        return (await coverStore.SaveAsync(slug, new MemoryStream(binData)), null);
    }

    protected async Task<bool> SaveLibraryCopyAsync(
        IFormFile image,
        Folder libraryFolder,
        string hostFolder,
        string fileName
    )
    {
        await using Stream libraryCopy = image.OpenReadStream();
        return await coverStore.SaveToLibraryAsync(
            libraryFolder,
            hostFolder,
            fileName,
            libraryCopy
        );
    }

    protected async Task<SavedMusicCover> SaveServedCopyAsync(IFormFile image, string slug)
    {
        await using Stream servedCopy = image.OpenReadStream();
        return await coverStore.SaveAsync(slug, servedCopy);
    }

    protected IActionResult CoverUpdatedResponse(
        string message,
        string url,
        ColorPalette? colorPalette
    ) =>
        Ok(
            new StatusResponseDto<ImageUploadResponseDto>
            {
                Status = "ok",
                Message = message,
                Data = new() { Url = new(url, UriKind.Relative), ColorPalette = colorPalette },
            }
        );
}
