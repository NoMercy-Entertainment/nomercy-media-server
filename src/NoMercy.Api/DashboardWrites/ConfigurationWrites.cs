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

using Microsoft.Extensions.Logging;
using NoMercy.Database.Activity;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Settings;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Dashboard.Actions;
using NoMercyQueue;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The server settings writes the dashboard runs; the old configuration route calls them and keeps its words.</summary>
public sealed class ConfigurationWrites(
    ServerConfigurationEdits serverConfiguration,
    ServerNameSetting serverName,
    QueueRunner queueRunner,
    IActivityLogger activityLogger,
    RuntimeServerSettings runtimeSettings,
    ILogger<ConfigurationWrites> logger
) : IConfigurationWrites
{
    private const int HighestPort = 65535;

    private sealed record Session(
        Guid UserId,
        List<(string Key, object? Old, object? New)> Changes
    );

    public async Task<ServerSettings> Read(CancellationToken ct) =>
        new()
        {
            Name = await serverName.Read(ct),
            InternalPort = runtimeSettings.InternalServerPort,
            ExternalPort = runtimeSettings.ExternalServerPort,
            Swagger = runtimeSettings.Swagger,
            AllowAdultContent = runtimeSettings.ShowAdultContent,
            UseSynthesizedDns = runtimeSettings.UseSynthesizedDns,
            UpdateChannel = runtimeSettings.UpdateChannel.ToString().ToLowerInvariant(),
            MusicWorkers = runtimeSettings.MusicWorkers.Value,
            FileWorkers = runtimeSettings.FileWorkers.Value,
            ImageWorkers = runtimeSettings.ImageWorkers.Value,
            CronWorkers = runtimeSettings.CronWorkers.Value,
            EncoderWorkers = runtimeSettings.EncoderWorkers.Value,
            ExtrasWorkers = runtimeSettings.ExtrasWorkers.Value,
            ImportWorkers = runtimeSettings.ImportWorkers.Value,
            LibraryWorkers = runtimeSettings.LibraryWorkers.Value,
        };

    public async Task<WriteResult<bool>> Save(
        Guid userId,
        ServerSettings settings,
        CancellationToken ct
    )
    {
        if (Invalid(settings) is { } message)
            return WriteResult<bool>.Refused(WriteStatus.BadRequest, message);

        Session session = new(userId, []);
        bool restartRequired = await UpdatePorts(settings, session);
        try
        {
            await UpdateWorkerCounts(settings, session);
        }
        catch (InvalidOperationException exception)
        {
            return WriteResult<bool>.Refused(WriteStatus.BadRequest, exception.Message);
        }

        await UpdateServerOptions(settings, session);
        await LogChanges(session);
        return WriteResult<bool>.Done(
            restartRequired,
            restartRequired switch
            {
                true =>
                    "Configuration updated successfully. Restart required for the port change to take effect.",
                false => "Configuration updated successfully",
            }
        );
    }

    private static string? Invalid(ServerSettings settings)
    {
        int?[] workers =
        [
            settings.LibraryWorkers,
            settings.ImportWorkers,
            settings.ExtrasWorkers,
            settings.EncoderWorkers,
            settings.CronWorkers,
            settings.ImageWorkers,
            settings.FileWorkers,
            settings.MusicWorkers,
        ];

        return (workers.Any(count => count is < 0), settings) switch
        {
            (true, _) => "Worker counts must be zero or greater",
            (_, { InternalPort: < 0 or > HighestPort }) =>
                "internal_port must be between 1 and 65535 (0 leaves it unchanged)",
            (_, { ExternalPort: < 0 or > HighestPort }) =>
                "external_port must be between 1 and 65535 (0 leaves it unchanged)",
            (_, { UpdateChannel: { } channel })
                when !ReleaseChannelSelector.TryParse(channel, out _) =>
                "update_channel must be stable, beta or nightly",
            _ => null,
        };
    }

    private async Task Persist(
        string key,
        string stored,
        object? oldValue,
        object? newValue,
        Session session
    )
    {
        await serverConfiguration.SetValueAsync(key, stored, session.UserId);
        session.Changes.Add((key, oldValue, newValue));
    }

    /// <returns>True when a port changed, which only takes effect after a restart.</returns>
    private async Task<bool> UpdatePorts(ServerSettings settings, Session session)
    {
        bool internalChanged = false;
        bool externalChanged = false;

        if (settings.InternalPort is > 0 and int internalPort)
        {
            int old = runtimeSettings.InternalServerPort;
            internalChanged = old != internalPort;
            runtimeSettings.InternalServerPort = internalPort;
            await Persist("internalPort", internalPort.ToString(), old, internalPort, session);
        }

        if (settings.ExternalPort is > 0 and int externalPort)
        {
            int old = runtimeSettings.ExternalServerPort;
            externalChanged = old != externalPort;
            runtimeSettings.ExternalServerPort = externalPort;
            await Persist("externalPort", externalPort.ToString(), old, externalPort, session);
        }

        return internalChanged || externalChanged;
    }

    private async Task UpdateWorkerCounts(ServerSettings settings, Session session)
    {
        await UpdatePipelineWorkerCounts(settings, session);
        await UpdateBackgroundWorkerCounts(settings, session);
    }

    private async Task UpdatePipelineWorkerCounts(ServerSettings settings, Session session)
    {
        runtimeSettings.LibraryWorkers = await Count(
            runtimeSettings.LibraryWorkers,
            settings.LibraryWorkers,
            session
        );
        runtimeSettings.ImportWorkers = await Count(
            runtimeSettings.ImportWorkers,
            settings.ImportWorkers,
            session
        );
        runtimeSettings.ExtrasWorkers = await Count(
            runtimeSettings.ExtrasWorkers,
            settings.ExtrasWorkers,
            session
        );
        runtimeSettings.EncoderWorkers = await Count(
            runtimeSettings.EncoderWorkers,
            settings.EncoderWorkers,
            session
        );
    }

    private async Task UpdateBackgroundWorkerCounts(ServerSettings settings, Session session)
    {
        runtimeSettings.CronWorkers = await Count(
            runtimeSettings.CronWorkers,
            settings.CronWorkers,
            session
        );
        runtimeSettings.ImageWorkers = await Count(
            runtimeSettings.ImageWorkers,
            settings.ImageWorkers,
            session
        );
        runtimeSettings.FileWorkers = await Count(
            runtimeSettings.FileWorkers,
            settings.FileWorkers,
            session
        );
        runtimeSettings.MusicWorkers = await Count(
            runtimeSettings.MusicWorkers,
            settings.MusicWorkers,
            session
        );
    }

    /// <summary>Persisted, handed to the running queue and recorded as a change; unchanged when none was asked.</summary>
    private async Task<KeyValuePair<string, int>> Count(
        KeyValuePair<string, int> current,
        int? requested,
        Session session
    )
    {
        if (requested is not { } count)
            return current;

        // The queue skips a resize to the same count, so the row is written here as well; both writes must land.
        if (!await queueRunner.SetWorkerCount(current.Key, count, session.UserId))
            throw new InvalidOperationException(
                $"{current.Key} worker count could not be set to {count}"
            );

        await serverConfiguration.SetValueAsync(
            $"{current.Key}Runners",
            count.ToString(),
            session.UserId
        );
        session.Changes.Add((current.Key, current.Value, count));
        return new(current.Key, count);
    }

    private async Task UpdateServerOptions(ServerSettings settings, Session session)
    {
        if (settings.Swagger is bool swagger)
        {
            bool old = runtimeSettings.Swagger;
            runtimeSettings.Swagger = swagger;
            await Persist("swagger", swagger.ToString(), old, swagger, session);
        }

        if (settings.UseSynthesizedDns is bool dns)
        {
            bool old = runtimeSettings.UseSynthesizedDns;
            runtimeSettings.UseSynthesizedDns = dns;
            await Persist("UseSynthesizedDns", dns.ToString(), old, dns, session);
        }

        await UpdateIdentity(settings, session);
    }

    private async Task UpdateIdentity(ServerSettings settings, Session session)
    {
        if (settings.AllowAdultContent is bool adult)
        {
            bool old = runtimeSettings.ShowAdultContent;
            runtimeSettings.AllowAdultContent = adult;
            await Persist(
                "allowAdultContent",
                runtimeSettings.ShowAdultContent.ToString(),
                old,
                adult,
                session
            );
        }

        await UpdateReleaseChannel(settings, session);

        if (settings.Name is { } name)
            await Persist(
                "serverName",
                name,
                await serverName.Read(CancellationToken.None),
                name,
                session
            );
    }

    private async Task UpdateReleaseChannel(ServerSettings settings, Session session)
    {
        if (
            settings.UpdateChannel is { } text
            && ReleaseChannelSelector.TryParse(text, out ReleaseChannel channel)
        )
        {
            ReleaseChannel old = runtimeSettings.UpdateChannel;
            runtimeSettings.UpdateChannel = channel;
            await Persist("updateChannel", channel.ToString(), old, channel, session);
        }
    }

    private async Task LogChanges(Session session)
    {
        foreach ((string key, object? oldValue, object? newValue) in session.Changes)
        {
            try
            {
                await activityLogger.LogConfigurationAsync(
                    "config.server_changed",
                    session.UserId,
                    deviceId: Ulid.Empty,
                    configKey: key,
                    oldValue: oldValue,
                    newValue: newValue
                );
            }
            catch (Exception ex)
            {
                logger.LogWarning("Failed to log config change: {Message}", ex.Message);
            }
        }
    }
}
