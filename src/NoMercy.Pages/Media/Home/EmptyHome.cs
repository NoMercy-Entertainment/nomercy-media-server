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

using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Media.Home;

/// <summary>What a home without titles says, and the button that leads out of it.</summary>
public static class EmptyHome
{
    private const string LibraryIcon = "library";
    private const string ScanningIcon = "scanning";

    /// <summary>Null when the home has titles to show.</summary>
    public static NMEmptyState? For(HomeContent content, bool canManageLibraries) =>
        content switch
        {
            HomeContent.NoLibraries => NoLibraries(canManageLibraries),
            HomeContent.Scanning => new NMEmptyState()
                .WithTitle("Scanning your libraries")
                .WithMessage("Content will appear as it's found. This usually takes a few minutes.")
                .WithIcon(ScanningIcon),
            HomeContent.MusicOnly => new NMEmptyState()
                .WithTitle("Your music is in Music")
                .WithMessage("This server has music libraries only. Open Music to start listening.")
                .WithIcon(LibraryIcon)
                .WithActions(OpenMusic()),
            _ => null,
        };

    private static NMEmptyState NoLibraries(bool canManageLibraries)
    {
        NMEmptyState state = new NMEmptyState().WithTitle("No libraries yet").WithIcon(LibraryIcon);

        return canManageLibraries switch
        {
            true => state
                .WithMessage("Create your first library to get started.")
                .WithActions(AddLibrary()),
            false => state.WithMessage("Ask the server owner to add a library."),
        };
    }

    private static UiAction AddLibrary() =>
        UiActions
            .Navigate("add_library", new Uri("/dashboard/libraries", UriKind.Relative))
            .WithTitle("Add library")
            .Primary();

    private static UiAction OpenMusic() =>
        UiActions
            .Navigate("open_music", new Uri("/music/start", UriKind.Relative))
            .WithTitle("Open Music")
            .Primary();
}
