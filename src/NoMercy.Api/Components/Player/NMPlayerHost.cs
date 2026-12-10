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

using NoMercy.Rune;

namespace NoMercy.Api.Components.Player;

// Stand-in for the kit's NMPlayerHost; delete this file when the kit ships it.
public sealed class NMPlayerHost : Component<NMPlayerHost>
{
    public override string Type => "NMPlayerHost";

    public string? Kind { get; private set; }
    public string? Playlist { get; private set; }
    public string? Mode { get; private set; }
    public bool? Autoplay { get; private set; }
    public PlayerSetup? Setup { get; private set; }

    public NMPlayerHost WithKind(string value) => With(() => Kind = value);

    public NMPlayerHost WithPlaylist(string value) => With(() => Playlist = value);

    public NMPlayerHost WithMode(string value) => With(() => Mode = value);

    public NMPlayerHost WithAutoplay(bool value) => With(() => Autoplay = value);

    public NMPlayerHost WithSetup(PlayerSetup value) => With(() => Setup = value);
}
