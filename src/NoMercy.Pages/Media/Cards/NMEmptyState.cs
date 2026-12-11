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

namespace NoMercy.Pages.Media.Cards;

/// <summary>What the page shows on a server with nothing to show yet.</summary>
public sealed class NMEmptyState : Component<NMEmptyState>
{
    public override string Type => "NMEmptyState";

    public Text? Title { get; private set; }

    public Text? Message { get; private set; }

    public string? Icon { get; private set; }

    public NMEmptyState WithTitle([System.Diagnostics.CodeAnalysis.ConstantExpected] string key) =>
        With(() => Title = new(key, null));

    public NMEmptyState WithMessage(
        [System.Diagnostics.CodeAnalysis.ConstantExpected] string key
    ) => With(() => Message = new(key, null));

    public NMEmptyState WithIcon(string icon) => With(() => Icon = icon);
}
