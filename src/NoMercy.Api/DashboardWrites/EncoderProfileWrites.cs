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
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Encoder.Profiles;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The encoding profile writes the dashboard runs; the old profile routes call the same code.</summary>
public sealed class EncoderProfileWrites(
    EncodingPresetQueries presetQueries,
    EncodingPresetEdits presetEdits,
    MediaContext mediaContext
) : IEncoderProfileWrites
{
    public async Task<WriteResult<bool>> Delete(Ulid id, CancellationToken ct)
    {
        (EncodingPreset? row, WriteResult<bool>? refusal) = await Open(
            id,
            "Built-in presets cannot be deleted."
        );

        if (row is null)
            return refusal!;

        if (await presetQueries.HasChildrenAsync(id, ct))
            return Refused(
                WriteStatus.BadRequest,
                "Preset has children that inherit from it; reparent or delete them first."
            );

        await presetEdits.DeleteAsync(id);
        return WriteResult<bool>.Done(true, "Profile removed");
    }

    public async Task<WriteResult<bool>> Update(
        Ulid id,
        EncodingProfile incoming,
        string? author,
        string? tags,
        CancellationToken ct
    )
    {
        (EncodingPreset? row, WriteResult<bool>? refusal) = await Open(
            id,
            "Built-in presets are read-only."
        );

        if (row is null)
            return refusal!;

        string? name = TrimmedName(incoming);
        if (name is not null && name != row.Name && await NameTaken(name, id))
            return Refused(WriteStatus.Conflict, $"A profile named '{name}' already exists.");

        string profileJson = SparseJson(row, incoming).ToString(Formatting.None);

        await presetEdits.UpdateAsync(id, preset =>
            Apply(preset, profileJson, name, incoming, author, tags)
        );
        return WriteResult<bool>.Done(true, "Profile saved");
    }

    // The preset a user may change, or the refusal that says why not.
    private async Task<(EncodingPreset? Row, WriteResult<bool>? Refusal)> Open(
        Ulid id,
        string builtInMessage
    )
    {
        EncodingPreset? row = await presetQueries.GetByIdAsync(id);

        return row switch
        {
            null => (null, Refused(WriteStatus.NotFound, "Preset not found.")),
            { IsBuiltIn: true } => (null, Refused(WriteStatus.BadRequest, builtInMessage)),
            _ => (row, null),
        };
    }

    private JObject SparseJson(EncodingPreset row, EncodingProfile incoming)
    {
        if (!row.ParentPresetId.HasValue)
            return JObject.FromObject(incoming);

        EncodingProfile resolvedParent = PresetResolver.Resolve(
            row.ParentPresetId.Value,
            new DbPresetLookup(mediaContext)
        );
        return ProfileDiffer.Diff(incoming, resolvedParent);
    }

    private async Task<bool> NameTaken(string name, Ulid id)
    {
        EncodingPreset? sameName = await presetQueries.GetByNameAsync(name);
        return sameName is not null && sameName.Id != id;
    }

    private static string? TrimmedName(EncodingProfile incoming) =>
        string.IsNullOrWhiteSpace(incoming.Name) switch
        {
            true => null,
            false => incoming.Name.Trim(),
        };

    private static void Apply(
        EncodingPreset preset,
        string profileJson,
        string? name,
        EncodingProfile incoming,
        string? author,
        string? tags
    )
    {
        preset.ProfileJson = profileJson;
        preset.Name = name ?? preset.Name;
        preset.Description = incoming.Description ?? preset.Description;
        preset.Author = author ?? preset.Author;
        preset.Tags = tags ?? preset.Tags;
    }

    private static WriteResult<bool> Refused(WriteStatus status, string message) =>
        WriteResult<bool>.Refused(status, message);
}
