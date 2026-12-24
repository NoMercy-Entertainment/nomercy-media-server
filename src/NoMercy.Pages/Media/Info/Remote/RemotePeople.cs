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
using NoMercy.Database.Queries.People;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.People;
using TmdbGender = NoMercy.Database.Models.People.TmdbGender;

namespace NoMercy.Pages.Media.Info.Remote;

/// <summary>A person as TMDB knows them: all their credits, also of titles the server does not hold.</summary>
public sealed class RemotePeople(IPersonMetadataProvider metadata, Viewer viewer)
{
    private const string PersonKind = "person";

    /// <summary>The person, or null when TMDB does not know them or does not answer.</summary>
    public async Task<PersonRecord?> FindAsync(int id, CancellationToken ct) =>
        await RemoteRead.TryAsync(PersonKind, id, () => metadata.GetPersonAsync(id, ct), ct) switch
        {
            null => null,
            { } person => RecordOf(person),
        };

    private PersonRecord RecordOf(TmdbPersonAppends person) =>
        new(
            Facts: FactsOf(person),
            IsAdult: person.Adult,
            Gender: (TmdbGender)person.TmdbGender,
            Pictures: [.. person.Images.Profiles.Select(image => image.FilePath).OfType<string>()],
            Credits:
            [
                .. CreditsOf(person.CombinedCredits)
                    .OrderByDescending(credit => credit.Released?.Year ?? 0),
            ]
        );

    // The id columns hold the same JSON as the provider sends, so one reader serves both.
    private PersonFacts FactsOf(TmdbPersonAppends person) =>
        new(
            Id: person.Id,
            Name: person.Name,
            Biography: BiographyOf(person),
            BirthDay: person.BirthDay,
            DeathDay: person.DeathDay,
            PlaceOfBirth: person.PlaceOfBirth,
            Profile: person.ProfilePath,
            KnownForDepartment: person.KnownForDepartment,
            ColorPalette: null,
            ExternalIdsJson: JsonConvert.SerializeObject(person.ExternalIds)
        );

    private string? BiographyOf(TmdbPersonAppends person) =>
        person
            .Translations.Translations.FirstOrDefault(translation =>
                translation.Iso31661 == viewer.Country
            )
            ?.TmdbPersonTranslationData.Overview.OrWhenEmpty(person.Biography)
        ?? person.Biography;

    private static IEnumerable<PersonCredit> CreditsOf(TmdbPersonCredits credits) =>
        credits
            .Cast.Select(credit => CreditOf(credit, credit.Character, isActing: true))
            .Concat(credits.Crew.Select(credit => CreditOf(credit, credit.Job, isActing: false)));

    private static PersonCredit CreditOf(TmdbPersonCredit credit, string? role, bool isActing) =>
        new()
        {
            CreditId = credit.CreditId,
            Kind = credit.MediaType,
            TitleId = credit.Id,
            Title = (credit.Title ?? credit.Name).OrEmpty(),
            IsActing = isActing,
            IsAdult = credit.Adult,
            Role = role,
            Released = credit.ReleaseDate ?? credit.FirstAirDate,
            Episodes = credit.EpisodeCount,
            Poster = credit.PosterPath,
            Backdrop = credit.BackdropPath,
            Fame = credit.VoteCount,
        };
}
