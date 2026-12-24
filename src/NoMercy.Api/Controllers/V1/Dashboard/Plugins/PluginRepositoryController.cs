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
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.Plugins;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Information;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>
/// The repositories this server pulls plugins from, and what they offer.
/// <para>
/// <see cref="IPluginRepository"/> has been complete since the platform landed
/// — add, remove, refresh, a catalogue with per-version download URLs and
/// checksums, and it survives one repository being unreachable. It had no
/// controller, so from a dashboard none of it existed and the only way to add a
/// plugin was a file you already had.
/// </para>
/// <para>
/// Separate from <see cref="PluginController"/> on purpose: that one is about
/// plugins this server has, this one is about where plugins come from. They
/// share a route prefix because that is what the surface reads like, not
/// because they answer the same question.
/// </para>
/// </summary>
[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize(Policy = "Owner")]
[Route("api/v{version:apiVersion}/dashboard/plugins/repositories", Order = 10)]
public class PluginRepositoryController(
    IPluginRepository repository,
    IPluginManager pluginManager,
    IStorageDriver storageDriver,
    IHttpClientFactory httpClientFactory,
    PluginDependencyResolver dependencies,
    IPluginRepositoryOrigin origin,
    IPluginRepositoryInstaller installer,
    IAuthTokenStore? authTokenStore = null,
    ILogger<PluginRepositoryController>? logger = null,
    IUpdateAnnouncer? updateAnnouncer = null,
    IPluginInstallSourceStore? installSources = null,
    IPluginTrustedKeys? trustedKeys = null,
    IOptions<PluginHostOptions>? hostOptions = null
) : BaseController
{
    private readonly long _maximumPackageBytes = (
        hostOptions?.Value ?? new PluginHostOptions()
    ).MaximumPackageBytes;

    private void LogRefusedInstall(
        Exception ex,
        PluginRepositoryEntry entry,
        PluginVersionEntry target
    ) =>
        logger?.LogWarning(
            ex,
            "Plugin install refused for {PluginId} {Version}",
            entry.Id,
            target.Version
        );

    // An empty message would leave the response ending in nothing.
    private static string Describe(Exception ex) =>
        string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;

    private const string NotAPluginFile = "The download was not a plugin file";

    // "PK\x03\x04", the local file header every zip with an entry starts with.
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];

    [HttpGet]
    public IActionResult Index() =>
        Ok(
            new DataResponseDto<IEnumerable<PluginRepositoryInfoDto>>
            {
                Data = repository
                    .GetRepositories()
                    .Select(info => new PluginRepositoryInfoDto(info)),
            }
        );

    /// <summary>Adds a repository and reads its index straight away.</summary>
    [HttpPost]
    public async Task<IActionResult> Add(
        [FromBody] PluginRepositoryRequestDto request,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return UnprocessableEntityResponse("A repository needs a name");

        // Parsed rather than pattern-matched, and http(s) only: this URL is
        // fetched by the server, so a file:// or a scheme it does not expect is
        // the server reading its own disk on someone else's instruction.
        if (
            !Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? url)
            || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps)
        )
            return UnprocessableEntityResponse("A repository URL must be http or https");

        try
        {
            await repository.AddRepositoryAsync(request.Name, url.ToString(), ct);
        }
        catch (InvalidOperationException ex)
        {
            return UnprocessableEntityResponse(ex.Message);
        }

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Repository added" });
    }

    [HttpDelete("{name}")]
    public async Task<IActionResult> Remove(string name, CancellationToken ct)
    {
        try
        {
            await repository.RemoveRepositoryAsync(name, ct);
        }
        catch (OfficialRepositoryProtectedException ex)
        {
            return ConflictResponse(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Repository removed" });
    }

    /// <summary>
    /// Trusts a repository, or takes that back.
    /// <para>
    /// Trust is provenance and nothing more: a plugin from a trusted index
    /// still waits for the owner's consent before it runs. From Phase 3 it
    /// skips the marketplace review hold, which is a delay before a release is
    /// published, and never a decision about the owner's own machine.
    /// </para>
    /// </summary>
    [HttpPatch("{name}")]
    public async Task<IActionResult> SetTrust(
        string name,
        [FromBody] PluginRepositoryTrustRequestDto request,
        CancellationToken ct
    )
    {
        try
        {
            await repository.SetRepositoryTrustAsync(name, request.Trusted, ct);
        }
        catch (OfficialRepositoryProtectedException ex)
        {
            return ConflictResponse(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = request.Trusted ? "Repository trusted" : "Repository no longer trusted",
            }
        );
    }

    /// <summary>Re-reads every enabled repository's index.</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        await repository.RefreshAsync(ct);

        if (updateAnnouncer is not null)
            await updateAnnouncer.AnnounceAsync(ct);

        return Ok(
            new StatusResponseDto<string> { Status = "ok", Message = "Repositories refreshed" }
        );
    }

    /// <summary>
    /// Everything the catalogue offers, each entry told against what is
    /// installed. The comparison happens here so the web app, the phone and the
    /// TV cannot disagree about whether an update exists.
    /// </summary>
    [HttpGet("available")]
    public IActionResult Available()
    {
        IReadOnlyList<PluginInfo> installed = pluginManager.GetInstalledPlugins() ?? [];

        return Ok(
            new DataResponseDto<IEnumerable<PluginCatalogueEntryDto>>
            {
                Data = repository.GetAvailablePlugins().Select(entry => Describe(entry, installed)),
            }
        );
    }

    /// <summary>
    /// Installs a named version from the catalogue.
    /// <para>
    /// The client names a plugin and a version, never a URL. The server looks
    /// the version up and fetches what the catalogue listed, so an install can
    /// only ever reach somewhere a repository the owner added has published.
    /// </para>
    /// </summary>
    [HttpPost("{pluginId:ulid}/install")]
    public async Task<IActionResult> Install(
        Ulid pluginId,
        [FromQuery] string? version,
        CancellationToken ct
    )
    {
        PluginRepositoryEntry? entry = repository.FindPlugin(pluginId);
        if (entry is null)
            return NotFoundResponse("No repository offers this plugin");

        // Read with the entry, before the download: a refresh replaces the
        // entries, and the rule belongs to the one this install uses.
        bool fromOfficialMarketplace = origin.IsFromOfficialMarketplace(entry);
        PluginRepositoryInfo? listedBy = origin.ListedBy(entry);

        if (origin.RefuseOfficialIdFromOtherRepository(entry) is { } shadowed)
        {
            logger?.LogWarning(
                "Plugin install refused with {Code}: {What}",
                shadowed.Code,
                shadowed.What
            );
            return UnprocessableEntityResponse($"{shadowed.Code}: {shadowed.Why} {shadowed.Fix}");
        }

        // AUD-1046: the name becomes the staged file and the installed plugin
        // name. Refused, never cleaned: a cleaned name is a different plugin.
        if (!IsPlainFileName(entry.Name))
            return UnprocessableEntityResponse(
                "The catalog entry name is not a plain file name, so this plugin cannot be installed."
            );

        PluginVersionEntry? target = string.IsNullOrWhiteSpace(version)
            ? PluginVersionRules.Newest(entry, OfferedChannel(entry))
            : repository.FindVersion(pluginId, version);

        if (target is null && entry.Versions.Count == 0)
            return NotFoundResponse(
                "This plugin has no released version yet, so there is nothing to install."
            );

        if (target is null)
            return NotFoundResponse("The catalogue does not carry that version");

        if (
            PluginChannels.RefuseUnknown(target.Channel, $"{entry.Name} {target.Version}") is
            { } unknown
        )
        {
            logger?.LogWarning(
                "Plugin install refused with {Code}: {What}",
                unknown.Code,
                unknown.What
            );
            return UnprocessableEntityResponse($"{unknown.Code}: {unknown.Why} {unknown.Fix}");
        }

        // AUD-1249: a repository package is a .zip, so it meets the signature,
        // the verifier and the owner's approval. Local install-from-path stays.
        // A marketplace entry whose link is the signed-in download route is the
        // exception: that route answers JSON, and the zip is behind its "url".
        bool viaDownloadRoute =
            fromOfficialMarketplace && IsMarketplaceDownloadRoute(target.DownloadUrl);

        if (!viaDownloadRoute && !IsZipPackage(target.DownloadUrl))
            return UnprocessableEntityResponse(
                "The catalog links this plugin to a file that is not a .zip package, so it cannot be installed from a repository."
            );

        // The free dependencies first, so pressing install once leaves a
        // plugin that runs. A paid one is never in the plan: a purchase made
        // by pressing install on something else is a purchase nobody made,
        // and the dependency gate tells the owner what to buy.
        foreach (Ulid dependency in dependencies.Plan(target.Dependencies))
        {
            if (await Install(dependency, version: null, ct) is not OkObjectResult)
                return UnprocessableEntityResponse(
                    $"The plugin needs {dependency}, and that did not install. Nothing was changed."
                );
        }

        string stagingDirectory = storageDriver.CombinePath(
            AppFiles.TempPath,
            $"plugin-fetch-{Ulid.NewUlid():N}"
        );
        string stagedPath = storageDriver.CombinePath(stagingDirectory, $"{entry.Name}.zip");

        try
        {
            storageDriver.CreateDirectory(stagingDirectory);

            HttpClient client = httpClientFactory.CreateClient();

            Uri requested;
            if (viaDownloadRoute)
            {
                (Uri? artifact, IActionResult? refusal) = await ResolveArtifactAsync(
                    client,
                    new(target.DownloadUrl),
                    entry.Id,
                    target.Version,
                    ct
                );
                if (artifact is null)
                    return refusal!;
                requested = artifact;
            }
            else
            {
                requested = new(target.DownloadUrl);
            }

            using HttpResponseMessage response = await client.GetAsync(
                requested,
                HttpCompletionOption.ResponseHeadersRead,
                ct
            );
            response.EnsureSuccessStatusCode();
            PluginDownload.ThrowWhenOver(
                response.Content.Headers.ContentLength,
                _maximumPackageBytes
            );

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
                return UnprocessableEntityResponse(NotAPluginFile);

            await using (Stream destination = storageDriver.OpenWrite(stagedPath, overwrite: true))
            {
                await destination.WriteAsync(header, ct);
                await PluginDownload.CopyWithinAsync(
                    source: source,
                    destination: destination,
                    maximumBytes: _maximumPackageBytes - read,
                    ct: ct
                );
            }

            // The checksum the catalogue published, enforced before anything is
            // copied into the plugins folder. A repository that publishes none
            // installs unverified, and the dashboard says so before you pick it.
            await installer.InstallFromRepositoryAsync(
                stagedPath,
                target.Checksum,
                PluginIndexSignature.From(entry, target),
                fromOfficialMarketplace,
                listedBy,
                ct
            );

            RememberChannel(entry.Id, target);
        }
        // Not a failure: the new version is unpacked and verified, and the next
        // start applies it. Updating a plugin that is running is the ordinary
        // case, and the file being locked while it runs is the expected outcome
        // on Windows - it used to reach the owner as a 500 with a stack trace.
        catch (PluginUpdatePendingRestartException ex)
        {
            RememberChannel(entry.Id, target);
            return ConflictResponse(ex.Message);
        }
        catch (PluginVerificationException ex)
        {
            LogRefusedInstall(ex, entry, target);
            return UnprocessableEntityResponse(Describe(ex));
        }
        catch (HttpRequestException ex)
        {
            LogRefusedInstall(ex, entry, target);
            return UnprocessableEntityResponse($"The download failed: {Describe(ex)}");
        }
        // Anything else the filesystem refuses - a permission, a full disk, a
        // second install running at the same time. The installed plugin is
        // untouched either way, because nothing is written over it until the
        // staged copy is complete.
        catch (IOException ex)
        {
            LogRefusedInstall(ex, entry, target);
            return UnprocessableEntityResponse($"The install could not be written: {Describe(ex)}");
        }
        catch (InvalidOperationException ex)
        {
            LogRefusedInstall(ex, entry, target);
            return UnprocessableEntityResponse(Describe(ex));
        }
        finally
        {
            if (storageDriver.DirectoryExists(stagingDirectory))
                storageDriver.DeleteDirectory(stagingDirectory, recursive: true);
        }

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = "Plugin installed successfully",
            }
        );
    }

    // Both separators by hand: Path.GetInvalidFileNameChars is shorter on Linux.
    private static bool IsPlainFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name is not ("." or "..")
        && name == Path.GetFileName(name)
        && !name.Contains('/')
        && !name.Contains('\\')
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    // Any repository can write an address here, and the owner's browser opens it.
    private static string? HttpsOnly(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed)
        && parsed.Scheme == Uri.UriSchemeHttps
            ? address
            : null;

    private PluginCatalogueEntryDto Describe(
        PluginRepositoryEntry entry,
        IReadOnlyList<PluginInfo> installed
    )
    {
        string channel = OfferedChannel(entry);
        PluginVersionEntry? newest = PluginVersionRules.Newest(entry, channel);
        string? installedVersion = installed
            .FirstOrDefault(plugin => plugin.Id == entry.Id)
            ?.VersionLabel;

        return new()
        {
            Id = entry.Id,
            Name = entry.Name,
            Description = entry.Description,
            Author = entry.Author,
            ProjectUrl = entry.ProjectUrl,
            RepositoryName = origin.ListedBy(entry)?.Name,
            OfficialMarketplace = origin.IsFromOfficialMarketplace(entry),
            PublisherId = entry.PublisherId,
            Category = entry.Category,
            IconUrl = HttpsOnly(entry.Icon),
            StoreUrl = HttpsOnly(entry.StoreUrl),
            Versions = entry
                .Versions.Select(version => new PluginVersionDto(
                    version,
                    SignatureOf(entry, version)
                ))
                .ToList(),
            LatestVersion = newest?.Version,
            HasRelease = newest is not null,
            InstalledVersion = installedVersion,
            Channel = channel,
            UpdateAvailable =
                PluginVersionRules.UpdateFor(entry, installedVersion, channel) is not null,
        };
    }

    private PluginSignatureFacts? SignatureOf(
        PluginRepositoryEntry entry,
        PluginVersionEntry version
    ) =>
        trustedKeys is null
            ? null
            : PluginSignatureFacts.Listed(PluginIndexSignature.From(entry, version), trustedKeys);

    private string ChosenChannel(Ulid pluginId) =>
        installSources?.ChannelOf(pluginId) ?? PluginChannels.Default;

    // A listing shared as a beta has no stable build, so beta is the only channel it offers.
    private string OfferedChannel(PluginRepositoryEntry entry)
    {
        string chosen = ChosenChannel(entry.Id);
        bool onlyBeta =
            PluginVersionRules.Newest(entry, chosen) is null
            && PluginVersionRules.Newest(entry, PluginChannels.Beta) is not null;

        return onlyBeta ? PluginChannels.Beta : chosen;
    }

    // Installing a beta by hand is the owner choosing beta for this plugin.
    private void RememberChannel(Ulid pluginId, PluginVersionEntry installed) =>
        installSources?.SetChannel(
            pluginId,
            PluginChannels.ChoiceAfterInstall(ChosenChannel(pluginId), installed.Channel)
        );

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
    private async Task<(Uri? Artifact, IActionResult? Refusal)> ResolveArtifactAsync(
        HttpClient client,
        Uri route,
        Ulid pluginId,
        string version,
        CancellationToken ct
    )
    {
        string? token = authTokenStore?.AccessToken;
        if (string.IsNullOrEmpty(token))
            return (null, ServiceUnavailableResponse("Re-authentication in progress"));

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
                UnprocessableEntityResponse(
                    $"The marketplace did not release this plugin for download ({(int)response.StatusCode})."
                )
            );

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
            return (null, UnprocessableEntityResponse(NotAPluginFile));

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
