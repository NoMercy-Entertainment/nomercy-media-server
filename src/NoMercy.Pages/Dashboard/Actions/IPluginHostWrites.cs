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

using System.Security.Claims;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What the owner allows one plugin. A value of zero or less means no limit.</summary>
public sealed record PluginQuotaInput(
    double CpuPercent,
    long MemoryBytes,
    long DiskBytes,
    long UploadBytesPerSecond
);

public interface IPluginQuotaWrites
{
    PluginWrite Set(Ulid pluginId, PluginQuotaInput input);
}

/// <summary>A device on the owner's network that a plugin serves. The credential is never in it.</summary>
public sealed record PluginLanDeviceRow(
    Ulid PluginId,
    string DeviceId,
    string Name,
    DateTimeOffset CreatedAt,
    bool Revoked
);

/// <summary>The one time a device credential is seen: the address that carries it.</summary>
public sealed record PluginLanDeviceAdded(string DeviceId, string Name, string Credential, string Url);

public interface IPluginLanDeviceWrites
{
    IReadOnlyList<PluginLanDeviceRow> Devices(Ulid pluginId);

    PluginWrite<PluginLanDeviceAdded> Add(Ulid pluginId, string? name);

    PluginWrite Remove(Ulid pluginId, string deviceId);
}

public interface IPluginUserDataWrites
{
    /// <summary>The caller may purge their own data; only a caller who manages plugins may purge another's.</summary>
    PluginWrite Delete(ClaimsPrincipal caller, Ulid pluginId, Guid userId);

    /// <summary>Why the caller may not touch this person's data for this plugin; null when they may.</summary>
    PluginWrite? Refuse(ClaimsPrincipal caller, Ulid pluginId, Guid userId);
}

public interface IPluginOfflineWrites
{
    /// <summary>Whether offline mode is on and how long a bundle stays good.</summary>
    (bool Enabled, int BundleValidityDays) Mode();

    PluginWrite SetMode(bool enabled, int bundleValidityDays);
}
