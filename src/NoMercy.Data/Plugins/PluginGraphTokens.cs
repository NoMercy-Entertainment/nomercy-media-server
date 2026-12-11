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

using System.Text.RegularExpressions;
using NoMercy.NmSystem.Information;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Storage;

namespace NoMercy.Data.Plugins;

/// <summary>
/// Replaces the <see cref="PluginFilterGraphTokens" /> in a plugin's filter
/// text with the files they stand for. The model tokens become bare file
/// names, because ffmpeg runs with <see cref="AppFiles.FfmpegFolder" /> as its
/// working directory. A plugin file is outside that folder, so it becomes an
/// absolute path, escaped for both filtergraph levels, and only ever a path
/// inside the plugin's own data folder.
/// </summary>
internal static partial class PluginGraphTokens
{
    /// <summary>The stemsplit model file's own name.</summary>
    internal static string StemsModelFileName => AppFiles.StemsplitModel + ".gguf";

    /// <summary>The whisper model file's own name.</summary>
    internal static string WhisperModelFileName => AppFiles.WhisperModel + ".bin";

    /// <summary>The silero VAD model file's own name.</summary>
    internal static string VadModelFileName => AppFiles.VadModel + ".bin";

    /// <summary>The lyricsalign model file's own name.</summary>
    internal static string AlignModelFileName => AppFiles.LyricsAlignModel + ".gguf";

    /// <summary>
    /// Whether the text needs the server's Spleeter model: by its token, by the
    /// file name the token stands for, or by a source token, which falls back
    /// to Spleeter wherever RoFormer cannot run.
    /// </summary>
    internal static bool UsesStemsModel(string text) =>
        text.Contains(PluginFilterGraphTokens.StemsModel, StringComparison.Ordinal)
        || text.Contains(StemsModelFileName, StringComparison.Ordinal)
        || UsesStemsSource(text);

    /// <summary>Whether the text has a source token, whose value the host chooses per run.</summary>
    internal static bool UsesStemsSource(string text) =>
        text.Contains(PluginFilterGraphTokens.StemsSource, StringComparison.Ordinal)
        || text.Contains(PluginFilterGraphTokens.StemsVocalSource, StringComparison.Ordinal);

    /// <summary>Whether the text names the whisper model, so the host can check it is installed before ffmpeg reads the whole input.</summary>
    internal static bool UsesWhisperModel(string text) =>
        text.Contains(PluginFilterGraphTokens.WhisperModel, StringComparison.Ordinal);

    /// <summary>Whether the text names the VAD model.</summary>
    internal static bool UsesVadModel(string text) =>
        text.Contains(PluginFilterGraphTokens.VadModel, StringComparison.Ordinal);

    /// <summary>Whether the text names the lyricsalign model.</summary>
    internal static bool UsesAlignModel(string text) =>
        text.Contains(PluginFilterGraphTokens.AlignModel, StringComparison.Ordinal);

    /// <summary>
    /// The text with every token replaced, or the reason one could not be,
    /// with both source tokens as Spleeter.
    /// </summary>
    internal static ResolvedGraphText Resolve(string text, string? dataFolderPath) =>
        Resolve(text, dataFolderPath, StemsplitSources.Spleeter);

    /// <summary>
    /// The text with every token replaced, or the reason one could not be.
    /// <paramref name="dataFolderPath" /> is the plugin's own folder; null
    /// when the host does not know it, which refuses every plugin-file token.
    /// <paramref name="sources" /> is what the two source tokens stand for in
    /// this run.
    /// </summary>
    internal static ResolvedGraphText Resolve(
        string text,
        string? dataFolderPath,
        StemsplitSources sources
    )
    {
        string resolved = text.Replace(
                PluginFilterGraphTokens.StemsModel,
                StemsModelFileName,
                StringComparison.Ordinal
            )
            .Replace(
                PluginFilterGraphTokens.StemsSource,
                sources.Full.Options,
                StringComparison.Ordinal
            )
            .Replace(
                PluginFilterGraphTokens.StemsVocalSource,
                sources.Vocal.Options,
                StringComparison.Ordinal
            )
            .Replace(
                PluginFilterGraphTokens.WhisperModel,
                WhisperModelFileName,
                StringComparison.Ordinal
            )
            .Replace(PluginFilterGraphTokens.VadModel, VadModelFileName, StringComparison.Ordinal)
            .Replace(
                PluginFilterGraphTokens.AlignModel,
                AlignModelFileName,
                StringComparison.Ordinal
            );

        string? refusal = null;
        resolved = PluginFileToken()
            .Replace(
                resolved,
                match =>
                {
                    if (refusal is not null)
                        return match.Value;

                    ResolvedGraphText file = ResolvePluginFile(
                        match.Groups[1].Value,
                        dataFolderPath
                    );
                    refusal = file.Refusal;
                    return file.Text;
                }
            );

        return refusal switch
        {
            null => new(resolved, null),
            _ => new(text, refusal),
        };
    }

