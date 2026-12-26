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

using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.PluginSdk;

/// <summary>What a repository offers this server for one plugin, the same on every page and notice.</summary>
public sealed record PluginOffer(string Channel, PluginVersionEntry? Newest, bool UpdateAvailable)
{
    public static PluginOffer Of(
        PluginRepositoryEntry entry,
        string chosenChannel,
        string? installedVersion
    )
    {
        string channel = OfferedChannel(entry, chosenChannel);

        return new(
            channel,
            PluginVersionRules.Newest(entry, channel),
            PluginVersionRules.UpdateFor(entry, installedVersion, channel) is not null
        );
    }

    // A listing shared as a beta has no stable build, so beta is the only channel it offers.
    private static string OfferedChannel(PluginRepositoryEntry entry, string chosenChannel)
    {
        bool onlyBeta =
            PluginVersionRules.Newest(entry, chosenChannel) is null
            && PluginVersionRules.Newest(entry, PluginChannels.Beta) is not null;

        return onlyBeta switch
        {
            true => PluginChannels.Beta,
            false => chosenChannel,
        };
    }
}
