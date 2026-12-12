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
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>What the signed-in user did and watched, for every user with media access. Always
/// only the caller's own rows, the owner's too: the owner reads everyone's on the dashboard page.</summary>
[Tags("Activity")]
[Page("pages/activity", Title = "Activity")]
public class MyActivityPageController(ActivityFeedReader feed) : MediaPage
{
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public Task<IEnumerable<NMActivityItem>> Feed() =>
        feed.Read(ClientInfo.Account.UserId(), viewerIsOwner: false, filter: null, Aborted);
}
