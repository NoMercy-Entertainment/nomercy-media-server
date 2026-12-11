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

using System.Text;
using Microsoft.Extensions.Logging;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Storage;

namespace NoMercy.Data.Plugins;

/// <summary>
/// How a plugin's filter graph reaches ffmpeg: as text on the command line,
/// or, for a long graph, through a file ffmpeg reads it from.
/// <para>
/// Windows starts no process whose command line is longer than 32 767
/// characters (<c>Win32Exception</c> 206), and a graph that mixes two tracks
/// over a transition, a chain per rate step and per stem, gets past 30 000.
/// A graph longer than <see cref="LongestOnTheCommandLine" /> therefore goes
/// through a file, with ffmpeg's <c>-/option file</c> form (FFmpeg 7 and
/// later; the bundled nomercy-ffmpeg is FFmpeg 9.1, which no longer has
/// <c>-filter_complex_script</c>). A shorter graph stays on the command
/// line, exactly as before.
/// </para>
/// <para>
/// The file lies in a folder only the server writes to, never in the
/// plugin's own data folder: the text is the graph after the host resolved
/// its tokens, and a plugin that could rewrite it between that check and
/// ffmpeg's read would get past the check. Each file has a name of its own
/// and is removed when the run ends, whatever ended it; one a crashed server
/// left behind is removed by the next run of that plugin.
/// </para>
/// </summary>
internal sealed class PluginGraphArgument : IDisposable
{
    /// <summary>
    /// The longest graph that still goes on the command line. Leaves over
    /// 24 000 of Windows' 32 767 characters for ffmpeg's path, the inputs,
    /// the outputs and their options.
    /// </summary>
    internal const int LongestOnTheCommandLine = 8_000;

    private const string FilePrefix = "graph-";
    private const string FileExtension = ".txt";

    // No run of a plugin lasts longer than this, so a graph file older than
    // it belongs to no run that is still going.
    private static readonly TimeSpan OlderThanAnyRun =
        PluginAudioRunOptions.MaxTimeout + TimeSpan.FromMinutes(5);

    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    private readonly string _value;
    private readonly IStorageDriver? _driver;
    private readonly ILogger? _logger;

    private PluginGraphArgument(string value, IStorageDriver? driver, ILogger? logger)
    {
        _value = value;
        _driver = driver;
        _logger = logger;
    }

    /// <summary>The file the graph was written to; null when it goes on the command line.</summary>
    internal string? FilePath =>
        _driver switch
        {
            null => null,
            _ => _value,
        };

    /// <summary>
    /// The graph as ffmpeg takes it: inline for a short one, otherwise
    /// written to a new file in <paramref name="folder" />.
    /// </summary>
    internal static PluginGraphArgument For(
        string graphText,
        string folder,
        IStorageDriver driver,
        ILogger? logger = null
    )
    {
        if (graphText.Length <= LongestOnTheCommandLine)
            return Inline(graphText);

        driver.CreateDirectory(folder);
        RemoveLeftovers(folder, driver, logger);

        string path = driver.CombinePath(folder, $"{FilePrefix}{Ulid.NewUlid()}{FileExtension}");
        using (Stream stream = driver.OpenWrite(path, overwrite: false))
        {
            stream.Write(Utf8WithoutBom.GetBytes(graphText));
        }

        driver.TryRestrictToOwner(path);

        return new(path, driver, logger);
    }

    /// <summary>The graph on the command line, whatever its length.</summary>
    internal static PluginGraphArgument Inline(string graphText) => new(graphText, null, null);

    /// <summary>
    /// The option and its value: <c>-filter_complex text</c>, or
    /// <c>-/filter_complex file</c> once the graph is in a file.
    /// </summary>
    /// <param name="option">The option's name without its dash: <c>filter_complex</c> or <c>af</c>.</param>
    internal string[] Arguments(string option) =>
        FilePath switch
        {
            null => [$"-{option}", _value],
            _ => [$"-/{option}", _value],
        };

    public void Dispose()
    {
        if (_driver is null)
            return;

        try
        {
            if (_driver.FileExists(_value))
                _driver.DeleteFile(_value);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The run is over either way. What is left is removed by the
            // next run of this plugin, so this is no reason to fail it.
            _logger?.LogWarning(
                exception,
                "plugin filter graph file could not be removed after the run"
            );
        }
    }

    private static void RemoveLeftovers(string folder, IStorageDriver driver, ILogger? logger)
    {
        DateTime cutoff = DateTime.UtcNow - OlderThanAnyRun;

        foreach (
            string path in driver.EnumerateFileSystemEntries(
                folder,
                $"{FilePrefix}*{FileExtension}",
                SearchOption.TopDirectoryOnly
            )
        )
        {
            try
            {
                if (driver.GetLastWriteTimeUtc(path) < cutoff)
                    driver.DeleteFile(path);
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
                logger?.LogWarning(
                    exception,
                    "an old plugin filter graph file could not be removed"
                );
            }
        }
    }
}
