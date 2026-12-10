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
/// One filter of the activity feed. The kit's NMSelect takes options as text only, and a
/// filter needs the id it sends apart from the name it shows, so each option is a value and a label.
/// </summary>
public sealed class NMActivityFilter : Component<NMActivityFilter>
{
    public override string Type => "NMActivityFilter";

    /// <summary>The feed request field the chosen value goes into: user_id, device_id or category.</summary>
    public string Name { get; private set; } = string.Empty;

    public IReadOnlyList<ActivityFilterOption> Options { get; private set; } = [];

    /// <summary>The value of the chosen option; null shows everything.</summary>
    public string? Selected { get; private set; }

    /// <summary>What a choice runs, with { name: value } as its values: it asks the feed again.</summary>
    public ActionData? Action { get; private set; }

    public NMActivityFilter Asking(UiAction feed) => With(() => Action = feed.Action);

    public static NMActivityFilter For(
        string name,
        IReadOnlyList<ActivityFilterOption> options,
        string? selected
    ) => new NMActivityFilter().WithId(name).Filled(name, options, selected);

    private NMActivityFilter Filled(
        string name,
        IReadOnlyList<ActivityFilterOption> options,
        string? selected
    ) =>
        With(() =>
        {
            Name = name;
            Options = options;
            Selected = selected;
        });
}

/// <summary>What the filter sends, and what it shows (a raw key for a category; the client words it).</summary>
public sealed record ActivityFilterOption(string Value, string Label);
