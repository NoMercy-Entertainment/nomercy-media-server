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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>What the profile edit form sends: the plain fields and one JSON text for each section the old screen edits.</summary>
public sealed record EncoderProfileForm(
    string? Name,
    string? Description,
    string? Author,
    string? Tags,
    IReadOnlyDictionary<string, string> Sections
);

/// <summary>The form side of the profile edit page: the effective sections to show and the save of the edited ones.</summary>
public interface IEncoderProfileForms
{
    /// <summary>The section names the form edits, in the order the old screen lists them.</summary>
    static readonly IReadOnlyList<string> SectionNames =
        ["Video", "Audio", "Subtitles", "Ladder", "HlsDerivatives", "SubtitleAcquisition"];

    /// <summary>The effective JSON of each section, after the parent chain is merged. Null when no such profile exists.</summary>
    Task<IReadOnlyDictionary<string, string>?> Sections(Ulid id, CancellationToken ct);

    /// <summary>Merges the edited sections into the effective profile and stores it the way the old update route does.</summary>
    Task<WriteResult<bool>> Save(Ulid id, EncoderProfileForm form, CancellationToken ct);
}
