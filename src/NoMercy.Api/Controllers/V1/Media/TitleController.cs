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

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Queries.Titles;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// The actions movies, tv shows and collections share: the media right check,
/// available, like, watch list, background jobs and the refresh events of a delete.
/// </summary>
public abstract class TitleController(IEventBus eventBus, ILogger logger, TitleKind kind)
    : BaseController
{
    private static readonly string[] DeleteRefreshKeys = ["libraries", "home", "continue-watching"];

    protected Task<IActionResult> ReadAsync(Func<TitleRequestContext, Task<IActionResult>> read) =>
        WithMediaReadAsync($"view {kind.Plural}", read);

    protected async Task<IActionResult> WithMediaReadAsync(
        string action,
        Func<TitleRequestContext, Task<IActionResult>> run
    )
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthorizedResponse($"You do not have permission to {action}");

        return await run(new(userId, Language(), Country()));
    }

    // A provider failure is logged and answers null: the caller falls back to local data.
    protected async Task<T?> TryProviderAsync<T>(Func<Task<T?>> lookup)
        where T : class
    {
        try
        {
            return await lookup();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "{Kind} metadata provider failed", kind.Singular);
            return null;
        }
    }

    protected Task<IActionResult> AvailableAsync(Func<Guid, Task<bool>> isAvailable) =>
        ReadAsync(async read =>
        {
            if (!await isAvailable(read.UserId))
                return NotFoundResponse(kind.NotFound);

            return Ok(
                new StatusResponseDto<AvailableResponseDto>
                {
                    Data = new() { Available = true },
                    Status = "ok",
                    Message = $"{kind.Singular} is available",
                }
            );
        });

    protected Task<IActionResult> LikeAsync(
        Func<Guid, Task<bool>> like,
        int id,
        bool liked,
        CancellationToken ct
    ) => WithMediaReadAsync($"like {kind.Plural}", async read =>
        {
            if (!await like(read.UserId))
                return UnprocessableEntityResponse(kind.NotFound);

            await eventBus.PublishAsync(
                new VideoItemLikedEvent
                {
                    UserId = read.UserId,
                    ItemId = id.ToString(),
                    ItemType = kind.ItemType,
                    Liked = liked,
                },
                ct
            );

            return OkStatus(
                "{0}",
                liked switch
                {
                    true => "liked",
                    false => "unliked",
                }
            );
        });

    protected Task<IActionResult> WatchListAsync(Func<Guid, Task<bool>> addToWatchList, bool add) =>
        WithMediaReadAsync("manage watch list", async read =>
        {
            if (!await addToWatchList(read.UserId))
                return UnprocessableEntityResponse(kind.NotFound);

            await eventBus.PublishAsync(new WatchListChangedEvent { UserId = read.UserId });

            return OkStatus(
                add switch
                {
                    true => $"{kind.Singular} added to watch list",
                    false => $"{kind.Singular} removed from watch list",
                }
            );
        });

    protected IActionResult InfoResponse(InfoResponseItemDto item, string? responseVersion) =>
        responseVersion switch
        {
            "lolomo" => Ok(ComponentResponse.From(InfoPage.Build(item))),
            _ => Ok(new InfoResponseDto { Data = item }),
        };

    protected IActionResult QueueInBackground(Action dispatch, string message, string title)
    {
        try
        {
            dispatch();
        }
        catch (Exception e)
        {
            logger.LogError(e, "{Message}", e.Message);
            return InternalServerErrorResponse(e.Message);
        }

        return OkStatus(message, title);
    }

    protected IActionResult OkStatus(string message, params object[] args) =>
        Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = message,
                Args = args,
            }
        );

    protected async Task PublishDeletedAsync(
        int id,
        IReadOnlyList<RemovedTitle> removedFromLibraries
    )
    {
        foreach (RemovedTitle removed in removedFromLibraries)
            await eventBus.PublishAsync(
                new MediaRemovedEvent
                {
                    MediaId = id,
                    MediaType = kind.ItemType,
                    Title = removed.Title,
                    LibraryId = removed.LibraryId,
                }
            );

        await eventBus.PublishAsync(
            new LibraryRefreshedEvent { QueryKey = [kind.ItemType, id.ToString()] }
        );

        foreach (string key in DeleteRefreshKeys)
            await eventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = [key] });
    }
}
