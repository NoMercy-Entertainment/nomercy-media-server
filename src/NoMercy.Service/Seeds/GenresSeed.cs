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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Seeds;
using NoMercy.Database.Queries.Settings;
using NoMercy.NmSystem;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Providers.TMDB.Client;
using Serilog.Events;

namespace NoMercy.Service.Seeds;

public static class GenresSeed
{
    private const string MissKeyPrefix = ConfigurationBookkeeping.GenreTranslationMissPrefix;

    public static async Task Init(this MediaContext dbContext, AppDbContext? appDbContext = null)
    {
        bool ownsAppDb = appDbContext is null;
        appDbContext ??= new();
        try
        {
            await Seed(dbContext, appDbContext);
        }
        finally
        {
            if (ownsAppDb)
                await appDbContext.DisposeAsync();
        }
    }

    private static async Task Seed(MediaContext dbContext, AppDbContext appDbContext)
    {
        bool hasGenres = await CatalogSeedQueries.HasGenreRowsAsync(dbContext);
        List<Language> languages = await CatalogSeedQueries.TranslationLanguagesAsync(dbContext);
        List<int> genreIds = await CatalogSeedQueries.GenreIdsAsync(dbContext);
        List<Translation> existingTranslations = await CatalogSeedQueries.TranslationsAsync(
            dbContext
        );
        HashSet<string> knownMisses = (
            await SeedSettings.KeysAsync(appDbContext, MissKeyPrefix)
        ).ToHashSet();
        List<Language> missingLanguages = hasGenres switch
        {
            true => languages
                .Where(language => !knownMisses.Contains(MissKeyPrefix + language.Iso6391))
                .Where(language =>
                    genreIds.Any(genreId =>
                        !existingTranslations.Any(translation =>
                            translation.GenreId == genreId
                            && translation.Iso6391 == language.Iso6391
                        )
                    )
                )
                .ToList(),
            false => languages,
        };
        if (hasGenres && missingLanguages.Count == 0)
            return;

        Logger.Setup("Adding Genres", LogEventLevel.Verbose);

        TmdbMovieClient tmdbMovieClient = new();
        TmdbTvClient tmdbTvClient = new();

        if (!hasGenres)
        {
            try
            {
                List<Genre> genres = [];
                List<Genre>? movieGenres = (await tmdbMovieClient.Genres())
                    ?.Genres.Select(genre => new Genre
                    {
                        Id = genre.Id,
                        Name = genre.Name.OrEmpty(),
                    })
                    .ToList();
                genres.AddRange(movieGenres ?? []);

                List<Genre>? tvGenres = (await tmdbTvClient.Genres())
                    ?.Genres.Select(genre => new Genre
                    {
                        Id = genre.Id,
                        Name = genre.Name.OrEmpty(),
                    })
                    .ToList();
                genres.AddRange(tvGenres ?? []);

                await CatalogSeedQueries.StoreGenreRowsAsync(dbContext, genres);
            }
            catch (Exception e)
            {
                Logger.Setup($"Genres seed failed: {e.Message}", LogEventLevel.Warning);
            }
        }

        if (missingLanguages.Count > 0)
        {
            try
            {
                ConcurrentBag<Translation> translations = [];
                ConcurrentBag<string> misses = [];

                await Parallel.ForEachAsync(
                    missingLanguages,
                    SystemParallelism.Options,
                    async (language, _) =>
                    {
                        Logger.Setup(
                            $"Adding Genres for {language.EnglishName}",
                            LogEventLevel.Verbose
                        );

                        int added = 0;
                        bool bothAnswered = true;
                        IEnumerable<Translation>? mg = (
                            await tmdbMovieClient.Genres(language.Iso6391)
                        )
                            ?.Genres.Where(g => g.Name != null)
                            .Select(genre => new Translation
                            {
                                GenreId = genre.Id,
                                Name = genre.Name.OrEmpty(),
                                Iso6391 = language.Iso6391,
                            });

                        if (mg != null)
                        {
                            foreach (Translation translation in mg)
                            {
                                translations.Add(translation);
                                added++;
                            }
                        }
                        else
                            bothAnswered = false;

                        IEnumerable<Translation>? tg = (await tmdbTvClient.Genres(language.Iso6391))
                            ?.Genres.Where(g => g.Name != null)
                            .Select(genre => new Translation
                            {
                                GenreId = genre.Id,
                                Name = genre.Name.OrEmpty(),
                                Iso6391 = language.Iso6391,
                            });

                        if (tg != null)
                        {
                            foreach (Translation translation in tg)
                            {
                                translations.Add(translation);
                                added++;
                            }
                        }
                        else
                            bothAnswered = false;

                        // TMDB answered both lists and has no translation for this language:
                        // remember the miss so the next boot does not ask again.
                        if (bothAnswered && added == 0)
                            misses.Add(language.Iso6391);
                    }
                );

                await RememberMisses(appDbContext, misses);

                Logger.Setup(
                    $"Adding {translations.Count} genre translations",
                    LogEventLevel.Verbose
                );

                await CatalogSeedQueries.StoreTranslationsAsync(dbContext, translations);
            }
            catch (Exception e)
            {
                Logger.Setup($"Genres seed failed: {e.Message}", LogEventLevel.Warning);
            }
        }
    }

    private static async Task RememberMisses(AppDbContext dbContext, IEnumerable<string> iso)
    {
        foreach (string code in iso.Distinct())
        {
            string key = MissKeyPrefix + code;
            if (await SeedSettings.ContainsAsync(dbContext, key))
                continue;
            SeedSettings.Add(dbContext, key, "1");
        }

        await dbContext.SaveChangesAsync();
    }
}
