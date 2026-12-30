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

using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.MediaProcessing.People;

public class PersonRepository(MediaContext context, ILogger<PersonRepository> logger)
    : IPersonRepository
{
    public Task Store(IEnumerable<Person> people) => PersonImportEdits.Store(context, people);

    public Task StoreTranslationsAsync(IEnumerable<Translation> translations) =>
        ImportedTranslationEdits.StorePersonAsync(context, translations);

    public Task StoreImagesAsync(IEnumerable<Image> images) =>
        ImportedTitleArtworkEdits.StorePersonImagesAsync(context, images);

    public Task StoreCast(IEnumerable<Cast> cast, Type type)
    {
        Cast[] rows = cast.ToArray();
        if (type == Type.Episode)
        {
            rows = FilterEpisodes(rows, credit => credit.EpisodeId);
            if (rows.Length == 0)
                return Task.CompletedTask;
        }

        Role[] roles = PersonCreditImportEdits.FindRoles(context, rows);
        foreach (Cast credit in rows)
            credit.RoleId = roles.First(role => role.CreditId == credit.CreditId).Id;

        return PersonCreditImportEdits.StoreCastAsync(context, rows, CreditScope(type));
    }

    public async Task StoreCrew(IEnumerable<Crew> crew, Type type)
    {
        Crew[] rows = crew.ToArray();
        if (type == Type.Episode)
        {
            rows = FilterEpisodes(rows, credit => credit.EpisodeId);
            if (rows.Length == 0)
                return;
        }

        Crew[] keyedCrew = AttachJobs(rows);
        if (keyedCrew.Length == 0)
            return;

        try
        {
            await PersonCreditImportEdits.StoreCrewAsync(context, keyedCrew, CreditScope(type));
        }
        catch (Exception exception)
        {
            logger.LogError(exception.Message);
        }
    }

    private Crew[] AttachJobs(Crew[] rows)
    {
        Job[] jobs = PersonCreditImportEdits.FindJobs(context, rows);
        List<Crew> keyed = [];
        foreach (Crew member in rows)
        {
            Job? job = jobs.FirstOrDefault(job => job.CreditId == member.CreditId);
            if (job is null)
                continue;

            member.JobId = job.Id;
            keyed.Add(member);
        }

        if (keyed.Count < rows.Length)
            logger.LogWarning(
                "{Count} crew credits had no stored job and were skipped",
                rows.Length - keyed.Count
            );

        return keyed.ToArray();
    }

    private TCredit[] FilterEpisodes<TCredit>(TCredit[] rows, Func<TCredit, int?> episodeId)
    {
        int[] ids = EpisodeImportQueries.ExistingIds(context, id =>
            rows.Any(row => episodeId(row) == id)
        );
        return rows.Where(row => episodeId(row) is int id && ids.Contains(id)).ToArray();
    }

    private static CreditOwner CreditScope(Type type) =>
        type switch
        {
            Type.Movie => CreditOwner.Movie,
            Type.TvShow => CreditOwner.Show,
            Type.Season => CreditOwner.Season,
            Type.Episode => CreditOwner.Episode,
            _ => CreditOwner.Unknown,
        };

    public Task StoreCreatorAsync(Creator creator) =>
        PersonImportEdits.StoreCreatorAsync(context, creator);

    public Task StoreGuestStarsAsync(IEnumerable<GuestStar> guestStars) =>
        PersonImportEdits.StoreGuestStarsAsync(context, guestStars);

    public Task StoreRoles(IEnumerable<Role> roles) => PersonImportEdits.StoreRoles(context, roles);

    public Task StoreJobs(IEnumerable<Job> jobs) => PersonImportEdits.StoreJobs(context, jobs);

    public async Task StoreAggregateCreditsAsync(
        IEnumerable<Cast> cast,
        IEnumerable<Crew> crew,
        Type type
    )
    {
        await StoreAggregateCastAsync(cast, type);
        await StoreAggregateCrewAsync(crew, type);
    }

    public Task StoreAggregateCastAsync(IEnumerable<Cast> cast, Type type)
    {
        return StoreCast(cast, type);
    }

    public Task StoreAggregateCrewAsync(IEnumerable<Crew> crew, Type type)
    {
        return StoreCrew(crew, type);
    }

    public async Task RemoveAggregateCreditsAsync(int tvId) =>
        await PersonCreditImportEdits.RemoveShowCreditsAsync(context, tvId);

    public List<int> GetIds() => PersonImportEdits.GetIds(context);
}
