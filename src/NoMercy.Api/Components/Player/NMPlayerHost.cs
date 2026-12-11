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

using Newtonsoft.Json;
using NoMercy.Rune;

namespace NoMercy.Api.Components.Player;

/// <summary>What the host plays: the kind of title and its id (SPEC 12.2). The app builds its own playlist from it.</summary>
public sealed record PlayerItem(string Type, string Id);

// Stand-in for the kit's NMPlayerHost; delete this file when the kit ships it.
public sealed class NMPlayerHost : Component<NMPlayerHost>
{
    public override string Type => "NMPlayerHost";

    public string? Kind { get; private set; }
    public PlayerItem? Item { get; private set; }

    /// <summary>Where playback starts, in seconds. The spec names it start_at_s on the wire.</summary>
    [JsonProperty("start_at_s")]
    public double? StartAtS { get; private set; }
    public string? Mode { get; private set; }
    public bool? Autoplay { get; private set; }
    public PlayerSetup? Setup { get; private set; }

    public NMPlayerHost WithKind(string value) => With(() => Kind = value);

    public NMPlayerHost WithItem(PlayerItem value) => With(() => Item = value);

    public NMPlayerHost WithStartAt(double seconds) => With(() => StartAtS = seconds);

    public NMPlayerHost WithMode(string value) => With(() => Mode = value);

    public NMPlayerHost WithAutoplay(bool value) => With(() => Autoplay = value);

    public NMPlayerHost WithSetup(PlayerSetup value) => With(() => Setup = value);
}
