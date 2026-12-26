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

using NoMercy.Api.Plugins;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.NmSystem.Status;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Provenance;

namespace NoMercy.Service.Workers;

/// <summary>What was already announced, kept in the platform configuration file.</summary>
public class UpdateAnnouncementRecord
{
    /// <summary>Plugin id to the newest version the owner was told about.</summary>
    public Dictionary<string, string> Plugins { get; init; } = [];

    public string? Server { get; set; }
}

public sealed class UpdateAnnouncer(
    IEventBus eventBus,
    IUserCache userCache,
    IPluginManager pluginManager,
    IPluginRepository repository,
    IPluginPlatformConfiguration configuration,
    IUpdateStatus updateStatus,
    IPluginInstallSourceStore installSources
) : IUpdateAnnouncer
{
    // The start refresh, the periodic check and a manual refresh can overlap.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public async Task AnnounceAsync(CancellationToken ct)
    {
        User? owner = userCache.Users.FirstOrDefault(u => u.Owner);
        if (owner is null)
            return;

        await _oneAtATime.WaitAsync(ct);
        try
        {
            await AnnouncePluginsAsync(owner, ct);
            await AnnounceServerAsync(owner, ct);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private async Task AnnouncePluginsAsync(User owner, CancellationToken ct)
    {
        IReadOnlyList<PluginInfo> installed = pluginManager.GetInstalledPlugins();
        UpdateAnnouncementRecord record = configuration.GetConfiguration<UpdateAnnouncementRecord>()
            ?? new();

        foreach (PluginRepositoryEntry entry in repository.GetAvailablePlugins())
        {
            PluginInfo? plugin = installed.FirstOrDefault(p => p.Id == entry.Id);
            if (plugin is null)
                continue;

            PluginOffer offer = PluginOffer.Of(
                entry,
                installSources.ChannelOf(entry.Id),
                plugin.VersionLabel
            );
            if (offer is not { UpdateAvailable: true, Newest.Version: { } newest })
                continue;

            string key = entry.Id.ToString();
            if (
                record.Plugins.TryGetValue(key, out string? told)
                && !PluginVersionRules.IsNewer(newest, told)
            )
                continue;

            await eventBus.PublishAsync(
                new UserNotifiedEvent
                {
                    Title = "Plugin update available",
                    Message = $"{plugin.Name} {newest} is available. Review it in the dashboard.",
                    TitleKey = "notifications.plugin_update.title",
                    MessageKey = "notifications.plugin_update.message",
                    Args = [plugin.Name, newest],
                    Type = "info",
                    UserId = owner.Id,
                    Route = "/dashboard/plugins",
                },
                ct
            );

            configuration.Update<UpdateAnnouncementRecord>(r =>
            {
                r.Plugins[key] = newest;
                return true;
            });
            record.Plugins[key] = newest;
        }
    }

    private async Task AnnounceServerAsync(User owner, CancellationToken ct)
    {
        string? latest = updateStatus.LatestVersion;
        if (!updateStatus.UpdateAvailable || string.IsNullOrWhiteSpace(latest))
            return;

        string? told = configuration.GetConfiguration<UpdateAnnouncementRecord>()?.Server;
        if (told is not null && !PluginVersionRules.IsNewer(latest, told))
            return;

        await eventBus.PublishAsync(
            new UserNotifiedEvent
            {
                Title = "Server update available",
                Message = $"NoMercy MediaServer {latest} is available.",
                TitleKey = "notifications.server_update.title",
                MessageKey = "notifications.server_update.message",
                Args = [latest],
                Type = "info",
                UserId = owner.Id,
                Route = "/dashboard/system",
            },
            ct
        );

        configuration.Update<UpdateAnnouncementRecord>(r =>
        {
            r.Server = latest;
            return true;
        });
    }
}
