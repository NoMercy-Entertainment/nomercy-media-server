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
using NoMercy.Authorization;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Activity;

/// <summary>The activity feed both activity pages answer with: the rows a viewer may see, as kit items.</summary>
public sealed class ActivityFeedReader(ActivityQueries queries, ActivityLogSettings settings)
{
    // A row of a phone draws its own rule and room; the cards of a wider screen need space between them.
    private static readonly ContainerProperties RowsRoom = new()
    {
        HorizontalPadding = 0,
        VerticalPadding = 0,
        Spacing = 0,
    };

    private static readonly ContainerProperties CardsRoom = RowsRoom with { Spacing = 8 };

    private static readonly ContainerProperties GridRoom = new()
    {
        HorizontalPadding = 16,
        VerticalPadding = 16,
        Spacing = 16,
    };

    /// <summary>The newest rows the account may see: the owner every row, anyone else their own.</summary>
    public async Task<IEnumerable<NMActivityItem>> Read(
        Account account,
        ActivityFeedRequest? filter,
        CancellationToken ct
    ) => (await queries.Feed(FilterOf(account, filter), settings.FeedSize, ct)).Select(Item);

    /// <summary>One part of the feed the caller may see: the newest rows, or the ones behind a mark.</summary>
    public Task<NMContainer> Part(
        ClientInfo client,
        ActivityFeedRequest? filter,
        string? after,
        CancellationToken ct
    ) =>
        Part(
            newest: FilterOf(client.Account, filter),
            screen: client.Device.Screen,
            after: after,
            ct: ct
        );

    /// <summary>One part of what the caller did, the owner's own rows too.</summary>
    public Task<NMContainer> OwnPart(ClientInfo client, string? after, CancellationToken ct) =>
        Part(
            newest: new(client.Account.UserId(), ViewerIsOwner: false),
            screen: client.Device.Screen,
            after: after,
            ct: ct
        );

    private async Task<NMContainer> Part(
        ActivityFeedFilter newest,
        Screen screen,
        string? after,
        CancellationToken ct
    )
    {
        ActivityFeedFilter filter = ActivityCursor
            .FromMark(after)
            ?.FilterFor(newest.ViewerId, newest.ViewerIsOwner)
            ?? newest;
        List<ActivityFeedRow> rows = await queries.Feed(filter, settings.FeedSize, ct);

        return new NMContainer()
            .WithId(ListId)
            .WithLayout(LayoutOn(screen))
            .WithProperties(RoomOn(screen))
            .WithItems(rows.Select(Item))
            .WithMoreAfter(ActivityCursor.MarkAfter(rows, settings.FeedSize, filter));
    }

    private const string ListId = "activity";

    private static ContainerLayout LayoutOn(Screen screen) =>
        screen switch
        {
            Screen.Desktop => ContainerLayout.Cards,
            _ => ContainerLayout.Column,
        };

    private static ContainerProperties RoomOn(Screen screen) =>
        screen switch
        {
            Screen.Phone or Screen.Tablet => RowsRoom,
            Screen.Desktop => GridRoom,
            _ => CardsRoom,
        };

    private static ActivityFeedFilter FilterOf(Account account, ActivityFeedRequest? filter) =>
        new(
            account.UserId(),
            account.Can(MediaPermissionKeys.ServerWorkload),
            filter?.UserId,
            filter?.DeviceId,
            filter?.Category,
            filter?.ProblemsOnly is true
        );

    // The time goes out as ISO 8601 in UTC, as the log stores it; the app writes it for the viewer.
    private static NMActivityItem Item(ActivityFeedRow row)
    {
        NMActivityItem item = new NMActivityItem()
            .WithId($"activity_{row.Id}")
            .WithCategory(row.Category.ToString())
            .WithKind(row.Type)
            .WithTime(
                DateTime
                    .SpecifyKind(row.Time, DateTimeKind.Utc)
                    .ToString("O", CultureInfo.InvariantCulture)
            )
            .WithSuccess(row.Success);

        if (row.ErrorCode is not null)
            item = item.WithErrorCode(row.ErrorCode);
        if (row.UserName is not null)
            item = item.WithUserName(row.UserName);
        if (row.DeviceName is not null)
            item = item.WithDeviceName(row.DeviceName);
        if (!string.IsNullOrEmpty(row.DeviceAddress))
            item = item.WithAddress(row.DeviceAddress);
        if (row.Metadata is not null)
            item = item.WithDetails(row.Metadata);

        return item;
    }
}
