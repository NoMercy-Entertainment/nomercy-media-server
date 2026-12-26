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
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Api.DTOs.Plugins;
using NoMercy.Authorization;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Provenance;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Storage;
using NoMercy.PluginSdk.Verification;
using NoMercy.Storage;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Route("api/v{version:apiVersion}/dashboard/plugins", Order = 10)]
public class PluginController(
    IPluginManager pluginManager,
    IPluginConsentService consentService,
    IPluginGrantStore grantStore,
    IPluginWrites pluginWrites,
    IPluginRestartAdvisor restartAdvisor,
    IStorageDriver storageDriver,
    IPluginDeveloperModeSource developerMode,
    IPluginRunGate? runGate = null,
    IPluginIsolationFit? isolationFit = null,
    IPluginProvenanceReader? provenance = null,
    IPluginGrantedLocations? grantedLocations = null,
    IPluginGuestRevoker? guestRevoker = null,
    IPluginHostSettings? hostSettingsSource = null,
    IPluginInstallSourceStore? installSources = null
) : BaseController
{
    private readonly IPluginHostSettings hostSettings = hostSettingsSource
        ?? new PluginHostSettings();

    private readonly PluginGrantWrites grantWrites = new(
        pluginManager,
        consentService,
        grantStore,
        guestRevoker,
        grantedLocations
    );

    private const long MaximumUploadBytes = 64L * 1024 * 1024;
    private const string PluginAssemblyExtension = ".dll";
    private const string PluginArchiveExtension = ".zip";

    [HttpGet]
    public IActionResult Index()
    {
        IReadOnlyList<PluginInfo> plugins = pluginManager.GetInstalledPlugins();

        return Ok(
            new DataResponseDto<IEnumerable<PluginInfoDto>> { Data = plugins.Select(Describe) }
        );
    }

    [HttpGet("{id:ulid}")]
    public IActionResult Show(Ulid id)
    {
        PluginInfo? plugin = pluginManager.GetInstalledPlugins().FirstOrDefault(p => p.Id == id);
        if (plugin is null)
            return NotFoundResponse("Plugin not found");

        return Ok(new DataResponseDto<PluginInfoDto> { Data = Describe(plugin) });
    }

    /// <summary>
    /// Records the owner's consent to a plugin's declared capabilities, then
    /// enables it.
    /// <para>
    /// An elevated plugin — anything declaring rest, ws, network or an elevated
    /// hook — installs disabled and cannot enable itself. That part was right;
    /// what was missing is this. <c>GrantConsent</c> existed with no caller, so
    /// "installs disabled pending consent" was a dead end rather than a state
    /// with a way out, and every plugin needing outbound access was stuck at
    /// first run.
    /// </para>
    /// </summary>
    [HttpPost("{id:ulid}/consent")]
    public async Task<IActionResult> Consent(Ulid id, [FromBody] PluginConsentRequestDto? request)
    {
        IEnumerable<ConsentGrant> grants = (request?.Grants ?? []).Select(grant => new ConsentGrant(
            grant.Kind,
            grant.Value
        ));

        try
        {
            return await pluginWrites.Consent(id, grants) switch
            {
                PluginConsentOutcome.NotFound => NotFoundResponse("Plugin not found"),
                PluginConsentOutcome.AwaitingApproval => UnprocessableEntityResponse(
                    "This plugin is waiting for your approval. Approve it first; nothing else turns it on"
                ),
                _ => Ok(
                    new StatusResponseDto<string>
                    {
                        Status = "ok",
                        Message = "Plugin consent granted",
                    }
                ),
            };
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }
    }

    /// <summary>Withdraws consent and disables the plugin.</summary>
    [HttpDelete("{id:ulid}/consent")]
    public async Task<IActionResult> RevokeConsent(Ulid id)
    {
        PluginWrite revoked = await grantWrites.RevokeConsent(id);

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = revoked.Message });
    }

    /// <summary>Everything plugins have asked the owner for and not yet been given.</summary>
    [HttpGet("grants/pending")]
    public IActionResult PendingGrants() =>
        Ok(
            new DataResponseDto<IEnumerable<PluginGrantRequestDto>>
            {
                Data = grantStore
                    .PendingRequests()
                    .Select(request => new PluginGrantRequestDto(request)),
            }
        );

    /// <summary>Answers one pending request. Denying clears it rather than recording a denial.</summary>
    [HttpPost("{id:ulid}/grants")]
    public IActionResult ResolveGrant(Ulid id, [FromBody] PluginGrantDecisionDto decision)
    {
        PluginWrite resolved = grantWrites.Resolve(
            id,
            decision.Kind,
            decision.Value,
            decision.Granted
        );
        if (!resolved.IsDone)
            return UnprocessableEntityResponse(resolved.Message);

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = resolved.Message });
    }

    /// <summary>
    /// Takes back one grant the plugin holds, such as <c>network.host = *</c>,
    /// and leaves the rest and the plugin's consent as they are.
    /// <para>
    /// Answering a pending request with no only clears the request, and
    /// withdrawing consent takes everything and disables the plugin. Neither
    /// let the owner take back one thing they had given, which is what the
    /// plugin's page offers beside each grant it lists.
    /// </para>
    /// <para>
    /// Most grants are checked on every use and are gone from the plugin's
    /// next call. The folders a plugin reads from its server info are cached,
    /// so they are refreshed here. A kind read only when the plugin starts
    /// (<see cref="PluginLaunchTimeGrants"/>) says <c>restart_required</c>;
    /// the plugin is not restarted for the owner.
    /// </para>
    /// </summary>
    [HttpDelete("{id:ulid}/grants")]
    public async Task<IActionResult> RevokeGrant(
        Ulid id,
        [FromQuery] string? kind,
        [FromQuery] string? value,
        CancellationToken ct = default
    )
    {
        PluginWrite<bool> revoked = await grantWrites.Revoke(id, kind, value, ct);
        if (revoked.Status == PluginWriteStatus.Invalid)
            return UnprocessableEntityResponse(revoked.Message);

        if (!revoked.IsDone)
            return NotFoundResponse(revoked.Message);

        bool restartRequired = revoked.Value;

        return Ok(
            new PluginGrantRevokedDto
            {
                Status = "ok",
                Message = restartRequired switch
                {
                    true => "Grant revoked. The plugin keeps it until it restarts",
                    false => "Grant revoked",
                },
                RestartRequired = restartRequired,
            }
        );
    }

    /// <summary>
    /// One plugin as the dashboard reads it. Ordered: the consent check is what
    /// upgrades a legacy record, so the consented set is read after it and
    /// reports what the owner approved rather than the empty record it was
    /// held in.
    /// </summary>
    private PluginInfoDto Describe(PluginInfo plugin)
    {
        bool awaiting = AwaitingConsent(plugin);

        return new(
            plugin,
            restartAdvisor.Evaluate(plugin, PluginOperation.Enable),
            awaiting,
            consentService.ConsentedCapabilities(plugin.Id),
            runGate?.LastRefusal(plugin.Id),
            // A host that records no sources says unknown, never a guess.
            provenance?.Read(plugin.Id),
            grantStore.HeldBy(plugin.Id),
            installSources?.ChannelOf(plugin.Id) ?? PluginChannels.Default
        );
    }

    /// <summary>Chooses the release channel this server follows for one installed plugin.</summary>
    [HttpPut("{id:ulid}/channel")]
    public IActionResult SetChannel(Ulid id, [FromBody] PluginChannelRequestDto? request)
    {
        PluginInfo? plugin = pluginManager.GetInstalledPlugins().FirstOrDefault(p => p.Id == id);
        if (plugin is null)
            return NotFoundResponse("Plugin not found");

        string channel = request?.Channel ?? string.Empty;
        if (PluginChannels.RefuseUnknown(channel, plugin.Name) is { } unknown)
            return UnprocessableEntityResponse($"{unknown.Code}: {unknown.Why} {unknown.Fix}");

        installSources?.SetChannel(id, channel);

        return Ok(
            new DataResponseDto<PluginChannelDto>
            {
                Data = new() { Channel = installSources?.ChannelOf(id) ?? PluginChannels.Default },
            }
        );
    }

    /// <summary>
    /// Enabling, restarting and consenting all end in a load, and a held
    /// plugin must not load by any door but the approval. The manager refuses
    /// too; this one says so in the owner's words instead of a 404.
    /// </summary>
    private IActionResult? RefusedWhileAwaitingApproval(Ulid id) =>
        pluginManager.GetInstalledPlugins().FirstOrDefault(p => p.Id == id)?.ApprovalReason switch
        {
            not null => UnprocessableEntityResponse(
                "This plugin is waiting for your approval. Approve it first; nothing else turns it on"
            ),
            _ => null,
        };

    /// <summary>
    /// An elevated plugin whose recorded consent does not cover what its
    /// manifest now asks for is waiting on the owner, not failing. The
    /// dashboard needs to tell those two apart.
    /// <para>
    /// Not <c>HasConsent</c>: that is true for a record covering a smaller
    /// request, so a plugin that widened showed as plain Disabled with nothing
    /// on screen offering the owner the decision it was actually waiting for.
    /// </para>
    /// </summary>
    private bool AwaitingConsent(PluginInfo plugin) =>
        !consentService.IsBaseline(plugin.Capabilities)
        && !consentService.ConsentCoversCapabilities(
            plugin.Id,
            plugin.Capabilities,
            plugin.Version
        );

    /// <summary>
    /// The owner's yes to a plugin that was put in the plugins folder by
    /// hand, or whose files changed after the last yes. The plugin is not
    /// loaded until then; this records the approval against the folder's
    /// current files and loads it.
    /// </summary>
    [HttpPost("{id:ulid}/approve")]
    public async Task<IActionResult> Approve(Ulid id, CancellationToken ct)
    {
        PluginInfo? plugin = pluginManager.GetInstalledPlugins().FirstOrDefault(p => p.Id == id);
        if (plugin is null)
            return NotFoundResponse("Plugin not found");

        if (plugin.ApprovalReason is null)
            return UnprocessableEntityResponse("This plugin is not waiting for approval");

        try
        {
            await pluginManager.ApprovePluginAsync(id, ct);
        }
        catch (InvalidOperationException ex)
        {
            return UnprocessableEntityResponse(ex.Message);
        }

        return Ok(new StatusResponseDto<string> { Status = "ok", Message = "Plugin approved" });
    }

    [HttpPost("{id:ulid}/enable")]
    public async Task<IActionResult> Enable(Ulid id)
    {
        if (RefusedWhileAwaitingApproval(id) is { } refused)
            return refused;

        try
        {
            await pluginManager.EnablePluginAsync(id);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Plugin enabled successfully",
                }
            );
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }
    }

    [HttpPost("{id:ulid}/disable")]
    public async Task<IActionResult> Disable(Ulid id)
    {
        try
        {
            await pluginManager.DisablePluginAsync(id);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Plugin disabled successfully",
                }
            );
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }
    }

    /// <summary>
    /// Disables then enables a plugin in one request. Neither half needs the
    /// server restarted, so a single Restart action never asks the owner to do
    /// what the platform can just do for them.
    /// </summary>
    [HttpPost("{id:ulid}/restart")]
    public async Task<IActionResult> Restart(Ulid id)
    {
        if (RefusedWhileAwaitingApproval(id) is { } refused)
            return refused;

        try
        {
            await pluginManager.RestartPluginAsync(id);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Plugin restarted successfully",
                }
            );
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }
    }

    /// <summary>
    /// Installs a plugin from a file the owner uploaded.
    /// <para>
    /// <see cref="IPluginManager.InstallPluginAsync(string, CancellationToken)"/>
    /// has existed since the platform landed and had no caller: the only way to
    /// add a plugin was to put a file in the plugins folder on the server and
    /// restart it. Anyone who can do that does not need a dashboard, so this
    /// takes the file over the wire and stages it where the manager expects.
    /// </para>
    /// <para>
    /// The upload lands in a per-request staging directory, never in the plugins
    /// folder. Copying it into place is the manager's decision and happens only
    /// after verification passes, so a rejected file is never somewhere the
    /// loader will find it on the next start.
    /// </para>
    /// </summary>
    [HttpPost("install")]
    [RequestSizeLimit(MaximumUploadBytes)]
    public async Task<IActionResult> Install(
        IFormFile? file,
        CancellationToken ct,
        [FromQuery] Guid? forUser = null
    )
    {
        if (file is null || file.Length == 0)
            return UnprocessableEntityResponse("No file was uploaded");

        string fileName = BareFileName(file.FileName);

        if (string.IsNullOrWhiteSpace(fileName))
            return UnprocessableEntityResponse("The uploaded file has no name");

        bool isArchive = fileName.EndsWith(
            PluginArchiveExtension,
            StringComparison.OrdinalIgnoreCase
        );

        if (
            !isArchive
            && !fileName.EndsWith(PluginAssemblyExtension, StringComparison.OrdinalIgnoreCase)
        )
            return UnprocessableEntityResponse("A plugin is installed from its .zip or its .dll");

        // Before the upload is written anywhere. A file the server will not
        // install has no reason to reach the disk first.
        if (!developerMode.Enabled)
            return UnprocessableEntityResponse(
                new PluginRefusal(
                    PluginRefusalCodes.SideloadDisabled,
                    fileName,
                    "The server did not install the file.",
                    "Installing a plugin from a file is off, because the server cannot check who wrote it.",
                    PluginSideloadPolicy.DeveloperModeFix,
                    PluginRefusalSeverity.Blocked
                )
            );

        string stagingDirectory = Path.Combine(
            AppFiles.TempPath,
            $"plugin-install-{Ulid.NewUlid():N}"
        );
        string stagedPath = Path.Combine(stagingDirectory, fileName);

        try
        {
            storageDriver.CreateDirectory(stagingDirectory);

            await using (Stream destination = storageDriver.OpenWrite(stagedPath, overwrite: true))
            {
                await file.CopyToAsync(destination, ct);
            }

            // An archive carries the manifest and everything the plugin ships
            // with; a bare assembly is one file and no manifest at all. They are
            // different installs, not one install with a flag.
            // A guest's plugin is judged against the manifest inside the
            // archive, which only the manager reads. A bare assembly carries
            // no manifest, so there is nothing to judge and no guest install.
            if (forUser is { } guest && guest != Guid.Empty)
            {
                if (!isArchive)
                    return UnprocessableEntityResponse(
                        "A plugin installed for one person is installed from its .zip: a bare .dll carries no manifest to check."
                    );

                await pluginManager.InstallPluginArchiveAsync(stagedPath, null, ct, forUser: guest);
            }
            else if (isArchive)
            {
                await pluginManager.InstallPluginArchiveAsync(stagedPath, null, ct);
            }
            else
            {
                await pluginManager.InstallPluginAsync(stagedPath, ct);
            }

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Plugin installed successfully",
                }
            );
        }
        catch (PluginVerificationException ex)
        {
            return UnprocessableEntityResponse(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return UnprocessableEntityResponse(ex.Message);
        }
        finally
        {
            // The manager copied what it accepted; the upload itself is spent
            // either way, and leaving it behind grows the cache on every retry.
            if (storageDriver.DirectoryExists(stagingDirectory))
                storageDriver.DeleteDirectory(stagingDirectory, recursive: true);
        }
    }

    /// <summary>
    /// The last segment of a client-supplied name, on either separator.
    /// <para>
    /// Not <see cref="Path.GetFileName(string)"/>: that asks the platform, and
    /// on Linux a backslash is an ordinary character — so an upload from a
    /// Windows client reaching a Linux server keeps its whole path as one file
    /// name there and loses it on Windows. The two hosts then disagree about
    /// what was uploaded, and a rule about where bytes land cannot depend on
    /// which machine is serving.
    /// </para>
    /// </summary>
    private static string BareFileName(string candidate)
    {
        int lastSeparator = candidate.LastIndexOfAny(['/', '\\']);

        return (lastSeparator < 0) switch
        {
            true => candidate,
            false => candidate[(lastSeparator + 1)..],
        };
    }

    /// <summary>
    /// Removes a plugin, and keeps or purges what the server held for it.
    /// <para>
    /// <c>keepData</c> keeps the plugin's data folder, consent, grants and
    /// secrets. Left out it is true, because a purge cannot be undone and every
    /// client written before the flag existed sends nothing: defaulting the
    /// other way made those clients destroy the owner's plugin data on an
    /// ordinary uninstall, without asking and without a way back. An owner who
    /// wants the data gone says so.
    /// </para>
    /// </summary>
    [HttpDelete("{id:ulid}")]
    public async Task<IActionResult> Uninstall(Ulid id, [FromQuery] bool keepData = true)
    {
        try
        {
            await pluginManager.UninstallPluginAsync(id, keepData);

            return Ok(
                new StatusResponseDto<string>
                {
                    Status = "ok",
                    Message = "Plugin uninstalled successfully",
                }
            );
        }
        catch (InvalidOperationException ex)
        {
            return NotFoundResponse(ex.Message);
        }
    }

    [HttpGet]
    [Route("credentials")]
    public IActionResult Credentials()
    {
        UserPass? aniDb = CredentialManager.Credential("AniDb");

        if (aniDb == null)
            return NotFoundResponse("No credentials found for AniDb");

        return Ok(
            new AniDbCredentialsResponseDto
            {
                Key = "AniDb",
                Username = aniDb.Username,
                ApiKey = aniDb.ApiKey,
            }
        );
    }

    [HttpPost]
    [Route("credentials")]
    public IActionResult Credentials([FromBody] AniDbCredentialsRequestDto requestDto)
    {
        UserPass? aniDb = CredentialManager.Credential(requestDto.Key);
        CredentialManager.SetCredentials(
            requestDto.Key,
            requestDto.Username,
            requestDto.Password ?? (aniDb?.Password).OrEmpty(),
            requestDto.ApiKey
        );

        return Ok(
            new StatusResponseDto<string>
            {
                Status = "ok",
                Message = "Credentials set successfully for {0}",
                Args = [requestDto.Key],
            }
        );
    }

    /// <summary>
    /// Whether this server installs a plugin from a file the owner hands it.
    /// <para>
    /// The refusal a blocked sideload returns says to turn developer mode on
    /// with the switch on the dashboard's plugins page. Before this endpoint
    /// nothing but a text editor could, so the owner had no way through.
    /// </para>
    /// </summary>
    [HttpGet("developer-mode")]
    public IActionResult DeveloperMode()
    {
        return Ok(new PluginDeveloperModeDto { Enabled = developerMode.Enabled });
    }

    [HttpPost("developer-mode")]
    public IActionResult DeveloperMode([FromBody] PluginDeveloperModeDto request)
    {
        hostSettings.SetDeveloperMode(request.Enabled);

        return Ok(new PluginDeveloperModeDto { Enabled = hostSettings.DeveloperMode() });
    }

    /// <summary>
    /// Where plugins run on this server.
    /// <para>
    /// A setting rather than a file somebody edits: an owner deciding to move
    /// their plugins out of the server's process is a decision about their own
    /// machine, and every user-facing choice belongs in the dashboard.
    /// </para>
    /// </summary>
    [HttpGet("runtime-mode")]
    public IActionResult RuntimeMode()
    {
        return Ok(DescribeRuntime(hostSettings.Runtime()));
    }

    [HttpPost("runtime-mode")]
    public IActionResult RuntimeMode([FromBody] PluginRuntimeModeDto request)
    {
        PluginWrite write = hostSettings.SetRuntime(
            request.Isolation,
            request.PerPlugin.ToDictionary(pair => pair.Key, pair => pair.Value.ToString())
        );

        if (!write.IsDone)
            return UnprocessableEntityResponse(write.Message);

        return Ok(DescribeRuntime(hostSettings.Runtime()));
    }

    /// <summary>
    /// The mode, and whether this server can actually do it.
    /// <para>
    /// The choice is saved either way, because it is the owner's. Returning a
    /// plain OK let them believe every plugin would keep working in its own
    /// process, when one that needs what that process lacks is refused.
    /// </para>
    /// </summary>
    private PluginRuntimeModeDto DescribeRuntime(PluginRuntimeChoice mode)
    {
        return new PluginRuntimeModeDto
        {
            Isolation = mode.Isolation,
            PerPlugin = mode.PerPlugin.ToDictionary(
                pair => pair.Key,
                pair => Enum.Parse<PluginIsolation>(pair.Value)
            ),
            Notice = mode.AnyOutOfProcess switch
            {
                true => PluginIsolationLevel.PendingKey,
                false => null,
            },
            NeedsInProcess = NeedsInProcess(),
        };
    }

    /// <summary>
    /// Every installed plugin that would lose something in a process of its
    /// own, and what, so the screen that moves a plugin says beforehand that
    /// it would be refused there. Null on a host that registered no fit check, so the field is left out
    /// rather than claiming every plugin fits.
    /// </summary>
    private Dictionary<string, PluginInProcessNeedDto>? NeedsInProcess()
    {
        if (isolationFit is null)
            return null;

        Dictionary<string, PluginInProcessNeedDto> needs = new();

        foreach (PluginInfo plugin in pluginManager.GetInstalledPlugins())
        {
            PluginIsolationVerdict verdict = isolationFit.For(plugin.Capabilities);

            if (verdict.CanRunOutOfProcess)
                continue;

            needs[plugin.Id.ToString()] = new PluginInProcessNeedDto
            {
                Facades = verdict.Facades,
                Hooks = verdict.Hooks,
                Controllers = verdict.Controllers,
            };
        }

        return needs;
    }
}
