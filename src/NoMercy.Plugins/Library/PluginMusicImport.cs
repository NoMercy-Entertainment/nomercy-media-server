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

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk.Library;

/// <summary>
/// Where a downloader plugin hands a finished album to the host.
/// <para>
/// The host checks the request, then dispatches the existing album import
/// pipeline through <see cref="IPluginMusicImportDispatcher" />. The plugin
/// holds no owner token and never names an absolute path.
/// </para>
/// </summary>
public class PluginMusicImport(
    Ulid pluginId,
    IPluginLibraryWriteCheck writeCheck,
    IPluginMusicImportDispatcher dispatcher,
    ILogger logger
) : IPluginMusicImport
{
    private readonly ConcurrentDictionary<string, JobId> _submitted = new();

    public async Task<PluginMusicImportResult> SubmitAsync(
        PluginMusicImportRequest request,
        CancellationToken ct = default
    )
    {
        if (request.ReleaseGuid == Guid.Empty)
            return Refused("The request named no release.", "Give ReleaseGuid the selected release.");

        if (!IsRelative(request.AlbumPath) || !IsRelative(request.DestinationFolder))
            return Refused(
                "A path was absolute, empty or left its root.",
                "Give AlbumPath and DestinationFolder as relative paths inside the granted scope and library."
            );

        if (string.IsNullOrWhiteSpace(request.SourceScope))
            return Refused("The request named no source scope.", "Give SourceScope a granted scope.");

        string library = request.Library.ToString();

        if (!await writeCheck.MayWriteToLibraryAsync(library, ct))
            return Refused(
                $"This plugin may not write to library {library}.",
                "Ask the owner to grant this plugin write access to that library."
            );

        // The same album, edition and target is the same job. A different
        // edition is a different key, so the host never merges two editions.
        string key = string.Join(
            '|',
            request.SourceScope,
            Normalize(request.AlbumPath),
            library,
            Normalize(request.DestinationFolder),
            request.ReleaseGuid
        );

        if (_submitted.TryGetValue(key, out JobId existing))
            return new(existing, true, null);

        JobId job;
        try
        {
            job = await dispatcher.DispatchAsync(request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Plugin {PluginId} music import was not queued", pluginId);
            return Refused(
                "The host could not queue the import.",
                "Try again later. The source files are untouched."
            );
        }

        JobId winner = _submitted.GetOrAdd(key, job);
        return new(winner, winner != job, null);
    }

    private static string Normalize(string path) => path.Replace('\\', '/').Trim('/');

    private static bool IsRelative(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string normal = path.Replace('\\', '/');

        if (normal.StartsWith('/') || normal.Length > 1 && normal[1] == ':')
            return false;

        return !normal.Split('/').Contains("..");
    }

    private PluginMusicImportResult Refused(string why, string fix) =>
        new(
            null,
            false,
            new(
                PluginRefusalCodes.LibraryImportDenied,
                pluginId.ToString(),
                "The server did not import the album.",
                why,
                fix,
                PluginRefusalSeverity.Blocked
            )
        );
}

/// <summary>
/// The host side of a music import: queues the album import jobs and answers
/// the handle. A seam, so the plugin never learns the job classes.
/// </summary>
public interface IPluginMusicImportDispatcher
{
    Task<JobId> DispatchAsync(PluginMusicImportRequest request, CancellationToken ct = default);
}
