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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Media;

/// <summary>
/// The base of every Rune page that shows media: version 1 of the API, for a signed-in user
/// with media access. A page writes its [Page] route and its slots, nothing else.
/// </summary>
[ApiVersion(1.0)]
[Authorize]
[Authorize(Policy = MediaPermissionKeys.MediaRead)]
public abstract class MediaPage : PageController
{
    /// <summary>The order of a slot that stands above the others, also those of a base class.</summary>
    protected const int AbovePageSlots = -1;

    /// <summary>The random order this request asks for.</summary>
    protected RowOrder RowOrder =>
        new(ClientInfo.Account.UserId(), Request.Headers[RowOrder.Header]);

    /// <summary>The words in the language of this viewer.</summary>
    protected ViewerTexts Texts =>
        new(HttpContext.RequestServices.GetRequiredService<IPageTexts>(), ClientInfo.Language);

    /// <summary>The page is called after the thing it is about; the browser tab reads it.</summary>
    protected void NameAfter(string? name)
    {
        if (!string.IsNullOrEmpty(name))
            OwnTitle = Words.Verbatim(name);
    }

    /// <summary>The icon name that makes an empty state draw no figure.</summary>
    public const string NoIcon = "none";

    /// <summary>True on the screens today's phone app draws: a phone and a tablet.</summary>
    protected bool IsHandScreen => ClientInfo.Device.Screen is Screen.Phone or Screen.Tablet;

    /// <summary>Today a phone and a tablet write an empty page as one line, with no figure.</summary>
    protected static NMEmptyState TitleOnly(Text title) =>
        new NMEmptyState().WithTitle(title).WithIcon(NoIcon);

    /// <summary>The pills above a library page on a phone and a tablet: the frame's library section.</summary>
    protected async Task<NMSectionTabs> LibraryTabs(IFrameFacts frame, string active)
    {
        FrameFacts facts = await frame.ReadAsync(
            ClientInfo.Account.UserId(),
            ClientInfo.Language,
            Aborted
        );
        List<TabItem> tabs =
        [
            .. AppFrame
                .LibraryEntries(facts)
                .Select(entry => new TabItem
                {
                    Label = entry.Title,
                    Link = entry.Route,
                    Icon = entry.Icon,
                }),
        ];

        return new NMSectionTabs()
            .WithItems(tabs)
            .WithActive(active)
            .WithAriaLabel("nav.libraries");
    }

    /// <summary>The title line of a page.</summary>
    protected static NMPageTitle TitleOf(Text words) => new NMPageTitle().WithTitle(words);
}
