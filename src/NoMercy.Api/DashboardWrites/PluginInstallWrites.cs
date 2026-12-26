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
using Microsoft.Extensions.Options;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;

namespace NoMercy.Api.DashboardWrites;

/// <summary>
/// Installs a named version from the catalogue. The client names a plugin and a
/// version, never a URL, so an install only reaches where a repository the
/// owner added has published.
/// </summary>
public class PluginInstallWrites(
    IPluginRepository repository,
    IStorageDriver storageDriver,
    IHttpClientFactory httpClientFactory,
    PluginDependencyResolver dependencies,
    IPluginRepositoryOrigin origin,
    IPluginRepositoryInstaller installer,
    IAuthTokenStore? authTokenStore = null,
    ILogger<PluginInstallWrites>? logger = null,
    IPluginInstallSourceStore? installSources = null,
    IOptions<PluginHostOptions>? hostOptions = null
) : IPluginInstallWrites
{
    private readonly long _maximumPackageBytes = (
        hostOptions?.Value ?? new PluginHostOptions()
    ).MaximumPackageBytes;

    private const string NotAPluginFile = "The download was not a plugin file";

    private const string NotAZip =
        "The catalog links this plugin to a file that is not a .zip package, so it cannot be installed from a repository.";

    // "PK\x03\x04", the local file header every zip with an entry starts with.
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];

    private sealed record InstallPlan(
        PluginRepositoryEntry Entry,
        PluginVersionEntry Target,
        bool FromOfficialMarketplace,
        PluginRepositoryInfo? ListedBy,
        bool ViaDownloadRoute
    );

    public async Task<PluginWrite> Install(Ulid pluginId, string? version, CancellationToken ct)
    {
        PluginWrite<InstallPlan> planned = Plan(pluginId, version);
        if (planned.Value is not { } plan)
            return planned;

        // The free dependencies first, so pressing install once leaves a
        // plugin that runs. A paid one is never in the plan: a purchase made
        // by pressing install on something else is a purchase nobody made.
        foreach (Ulid dependency in dependencies.Plan(plan.Target.Dependencies))
        {
            if (!(await Install(dependency, version: null, ct)).IsDone)
                return PluginWrite.Invalid(
                    $"The plugin needs {dependency}, and that did not install. Nothing was changed."
                );
        }

        return await FetchAndInstallAsync(plan, ct);
    }

    public PluginVersionEntry? Latest(PluginRepositoryEntry entry) =>
        PluginOffer.Of(entry, ChosenChannel(entry.Id), installedVersion: null).Newest;

    private PluginWrite<InstallPlan> Plan(Ulid pluginId, string? version)
    {
        PluginRepositoryEntry? entry = repository.FindPlugin(pluginId);
        if (entry is null)
            return Refused(PluginWrite.NotFound("No repository offers this plugin"));

        // Read with the entry: a refresh replaces the entries mid-install.
        bool fromOfficialMarketplace = origin.IsFromOfficialMarketplace(entry);
        PluginRepositoryInfo? listedBy = origin.ListedBy(entry);

        if (WhyRefused(entry) is { } refused)
            return Refused(refused);

        (PluginVersionEntry? target, PluginWrite? refusal) = FindTarget(entry, version);
        if (target is null)
            return Refused(refusal!);

        // AUD-1249: a repository package is a .zip. A marketplace entry whose link
        // is the signed-in download route is the exception: it answers JSON.
        bool viaDownloadRoute =
            fromOfficialMarketplace && IsMarketplaceDownloadRoute(target.DownloadUrl);

        if (!viaDownloadRoute && !IsZipPackage(target.DownloadUrl))
            return Refused(PluginWrite.Invalid(NotAZip));

        return Planned(new(entry, target, fromOfficialMarketplace, listedBy, viaDownloadRoute));
    }

    private PluginWrite? WhyRefused(PluginRepositoryEntry entry)
    {
        if (origin.RefuseOfficialIdFromOtherRepository(entry) is { } shadowed)
            return RefusedWith(shadowed);

        // AUD-1046: the name becomes the staged file and the installed plugin
        // name. Refused, never cleaned: a cleaned name is a different plugin.
        return IsPlainFileName(entry.Name) switch
        {
            true => null,
            false => PluginWrite.Invalid(
                "The catalog entry name is not a plain file name, so this plugin cannot be installed."
            ),
        };
    }

    private static PluginWrite<InstallPlan> Planned(InstallPlan plan) =>
        new(PluginWriteStatus.Done, string.Empty, plan);

    private static PluginWrite<InstallPlan> Refused(PluginWrite refusal) =>
        new(refusal.Status, refusal.Message, null);

    private PluginWrite RefusedWith(PluginRefusal refusal)
    {
        logger?.LogWarning(
            "Plugin install refused with {Code}: {What}",
            refusal.Code,
            refusal.What
        );

        return PluginWrite.Invalid($"{refusal.Code}: {refusal.Why} {refusal.Fix}");
    }

    private (PluginVersionEntry? Target, PluginWrite? Refusal) FindTarget(
        PluginRepositoryEntry entry,
        string? version
    )
    {
        PluginVersionEntry? target = string.IsNullOrWhiteSpace(version) switch
        {
            true => Latest(entry),
            false => repository.FindVersion(entry.Id, version),
        };

        if (target is null && entry.Versions.Count == 0)
            return (
                null,
                PluginWrite.NotFound(
                    "This plugin has no released version yet, so there is nothing to install."
                )
            );

        if (target is null)
            return (null, PluginWrite.NotFound("The catalogue does not carry that version"));

        return PluginChannels.RefuseUnknown(target.Channel, $"{entry.Name} {target.Version}") switch
        {
            { } unknown => (null, RefusedWith(unknown)),
            null => (target, null),
        };
    }

    private string ChosenChannel(Ulid pluginId) =>
        installSources?.ChannelOf(pluginId) ?? PluginChannels.Default;

    // Installing a beta by hand is the owner choosing beta for this plugin.
    private void RememberChannel(InstallPlan plan) =>
        installSources?.SetChannel(
            plan.Entry.Id,
            PluginChannels.ChoiceAfterInstall(ChosenChannel(plan.Entry.Id), plan.Target.Channel)
        );

    private async Task<PluginWrite> FetchAndInstallAsync(InstallPlan plan, CancellationToken ct)
    {
        string stagingDirectory = storageDriver.CombinePath(
            AppFiles.TempPath,
            $"plugin-fetch-{Ulid.NewUlid():N}"
        );

        try
        {
            return await StageAndInstallAsync(plan, stagingDirectory, ct);
        }
        finally
        {
            if (storageDriver.DirectoryExists(stagingDirectory))
                storageDriver.DeleteDirectory(stagingDirectory, recursive: true);
        }
    }

    private async Task<PluginWrite> StageAndInstallAsync(
        InstallPlan plan,
        string stagingDirectory,
        CancellationToken ct
    )
    {
        string stagedPath = storageDriver.CombinePath(stagingDirectory, $"{plan.Entry.Name}.zip");

        try
        {
            storageDriver.CreateDirectory(stagingDirectory);

            PluginWrite? refusal = await StageAsync(plan, stagedPath, ct);
            if (refusal is not null)
                return refusal;

            await InstallStagedAsync(plan, stagedPath, ct);
            RememberChannel(plan);

            return PluginWrite.Done("Plugin installed successfully");
        }
        // Not a failure: the new version is unpacked and verified, and the next
        // start applies it (the file is locked while the plugin runs on Windows).
        catch (PluginUpdatePendingRestartException ex)
        {
            RememberChannel(plan);

            return PluginWrite.Conflict(ex.Message);
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            return Refuse(ex, plan);
        }
    }

    private static bool IsRefusal(Exception ex) =>
        ex
            is PluginVerificationException
                or HttpRequestException
                or IOException
                or InvalidOperationException;

    // The checksum the catalogue published is enforced before anything reaches the plugins folder.
    private Task InstallStagedAsync(InstallPlan plan, string stagedPath, CancellationToken ct) =>
        installer.InstallFromRepositoryAsync(
            stagedPath,
            plan.Target.Checksum,
            PluginIndexSignature.From(plan.Entry, plan.Target),
            plan.FromOfficialMarketplace,
            plan.ListedBy,
            ct
        );

    private PluginWrite Refuse(Exception ex, InstallPlan plan)
    {
        logger?.LogWarning(
            ex,
            "Plugin install refused for {PluginId} {Version}",
            plan.Entry.Id,
            plan.Target.Version
        );

        return PluginWrite.Invalid(
            ex switch
            {
                PluginVerificationException => Describe(ex),
                HttpRequestException => $"The download failed: {Describe(ex)}",
                IOException => $"The install could not be written: {Describe(ex)}",
                _ => Describe(ex),
            }
        );
    }

    // Null when the package is staged; otherwise the refusal.
    private async Task<PluginWrite?> StageAsync(
        InstallPlan plan,
        string stagedPath,
        CancellationToken ct
    )
    {
        HttpClient client = httpClientFactory.CreateClient();

        Uri requested = new(plan.Target.DownloadUrl);
        if (plan.ViaDownloadRoute)
        {
            (Uri? artifact, PluginWrite? refusal) = await ResolveArtifactAsync(
                client,
                requested,
                plan.Entry.Id,
                plan.Target.Version,
                ct
            );
            if (artifact is null)
                return refusal;
            requested = artifact;
        }

        return await DownloadAsync(client, requested, stagedPath, ct);
    }

    private async Task<PluginWrite?> DownloadAsync(
        HttpClient client,
        Uri requested,
        string stagedPath,
        CancellationToken ct
    )
    {
        using HttpResponseMessage response = await client.GetAsync(
            requested,
            HttpCompletionOption.ResponseHeadersRead,
            ct
        );
        response.EnsureSuccessStatusCode();
        PluginDownload.ThrowWhenOver(response.Content.Headers.ContentLength, _maximumPackageBytes);

        await using Stream source = await response.Content.ReadAsStreamAsync(ct);
        byte[] header = new byte[ZipMagic.Length];
        int read = await source.ReadAtLeastAsync(
            header,
            header.Length,
            throwOnEndOfStream: false,
            ct
        );

        // Before the checksum and before a byte is staged: a sign-in page
        // behind a redirect is a download that worked and is not a plugin.
        if (!IsPluginPackage(requested, response, header.AsSpan(0, read)))
            return PluginWrite.Invalid(NotAPluginFile);

        await WriteStagedAsync(header, source, stagedPath, ct);

        return null;
    }

    private async Task WriteStagedAsync(
        byte[] header,
        Stream rest,
        string stagedPath,
        CancellationToken ct
    )
    {
        await using Stream destination = storageDriver.OpenWrite(stagedPath, overwrite: true);
        await destination.WriteAsync(header, ct);
        await PluginDownload.CopyWithinAsync(
            source: rest,
            destination: destination,
            maximumBytes: _maximumPackageBytes - header.Length,
            ct: ct
        );
    }

    // An empty message would leave the response ending in nothing.
    private static string Describe(Exception ex) =>
        string.IsNullOrWhiteSpace(ex.Message) switch
        {
            true => ex.GetType().Name,
            false => ex.Message,
        };

    // Both separators by hand: Path.GetInvalidFileNameChars is shorter on Linux.
    private static bool IsPlainFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name == Path.GetFileName(name)
        && !name.Contains('/')
        && !name.Contains('\\')
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    // The path decides, so a signed link with a query string still counts.
    private static bool IsZipPackage(string downloadUrl) =>
        Uri.TryCreate(downloadUrl, UriKind.Absolute, out Uri? uri)
        && uri.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    private static bool IsMarketplaceDownloadRoute(string downloadUrl) =>
        Uri.TryCreate(downloadUrl, UriKind.Absolute, out Uri? uri)
        && uri.AbsolutePath.EndsWith(
            "/server/plugins/download",
            StringComparison.OrdinalIgnoreCase
        );

    // The owner token goes to the route only, never to the artifact host.
    private async Task<(Uri? Artifact, PluginWrite? Refusal)> ResolveArtifactAsync(
        HttpClient client,
        Uri route,
        Ulid pluginId,
        string version,
        CancellationToken ct
    )
    {
        string? token = authTokenStore?.AccessToken;
        if (string.IsNullOrEmpty(token))
            return (null, PluginWrite.Unavailable("Re-authentication in progress"));

        UriBuilder builder = new(route)
        {
            Query = $"id={Info.DeviceId}&plugin={pluginId}&version={Uri.EscapeDataString(version)}",
        };

        using HttpRequestMessage request = new(HttpMethod.Get, builder.Uri);
        request.Headers.Authorization = new("Bearer", token);

        using HttpResponseMessage response = await client.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            return (
                null,
                PluginWrite.Invalid(
                    $"The marketplace did not release this plugin for download ({(int)response.StatusCode})."
                )
            );

        return await ReadArtifactAsync(response, ct);
    }

    private static async Task<(Uri? Artifact, PluginWrite? Refusal)> ReadArtifactAsync(
        HttpResponseMessage response,
        CancellationToken ct
    )
    {
        string? link = null;
        try
        {
            using System.Text.Json.JsonDocument json =
                await System.Text.Json.JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(ct),
                    cancellationToken: ct
                );
            if (json.RootElement.TryGetProperty("url", out System.Text.Json.JsonElement url))
                link = url.GetString();
        }
        catch (System.Text.Json.JsonException) { }

        if (
            !Uri.TryCreate(link, UriKind.Absolute, out Uri? artifact)
            || (artifact.Scheme != Uri.UriSchemeHttp && artifact.Scheme != Uri.UriSchemeHttps)
        )
            return (null, PluginWrite.Invalid(NotAPluginFile));

        return (artifact, null);
    }

    // Same host as the catalog link, not a web page, and a zip by its first bytes.
    private static bool IsPluginPackage(
        Uri requested,
        HttpResponseMessage response,
        ReadOnlySpan<byte> header
    )
    {
        Uri endedOn = response.RequestMessage?.RequestUri ?? requested;
        string? mediaType = response.Content.Headers.ContentType?.MediaType;

        return string.Equals(endedOn.Host, requested.Host, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(mediaType, "text/html", StringComparison.OrdinalIgnoreCase)
            && header.SequenceEqual(ZipMagic);
    }
}
