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
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Verification;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>
/// The repositories this server pulls plugins from, and what they offer.
/// <para>
/// Separate from <see cref="PluginController"/> on purpose: that one is about
/// plugins this server has, this one is about where plugins come from. They
/// share a route prefix because that is what the surface reads like, not
/// because they answer the same question.
/// </para>
/// The writes are shared with the dashboard pages: they live in the
/// repository and install writes, and this controller sends their answer.
/// </summary>
[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Route("api/v{version:apiVersion}/dashboard/plugins/repositories", Order = 10)]
public class PluginRepositoryController(
    IPluginRepository repository,
    IPluginManager pluginManager,
    IPluginRepositoryWrites repositoryWrites,
    IPluginInstallWrites installWrites,
    IPluginRepositoryOrigin origin,
    IPluginInstallSourceStore? installSources = null,
    IPluginTrustedKeys? trustedKeys = null
) : PluginWriteController
{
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
    ) => Answer(await repositoryWrites.Add(request.Name, request.Url, ct));

    [HttpDelete("{name}")]
    public async Task<IActionResult> Remove(string name, CancellationToken ct) =>
        Answer(await repositoryWrites.Remove(name, ct));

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
    ) => Answer(await repositoryWrites.SetTrust(name, request.Trusted, ct));

    /// <summary>Re-reads every enabled repository's index.</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct) =>
        Answer(await repositoryWrites.Refresh(ct));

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
    ) => Answer(await installWrites.Install(pluginId, version, ct));

    // Any repository can write an address here, and the owner's browser opens it.
    private static string? HttpsOnly(string? address) =>
        (
            Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed)
            && parsed.Scheme == Uri.UriSchemeHttps
        ) switch
        {
            true => address,
            false => null,
        };

    private PluginSignatureFacts? SignatureOf(
        PluginRepositoryEntry entry,
        PluginVersionEntry version
    ) =>
        trustedKeys switch
        {
            null => null,
            _ => PluginSignatureFacts.Listed(
                PluginIndexSignature.From(entry, version),
                trustedKeys
            ),
        };

    private PluginCatalogueEntryDto Describe(
        PluginRepositoryEntry entry,
        IReadOnlyList<PluginInfo> installed
    )
    {
        string? installedVersion = installed
            .FirstOrDefault(plugin => plugin.Id == entry.Id)
            ?.VersionLabel;
        PluginOffer offer = PluginOffer.Of(
            entry,
            installSources?.ChannelOf(entry.Id) ?? PluginChannels.Default,
            installedVersion
        );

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
            LatestVersion = offer.Newest?.Version,
            HasRelease = offer.Newest is not null,
            InstalledVersion = installedVersion,
            Channel = offer.Channel,
            UpdateAvailable = offer.UpdateAvailable,
        };
    }
}
