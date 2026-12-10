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

namespace NoMercy.Api.Components;

/// <summary>
/// Stand-in for the kit's music card until the kit lane ships it; delete this file then.
/// The fields follow the agreed card: what it is, its name, cover, colors, link and track count.
/// </summary>
public sealed class NMMusicCard : Component<NMMusicCard>
{
    public override string Type => "NMMusicCard";

    public string? Kind { get; private set; }
    public Text? Title { get; private set; }
    public Text? Subtitle { get; private set; }
    public string? Cover { get; private set; }
    public string? ColorPalette { get; private set; }
    public string? Link { get; private set; }
    public int? NumberOfItems { get; private set; }

    public NMMusicCard WithKind(string value) => With(() => Kind = value);

    public NMMusicCard WithTitle(Text value) => With(() => Title = value);

    public NMMusicCard WithSubtitle(Text value) => With(() => Subtitle = value);

    public NMMusicCard WithCover(string value) => With(() => Cover = value);

    public NMMusicCard WithColorPalette(string value) => With(() => ColorPalette = value);

    public NMMusicCard WithLink(string value) => With(() => Link = value);

    public NMMusicCard WithNumberOfItems(int value) => With(() => NumberOfItems = value);
}
