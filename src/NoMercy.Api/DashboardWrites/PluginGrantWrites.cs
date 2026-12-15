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

using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Storage;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The grant and consent writes of one plugin; the old grant and consent routes call the same steps.</summary>
public sealed class PluginGrantWrites(
    IPluginManager pluginManager,
    IPluginConsentService consentService,
    IPluginGrantStore grantStore,
    IPluginGuestRevoker? guestRevoker = null,
    IPluginGrantedLocations? grantedLocations = null
) : IPluginGrantWrites
{
    public const string NeedsKindAndValue = "A grant needs both a kind and a value";
    public const string NotHeld = "The plugin does not hold that grant";

    public IReadOnlyList<PluginGrantRow> Held(Ulid pluginId) =>
        [.. grantStore.HeldBy(pluginId).Select(grant => new PluginGrantRow(grant.Kind, grant.Value, string.Empty))];

    public PluginWrite Resolve(Ulid pluginId, string? kind, string? value, bool granted)
    {
        if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(value))
            return PluginWrite.Invalid(NeedsKindAndValue);

        if (granted && !PluginGrantDeclarations.CanBeGranted(kind, value))
            return PluginWrite.Invalid($"A guest can hold {GuestPermission.GrantableText} only");

        if (granted)
            grantStore.Grant(pluginId, kind, value);
        else
            grantStore.ClearRequest(pluginId, kind, value);

        return PluginWrite.Done(granted switch { true => "Grant given", false => "Grant denied" });
    }

    public async Task<PluginWrite<bool>> Revoke(
        Ulid pluginId,
        string? kind,
        string? value,
        CancellationToken ct
    )
    {
        if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(value))
            return new(PluginWriteStatus.Invalid, NeedsKindAndValue, false);

        if (!IsHeld(pluginId, kind, value))
            return new(PluginWriteStatus.NotFound, NotHeld, false);

        grantStore.Revoke(pluginId, kind, value);

        if (
            guestRevoker is not null
            && string.Equals(kind, PluginGrantKind.GuestAccess, StringComparison.OrdinalIgnoreCase)
        )
            await guestRevoker.RevokeAsync(pluginId);

        if (grantedLocations is not null)
            await grantedLocations.RefreshAsync(pluginId, ct);

        bool restartRequired = PluginLaunchTimeGrants.AppliesFromNextStart(kind);
        return new(
            PluginWriteStatus.Done,
            restartRequired switch
            {
                true => "Grant revoked. The plugin keeps it until it restarts",
                false => "Grant revoked",
            },
            restartRequired
        );
    }

    public async Task<PluginWrite> RevokeConsent(Ulid pluginId)
    {
        consentService.RevokeConsent(pluginId);
        grantStore.RevokeAll(pluginId);

        if (guestRevoker is not null)
            await guestRevoker.RevokeAsync(pluginId);

        try
        {
            await pluginManager.DisablePluginAsync(pluginId);
        }
        catch (InvalidOperationException)
        {
            // Already gone or never loaded; the consent record is withdrawn.
        }

        return PluginWrite.Done("Plugin consent revoked");
    }

    private bool IsHeld(Ulid pluginId, string kind, string value) =>
        grantStore
            .HeldBy(pluginId)
            .Any(grant =>
                string.Equals(grant.Kind, kind, StringComparison.OrdinalIgnoreCase)
                && string.Equals(grant.Value, value, StringComparison.OrdinalIgnoreCase)
            );
}
