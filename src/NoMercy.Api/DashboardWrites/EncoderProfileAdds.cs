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
using NoMercy.Data.Services;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Encoder.Errors;
using NoMercy.Encoder.Profiles;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Creates, clones, imports and validates encoding profiles; the old profile routes call the same code.</summary>
public sealed class EncoderProfileAdds(
    EncoderProfileService service,
    EncodingPresetQueries presetQueries,
    EncodingPresetEdits presetEdits,
    IProfileSignatureVerifier verifier,
    IProfileValidator validator
) : IEncoderProfileAdds
{
    public const string ProfileJsonMissing = "profile_json is required";

    public async Task<WriteResult<Ulid>> Create(
        NewEncoderProfile profile,
        Guid userId,
        CancellationToken ct
    )
    {
        EncoderProfileService.CreateResult result = await service.CreateAsync(
            profile.Name,
            profile.ProfileJson,
            profile.Description,
            profile.Author,
            profile.Tags,
            profile.ParentId,
            userId
        );

        return result.Saved switch
        {
            { } saved => WriteResult<Ulid>.Done(saved.Id, "Profile created"),
            _ => Refused(result.IsConflict, result.ErrorMessage!),
        };
    }

    public async Task<WriteResult<Ulid>> Clone(
        Ulid parentId,
        string? name,
        string? description,
        CancellationToken ct
    )
    {
        EncodingPreset? parent = await presetQueries.GetByIdAsync(parentId);
        if (parent is null)
            return WriteResult<Ulid>.Refused(WriteStatus.NotFound, "Parent preset not found.");
        if (string.IsNullOrWhiteSpace(name))
            return WriteResult<Ulid>.Refused(WriteStatus.BadRequest, "Name required.");

        EncodingPreset clone = new()
        {
            Id = Ulid.NewUlid(),
            Name = name,
            Description = description,
            ProfileJson = "{}",
            ParentPresetId = parent.Id,
            IsBuiltIn = false,
            Source = "db",
        };
        await presetEdits.CreateAsync(clone);
        return WriteResult<Ulid>.Done(clone.Id, "Profile cloned");
    }

    public async Task<WriteResult<Ulid>> Import(
        string? profileJson,
        string? url,
        bool trustUnsigned,
        Guid userId,
        CancellationToken ct
    )
    {
        EncoderProfileService.ImportResult result = await service.ImportAsync(
            profileJson,
            url,
            trustUnsigned,
            verifier,
            userId,
            ct
        );

        if (result.ValidationError is { } invalid)
            return WriteResult<Ulid>.Refused(WriteStatus.Unprocessable, FirstProblem(invalid));

        return result.Saved switch
        {
            { } saved => WriteResult<Ulid>.Done(saved.Id, $"Imported {saved.Name}"),
            _ => Refused(result.IsConflict, result.ErrorMessage ?? "Import failed"),
        };
    }

    public ValidationEnvelope Validate(string? profileJson)
    {
        if (string.IsNullOrWhiteSpace(profileJson))
            return Problem(
                ProfileJsonMissing,
                "Supply the full profile JSON in the profile_json field."
            );

        EncodingProfile? profile;
        try
        {
            profile = JsonConvert.DeserializeObject<EncodingProfile>(profileJson);
        }
        catch (JsonException ex)
        {
            return Problem(
                $"Profile JSON is malformed: {ex.Message}",
                "Fix the JSON syntax error and resubmit."
            );
        }

        return profile switch
        {
            null => Problem(
                "Profile JSON deserialized to null — check the outer object is present",
                "Ensure the JSON root is an object, not null or an array."
            ),
            _ => validator.ValidateAsEnvelope(profile),
        };
    }

    private static ValidationEnvelope Problem(string message, string hint) =>
        ValidationEnvelope.FromRules([
            new(
                EncoderRuleId.ProfileNameMissing,
                EncoderRuleSeverity.Error,
                "profile_json",
                message,
                hint
            ),
        ]);

    private static string FirstProblem(ValidationEnvelope envelope) =>
        envelope.Errors.FirstOrDefault()?.Message ?? "The profile is not valid";

    private static WriteResult<Ulid> Refused(bool conflict, string message) =>
        WriteResult<Ulid>.Refused(
            conflict switch
            {
                true => WriteStatus.Conflict,
                false => WriteStatus.BadRequest,
            },
            message
        );
}
