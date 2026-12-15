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
using NoMercy.Encoder.Profiles;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The profile edit form: it reads the effective sections and saves through the same update the old route runs.</summary>
public sealed class EncoderProfileFormWrites(IEncoderProfileWrites updates, MediaContext mediaContext)
    : IEncoderProfileForms
{
    public Task<IReadOnlyDictionary<string, string>?> Sections(Ulid id, CancellationToken ct)
    {
        JObject? effective = Effective(id);

        return Task.FromResult<IReadOnlyDictionary<string, string>?>(
            effective switch
            {
                null => null,
                _ => IEncoderProfileForms.SectionNames.ToDictionary(
                    name => name,
                    name => Section(effective, name)?.ToString(Formatting.Indented) ?? string.Empty
                ),
            }
        );
    }

    public async Task<WriteResult<bool>> Save(Ulid id, EncoderProfileForm form, CancellationToken ct)
    {
        JObject? effective = Effective(id);

        if (effective is null)
            return WriteResult<bool>.Refused(WriteStatus.NotFound, "Preset not found.");

        try
        {
            Merge(effective, form);
            EncodingProfile incoming = effective.ToObject<EncodingProfile>()!;
            return await updates.Update(id, incoming, form.Author, form.Tags, ct);
        }
        catch (JsonException exception)
        {
            return WriteResult<bool>.Refused(WriteStatus.BadRequest, $"A section is not valid JSON: {exception.Message}");
        }
    }

    // The profile with its parent chain merged, or null when the id is unknown.
    private JObject? Effective(Ulid id)
    {
        try
        {
            return JObject.FromObject(PresetResolver.Resolve(id, new DbPresetLookup(mediaContext)));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static JToken? Section(JObject profile, string name) =>
        profile.GetValue(name, StringComparison.OrdinalIgnoreCase);

    private static void Merge(JObject profile, EncoderProfileForm form)
    {
        if (!string.IsNullOrWhiteSpace(form.Name))
            Set(profile, nameof(EncodingProfile.Name), form.Name.Trim());

        if (form.Description is not null)
            Set(profile, nameof(EncodingProfile.Description), form.Description);

        foreach ((string name, string json) in form.Sections)
            if (!string.IsNullOrWhiteSpace(json) && IEncoderProfileForms.SectionNames.Contains(name))
                Set(profile, name, JToken.Parse(json));
    }

    private static void Set(JObject profile, string name, JToken value) =>
        profile[Section(profile, name)?.Parent switch { JProperty existing => existing.Name, _ => name }] = value;
}
