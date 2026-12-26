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

using System.Text.Json;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Storage;

namespace NoMercy.PluginSdk;

public static class PluginManifestParser
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static PluginManifest Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        PluginManifest? manifest = JsonSerializer.Deserialize<PluginManifest>(json, JsonOptions);

        if (manifest is null)
        {
            throw new InvalidOperationException("Failed to deserialize plugin manifest.");
        }

        Validate(manifest);
        return manifest;
    }

    public static async Task<PluginManifest> ParseFileAsync(
        string filePath,
        IStorage storage,
        CancellationToken ct = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(storage);

        if (!storage.Exists(filePath))
        {
            throw new FileNotFoundException($"Plugin manifest not found: {filePath}", filePath);
        }

        string json = await storage.ReadAllTextAsync(filePath, ct);
        return Parse(json);
    }

    public static PluginInfo ToPluginInfo(
        PluginManifest manifest,
        string assemblyPath,
        PluginStatus status,
        string? manifestPath = null,
        bool verified = false,
        bool trusted = false,
        bool sideloaded = false
    )
    {
        ArgumentNullException.ThrowIfNull(manifest);

        if (!PluginVersionRules.TryGetCore(manifest.Version, out Version? version))
            throw new InvalidOperationException(
                $"Plugin manifest 'version' is not a valid version string: '{manifest.Version}'."
            );

        return new()
        {
            Id = manifest.Id.Value,
            Name = manifest.Name,
            Description = manifest.Description,
            Version = version,
            VersionLabel = manifest.Version,
            Status = status,
            Author = manifest.Author,
            ProjectUrl = manifest.ProjectUrl,
            License = manifest.License,
            Docs = manifest.Docs,
            AssemblyPath = assemblyPath,
            TargetAbi = manifest.TargetAbi,
            ManifestPath = manifestPath,
            Verified = verified,
            Trusted = trusted,
            Capabilities = manifest.Capabilities,
            Settings = manifest.Settings,
            Dependencies = manifest.Dependencies,
            Tier = manifest.Tier,
            Sideloaded = sideloaded,
        };
    }

    private static void Validate(PluginManifest manifest)
    {
        if (manifest.Id == PluginId.Empty)
        {
            throw new InvalidOperationException("Plugin manifest 'id' must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            throw new InvalidOperationException("Plugin manifest 'name' is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Version))
        {
            throw new InvalidOperationException("Plugin manifest 'version' is required.");
        }

        if (!PluginVersionRules.TryGetCore(manifest.Version, out _))
        {
            throw new InvalidOperationException(
                $"Plugin manifest 'version' is not a valid version string: '{manifest.Version}'."
            );
        }

        if (string.IsNullOrWhiteSpace(manifest.Description))
        {
            throw new InvalidOperationException("Plugin manifest 'description' is required.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Assembly))
        {
            throw new InvalidOperationException("Plugin manifest 'assembly' is required.");
        }

        if (!IsPlainAssemblyFileName(manifest.Assembly))
        {
            throw new InvalidOperationException(
                $"Plugin manifest 'assembly' must be a plain .dll file name: '{manifest.Assembly}'."
            );
        }

        // Refused whole rather than served in part: a route the server quietly
        // dropped is one the owner consented to and the device never reaches,
        // and nobody is told why.
        IReadOnlyList<string> lanProblems = PluginLanRoutes.Problems(manifest.Capabilities);

        if (lanProblems.Count > 0)
        {
            throw new InvalidOperationException($"Plugin manifest: {lanProblems[0]}");
        }

        IReadOnlyList<string> grantProblems = PluginGrantDeclarations.Problems(
            manifest.Capabilities
        );

        if (grantProblems.Count > 0)
        {
            throw new InvalidOperationException($"Plugin manifest: {grantProblems[0]}");
        }
    }

    // The assembly names the plugin's folder and its file, so it may not name a path.
    private static bool IsPlainAssemblyFileName(string assembly)
    {
        if (
            assembly != Path.GetFileName(assembly)
            || assembly.Contains('/')
            || assembly.Contains('\\')
            || assembly.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
        )
        {
            return false;
        }

        string name = assembly[..^".dll".Length];
        return name.Length > 0 && name is not ("." or "..") && !name.EndsWith('.');
    }
}
