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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>The live transcode sessions. The encoder admin sees every session; any other encoder manager sees their own.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Live Sessions")]
[Page("pages/dashboard/live-sessions", Title = "nav.live_sessions")]
public class LiveSessionsPageController(ILiveStreamingService streaming, ISessionManager sessions)
    : MediaPage
{
    private static readonly TableSort LastAccess = new() { Key = "last_access", Descending = true };

    private static readonly IReadOnlyList<Column<LiveSessionSnapshot>> Columns =
    [
        new("session", "dashboard.live.session", ColumnKind.Text, row => row.SessionId),
        new("state", "common.state", ColumnKind.State, row => row.State.ToString()),
        new("quality", "common.quality", ColumnKind.Text, row => row.QualityLabel),
        new("width", "common.width", ColumnKind.Number, row => Raw.Number(row.Width)),
        new("height", "dashboard.live.height", ColumnKind.Number, row => Raw.Number(row.Height)),
        new("bitrate_kbps", "dashboard.live.bitrate", ColumnKind.Number, row =>
            Raw.Number(row.BitrateKbps)
        ),
        new("position", "dashboard.live.position", ColumnKind.Duration, row =>
            Raw.Number(row.PositionSeconds)
        ),
        new("buffer", "dashboard.live.buffer_ahead", ColumnKind.Duration, row =>
            Raw.Number(row.BufferAheadSeconds)
        ),
        new("segments", "dashboard.live.segments", ColumnKind.Number, row =>
            Raw.Number(row.SegmentCount)
        ),
        new("complete", "dashboard.live.complete", ColumnKind.State, row =>
            Raw.Flag(row.IsComplete)
        ),
        new("last_access", "dashboard.live.last_access", ColumnKind.Time, row =>
            Raw.Time(row.LastAccess)
        ),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<LiveSessionSnapshot>]
    public NMDataTable? Sessions([FromBody] TableSort? sort)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.PlaybackLive))
            return null;

        string owner = ClientInfo.Account.UserId().ToString();
        bool seesEvery = ClientInfo.Account.Can(MediaPermissionKeys.EncoderAdmin);
        IEnumerable<LiveSessionSnapshot> shown = streaming
            .GetActiveSessions()
            .Where(session =>
                seesEvery
                || string.Equals(
                    sessions.GetOwnerUserId(session.SessionId),
                    owner,
                    StringComparison.OrdinalIgnoreCase
                )
            );

        return DashboardTable.Build(
            Columns,
            shown,
            row => $"session_{row.SessionId}",
            _ => null,
            sort,
            LastAccess
        );
    }
}
