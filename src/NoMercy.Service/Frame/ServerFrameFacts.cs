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

using Microsoft.EntityFrameworkCore;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Encoder.Composition;
using NoMercy.NmSystem.Domain;
using NoMercy.OpticalMedia.Drives;
using NoMercy.Pages.Frame;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Service.Frame;

/// <summary>Reads the frame facts from the user cache, the database, the drives, the encoder and the plugins.</summary>
public sealed class ServerFrameFacts(
    IUserCache users,
    IDbContextFactory<MediaContext> contexts,
    IDriveMonitor drives,
    EncoderOptions encoder,
    IPluginManager plugins,
    ILogger<ServerFrameFacts> logger
) : IFrameFacts
{
    private static readonly string[] PluginSections =
    [
        PluginKind.Library,
        PluginKind.Video,
        PluginKind.Music,
        PluginUiSection.Dashboard,
        PluginUiSection.Settings,
    ];

    public async Task<FrameFacts> ReadAsync(Guid userId, string language, CancellationToken ct)
    {
        User? user = users.GetUser(userId);
        FrameViewer viewer = ViewerOf(user);

        await using MediaContext context = await contexts.CreateDbContextAsync(ct);

        List<FrameLibrary> libraries = await context
            .Libraries.AsNoTracking()
            .Where(library => library.LibraryUsers.Any(grant => grant.UserId == userId))
            .Where(library => library.Type != MediaTypes.InboxMediaType)
            .Select(library => new FrameLibrary(
                library.Id.ToString(),
                library.Title,
                library.Type,
                library.Order ?? 0
            ))
            .ToListAsync(ct);

        bool hasAnime =
            await context.AnimeThemeTv.AnyAsync(ct) || await context.AnimeThemeMovie.AnyAsync(ct);

        return new(
            viewer,
            user?.OpticalAccess == true,
            libraries,
            hasAnime,
            drives.GetDrives().Any(drive => drive.HasDisc),
            encoder.IsDistributedEncodingEnabled,
            await PluginEntriesAsync(viewer, language, ct)
        );
    }

    private static FrameViewer ViewerOf(User? user)
    {
        if (user is null)
            return FrameViewer.Guest;

        if (user.Owner)
            return FrameViewer.Owner;

        if (user.Manage)
            return FrameViewer.Manager;

        return FrameViewer.User;
    }

    private async Task<List<FramePluginEntry>> PluginEntriesAsync(
        FrameViewer viewer,
        string language,
        CancellationToken ct
    )
    {
        List<FramePluginEntry> entries = [];

        foreach (PluginInfo info in plugins.GetInstalledPlugins())
        {
            if (plugins.GetPluginInstance(info.Id) is not IUiPlugin plugin)
                continue;

            List<PluginNavEntry> own =
            [
                .. plugin
                    .NavEntries.Where(entry => PluginSections.Contains(entry.Section))
                    .Where(entry =>
                        viewer == FrameViewer.Owner || entry.Access != PluginRouteAccess.Owner
                    ),
            ];

            if (own.Count == 0)
                continue;

            Dictionary<string, string> words = await WordsOfAsync(info, language, ct);
            entries.AddRange(own.Select(entry => EntryOf(info, entry, words)));
        }

        return entries;
    }

    private static FramePluginEntry EntryOf(
        PluginInfo info,
        PluginNavEntry entry,
        Dictionary<string, string> words
    )
    {
        string route = PluginRoutes.PrefixFor(entry.Section, info.Id).TrimEnd('/');
        if (entry.Route != "/")
            route += entry.Route;

        string label = words.GetValueOrDefault(entry.Label, entry.Label);
        return new(
            $"plugin-{info.Id}-{entry.Route.Trim('/')}".TrimEnd('-'),
            entry.Section,
            label,
            entry.Icon ?? "jigsawPiece",
            route
        );
    }

    // One plugin's unreadable word bundle costs that plugin its translations, never the whole frame.
    private async Task<Dictionary<string, string>> WordsOfAsync(
        PluginInfo info,
        string language,
        CancellationToken ct
    )
    {
        try
        {
            return await plugins.ReadTranslationsAsync(info.Id, language, ct) ?? [];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                "Plugin {Plugin} frame labels stay untranslated: {Reason}",
                info.Name,
                exception.Message
            );
            return [];
        }
    }
}
