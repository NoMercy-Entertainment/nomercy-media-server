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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Media;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Home;
using NoMercy.Database.Queries.Progress;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/userData")]
public class UserDataController(
    IHomeRepository homeRepository,
    UserDataQueries userDataQueries,
    UserDataEdits userDataEdits,
    WatchHistoryQueries watchHistoryRepository,
    WatchHistoryEdits watchHistoryEdits,
    IEventBus eventBus,
    ILogger<UserDataController> logger
) : BaseController
{
    [HttpGet]
    public IActionResult Index()
    {
        // Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthenticatedResponse("You do not have permission to view user data");

        return Ok(new PlaceholderResponse { Data = [] });
    }

    [HttpGet]
    [Route("continue")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> ContinueWatching()
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthenticatedResponse("You do not have permission to view continue watching");

        string language = Language();
        string country = Country();

        HashSet<UserData> continueWatching = await homeRepository.GetContinueWatchingAsync(
            userId,
            language,
            country
        );

        return Ok(
            new CarouselResponseDto<NmCardDto>
            {
                Data = continueWatching
                    .Select(item => new NmCardDto(item, country))
                    .DistinctBy(item => item.Link),
            }
        );
    }

    [HttpDelete]
    [Route("continue")]
    public async Task<IActionResult> RemoveContinue(FavoriteRequest body)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.HistoryWrite))
            return UnauthenticatedResponse(
                "You do not have permission to remove continue watching"
            );

        if (!TryParseFavoriteIds(body, out int? intId, out Ulid? ulidId))
            return BadRequestResponse("Invalid id for the requested type");

        List<UserData> userData = await userDataQueries.GetUserDataAsync(
            userId,
            body.Type,
            intId,
            ulidId
        );

        int watchListRemoved = await userDataEdits.RemoveWatchListCardAsync(
            userId,
            body.Type,
            intId,
            ulidId
        );

        if (userData.Count == 0 && watchListRemoved == 0)
            return NotFoundResponse("Item not found");

        logger.LogInformation("{UserData}", userData);

        await userDataEdits.HideFromContinueWatchingAsync(userData);

        await eventBus.PublishAsync(new LibraryRefreshedEvent { QueryKey = ["continue-watching"] });
        await eventBus.PublishAsync(new ContinueWatchingRemovedEvent { UserId = userId });
        if (watchListRemoved > 0)
            await eventBus.PublishAsync(new WatchListChangedEvent { UserId = userId });

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Item removed" });
    }

    [HttpGet]
    [Route("watched")]
    public async Task<IActionResult> Watched([FromQuery] FavoriteRequest body)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthenticatedResponse("You do not have permission to view watched");

        if (!TryParseFavoriteIds(body, out int? intId, out Ulid? ulidId))
            return BadRequestResponse("Invalid id for the requested type");

        UserData? userData = await userDataQueries.GetUserDataSingleAsync(
            userId,
            body.Type,
            intId,
            ulidId
        );

        if (userData == null)
            return NotFoundResponse("Item not found");

        return Ok(
            new StatusResponseDto<string> { Status = "ok", Message = "Item marked as watched" }
        );
    }

    [HttpGet]
    [Route("watch-history")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> GetWatchHistory([FromQuery] FavoriteRequest body)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthenticatedResponse("You do not have permission to view watch history");

        if (!TryParseFavoriteIds(body, out int? intId, out Ulid? ulidId))
            return BadRequestResponse("Invalid id for the requested type");

        WatchStatus status = await watchHistoryRepository.GetStatusAsync(
            userId,
            body.Type,
            intId,
            ulidId
        );

        return Ok(new StatusResponseDto<WatchHistoryDto> { Data = WatchHistoryDto.From(status) });
    }

    // The Seen button: writes history only, never the resume point.
    [HttpPost]
    [Route("seen")]
    public async Task<IActionResult> MarkSeen(FavoriteRequest body)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.HistoryWrite))
            return UnauthenticatedResponse("You do not have permission to mark items as seen");

        if (!TryParseFavoriteIds(body, out int? intId, out _) || intId is null)
            return BadRequestResponse("Invalid id for the requested type");

        int? added = await watchHistoryEdits.MarkSeenAsync(userId, body.Type, intId.Value);
        if (added is null)
            return NotFoundResponse("Item not found");

        await TellSeen(userId, body, seen: true);

        WatchStatus status = await watchHistoryRepository.GetStatusAsync(
            userId,
            body.Type,
            intId,
            null
        );
        return Ok(new StatusResponseDto<WatchHistoryDto> { Data = WatchHistoryDto.From(status) });
    }

    [HttpDelete]
    [Route("seen")]
    public async Task<IActionResult> ClearSeen(FavoriteRequest body)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.HistoryWrite))
            return UnauthenticatedResponse("You do not have permission to mark items as unseen");

        if (!TryParseFavoriteIds(body, out int? intId, out Ulid? ulidId))
            return BadRequestResponse("Invalid id for the requested type");

        await watchHistoryEdits.ClearSeenAsync(userId, body.Type, intId, ulidId);
        await TellSeen(userId, body, seen: false);

        return Ok(
            new StatusResponseDto<WatchHistoryDto>
            {
                Data = WatchHistoryDto.From(new(false, 0, null)),
            }
        );
    }

    private Task TellSeen(Guid userId, FavoriteRequest body, bool seen) =>
        eventBus.PublishAsync(
            new VideoItemSeenEvent
            {
                UserId = userId,
                ItemId = body.Id,
                ItemType = body.Type,
                Seen = seen,
            }
        );

    [HttpGet]
    [Route("favorites")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Favorites(CancellationToken ct = default)
    {
        Guid userId = User.UserId();
        if (!AuthPolicy.Holds(User, MediaPermissionKeys.MediaRead))
            return UnauthenticatedResponse("You do not have permission to view favorites");

        string language = Language();
        string country = Country();

        FavoritesData favorites = await homeRepository.GetFavoritesAsync(
            userId,
            language,
            country,
            ct
        );

        List<NmCardDto> cards =
        [
            .. favorites.Movies.Select(movie => new NmCardDto(movie, country)),
            .. favorites.TvShows.Select(tv => new NmCardDto(tv, country)),
            .. favorites.Collections.Select(collection => new NmCardDto(collection, country)),
            .. favorites.Specials.Select(special => new NmCardDto(special, country)),
        ];

        return Ok(
            new CarouselResponseDto<NmCardDto>
            {
                Data = cards
                    .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                    .DistinctBy(item => item.Link),
            }
        );
    }

    /// <summary>
    /// Parses <see cref="FavoriteRequest.Id"/> as either an int (movie / tv /
    /// collection) or a Ulid (special) depending on <see cref="FavoriteRequest.Type"/>.
    /// Returns false when the id is malformed for the requested type so the
    /// caller can short-circuit with a 400 instead of throwing FormatException
    /// from inside an EF query.
    /// </summary>
    private static bool TryParseFavoriteIds(FavoriteRequest body, out int? intId, out Ulid? ulidId)
    {
        intId = null;
        ulidId = null;
        if (string.IsNullOrEmpty(body.Id))
            return false;

        switch (body.Type)
        {
            case MediaTypes.MovieMediaType:
            case MediaTypes.TvMediaType:
            case MediaTypes.CollectionMediaType:
                if (!int.TryParse(body.Id, out int parsedInt))
                    return false;
                intId = parsedInt;
                return true;
            case MediaTypes.SpecialMediaType:
                if (!Ulid.TryParse(body.Id, out Ulid parsedUlid))
                    return false;
                ulidId = parsedUlid;
                return true;
            default:
                return false;
        }
    }
}