    private static ResolvedGraphText ResolvePluginFile(string relativePath, string? dataFolderPath)
    {
        ResolvedPluginPath path = ResolvePluginPath(
            relativePath,
            dataFolderPath,
            "a plugin file token"
        );

        return path.Refusal switch
        {
            null => new(EscapeForFilterGraph(path.FullPath), null),
            _ => new(string.Empty, path.Refusal),
        };
    }

    /// <summary>
    /// The full path of a file in the plugin's own data folder, or the reason
    /// it is not one. The one check every path a plugin hands to ffmpeg goes
    /// through: a token in a graph, an input, an output.
    /// </summary>
    /// <param name="subject">
    /// What the path is, for the two refusals that have no path to name:
    /// "a plugin file token", "an output path".
    /// </param>
    internal static ResolvedPluginPath ResolvePluginPath(
        string? relativePath,
        string? dataFolderPath,
        string subject
    )
    {
        if (dataFolderPath is null)
            return new(
                string.Empty,
                $"{subject} needs the plugin's data folder, which this host did not provide"
            );

        if (string.IsNullOrWhiteSpace(relativePath))
            return new(string.Empty, $"{subject} names no file");

        // Checked the same way on every platform: a Windows drive letter is
        // not rooted to a Linux host, but it is still not a relative path.
        if (
            Path.IsPathRooted(relativePath)
            || relativePath.StartsWith('/')
            || relativePath.StartsWith('\\')
            || HasDriveLetter(relativePath)
        )
            return new(
                string.Empty,
                $"plugin file '{relativePath}' is an absolute path; only a path inside the plugin's data folder is allowed"
            );

        if (relativePath.Split('/', '\\').Any(segment => segment == ".."))
            return new(
                string.Empty,
                $"plugin file '{relativePath}' leaves the plugin's data folder"
            );

        string root = Path.GetFullPath(dataFolderPath);
        string full = Path.GetFullPath(Path.Combine(root, relativePath));
        string rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar) switch
        {
            true => root,
            false => root + Path.DirectorySeparatorChar,
        };

        if (!full.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            return new(
                string.Empty,
                $"plugin file '{relativePath}' leaves the plugin's data folder"
            );

        return new(full, null);
    }

    /// <summary>
    /// Whether anything between the data folder and <paramref name="fullPath" />
    /// is a link. A link inside the folder can point anywhere, and the
    /// string check above cannot see where: ffmpeg would follow it and read
    /// or write a file outside the folder. The server's own file links refuse
    /// the same way, so a file reached through a link could never be served
    /// either.
    /// </summary>
    internal static bool PassesThroughALink(
        string dataFolderPath,
        string fullPath,
        IStorageDriver driver
    )
    {
        string root = Path.GetFullPath(dataFolderPath);
        string current = root;

        foreach (
            string segment in Path.GetRelativePath(root, fullPath)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        )
        {
            current = Path.Combine(current, segment);

            if (driver.ResolveLinkTarget(current) is not null)
                return true;
        }

        return false;
    }

    /// <summary>
    /// A filter option value is unescaped twice: once as the option, once as
    /// part of the graph. A colon ends an option at the first level, so it is
    /// written as <c>\\:</c>, which the first pass turns into <c>\:</c> and the
    /// second into <c>:</c>. Backslashes become forward slashes first, which
    /// every platform's ffmpeg opens, so they never need escaping at all.
    /// </summary>
    private static bool HasDriveLetter(string path) =>
        path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    internal static string EscapeForFilterGraph(string path) =>
        path.Replace('\\', '/').Replace(":", "\\\\:", StringComparison.Ordinal);

    [GeneratedRegex(@"\{pluginFile:([^}]*)\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PluginFileToken();
}
