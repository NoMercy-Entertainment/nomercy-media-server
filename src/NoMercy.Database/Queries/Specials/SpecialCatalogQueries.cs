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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Database.Queries.Specials;

/// <summary>What the special routes and pages read: cards, detail, playlist, and the admin lists.</summary>
public sealed class SpecialCatalogQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<Special>> GetSpecialsAsync(
        Guid userId,
        string language,
        int take,
        int page,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<Special> all = context.Specials.AsNoTracking().AsSplitQuery();
        List<Special> specials = await InShelfOrder(
                WithMovieCertification(WithPlayableFiles(all), "US")
            )
            .Skip(page * take)
            .Take(take)
            .ToListAsync(ct);

        return specials;
    }

    public async Task<List<SpecialCardDto>> GetSpecialCardsAsync(
        Guid userId,
        string language,
        int take,
        int page,
        CancellationToken ct = default
    )
    {
        // The plain cards read the US certification, the same as the item cards with country US.
        return await GetSpecialItemCardsAsync(userId, language, "US", take, page, ct);
    }

    public async Task<List<SpecialCardDto>> GetSpecialItemCardsAsync(
        Guid userId,
        string language,
        string country,
        int take = 1,
        int page = 0,
        CancellationToken ct = default
    )
    {
        // Callers run this next to other queries, so it owns its context.
        await using MediaContext db = await contextFactory.CreateDbContextAsync(ct);
        return await InShelfOrder(PlayableSpecials(db))
            .Skip(page * take)
            .Take(take)
            .Select(special => new SpecialCardDto
            {
                Id = special.Id,
                Title = special.Title.OrEmpty(),
                TitleSort = special.TitleSort ?? special.Title.OrEmpty(),
                Overview = special.Overview,
                Poster = special.Poster,
                Backdrop = special.Backdrop,
                Logo = special.Logo,
                ColorPalette = special._colorPalette,
                CreatedAt = special.CreatedAt,
                NumberOfItems = special.Items.Count,
                HaveMovies = special.Items.Count(i =>
                    i.Movie != null && i.Movie.VideoFiles.Any(v => v.Folder != null)
                ),
                HaveEpisodes = special.Items.Count(i =>
                    i.Episode != null && i.Episode.VideoFiles.Any(v => v.Folder != null)
                ),
                CertificationRating = special
                    .Items.Where(i => i.Movie != null)
                    .SelectMany(i => i.Movie!.CertificationMovies)
                    .Where(cm =>
                        cm.Certification.Iso31661 == "US" || cm.Certification.Iso31661 == country
                    )
                    .Select(cm => cm.Certification.Rating)
                    .FirstOrDefault(),
                CertificationCountry = special
                    .Items.Where(i => i.Movie != null)
                    .SelectMany(i => i.Movie!.CertificationMovies)
                    .Where(cm =>
                        cm.Certification.Iso31661 == "US" || cm.Certification.Iso31661 == country
                    )
                    .Select(cm => cm.Certification.Iso31661)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);
    }

    public async Task<SpecialDetailDto?> GetSpecialDetailAsync(
        Guid userId,
        Ulid id,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Specials.AsNoTracking()
            .AsSplitQuery()
            .Where(special => special.Id == id)
            .Select(special => new SpecialDetailDto
            {
                Id = special.Id,
                Title = special.Title.OrEmpty(),
                TitleSort = special.TitleSort ?? special.Title.OrEmpty(),
                Overview = special.Overview,
                Backdrop = special.Backdrop,
                Logo = special.Logo,
                Poster = special.Poster,
                ColorPalette = special._colorPalette.OrEmpty(),
                Favorite = special.SpecialUser.Any(su => su.UserId == userId),
                Watchlist = special.WatchListItems.Any(w => w.UserId == userId),
                NumberOfItems = special.Items.Count,
                HaveMovies = special.Items.Count(i =>
                    i.Movie != null && i.Movie.VideoFiles.Any(v => v.Folder != null)
                ),
                HaveEpisodes = special.Items.Count(i =>
                    i.Episode != null && i.Episode.VideoFiles.Any(v => v.Folder != null)
                ),
                Items = special
                    .Items.OrderBy(i => i.Order)
                    .ThenBy(i => i.Id)
                    .Select(i => new SpecialItemRefDto
                    {
                        MovieId = i.MovieId,
                        EpisodeId = i.EpisodeId,
                        TvId = i.Episode != null ? i.Episode.TvId : 0,
                    })
                    .ToList(),
            })
            .FirstOrDefaultAsync(ct);
    }

    public static async Task<List<SpecialMovieProjection>> GetSpecialMovieProjectionsAsync(
        MediaContext ctx,
        Guid userId,
        IEnumerable<int> movieIds,
        string country,
        CancellationToken ct = default
    )
    {
        List<int> ids = movieIds.ToList();
        if (ids.Count == 0)
            return [];

        // Scalar fields only — no nested .ToList()/.ToArray() to avoid SQLite APPLY
        List<SpecialMovieProjection> movies = await ctx
            .Movies.AsNoTracking()
            .Where(movie => ids.Contains(movie.Id))
            .Select(movie => new SpecialMovieProjection
            {
                Id = movie.Id,
                Title = movie.Title,
                Overview = movie.Overview,
                Backdrop = movie.Backdrop,
                Poster = movie.Poster,
                ColorPalette = movie._colorPalette.OrEmpty(),
                ReleaseDate = movie.ReleaseDate,
                Runtime = movie.Runtime,
                VoteAverage = movie.VoteAverage,
                Video = movie.Video,
                Logo = movie
                    .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                    .Select(i => i.FilePath)
                    .FirstOrDefault(),
                VideoFileCount = movie.VideoFiles.Count(v => v.Folder != null),
                CertificationRating = movie
                    .CertificationMovies.Where(cm =>
                        cm.Certification.Iso31661 == country || cm.Certification.Iso31661 == "US"
                    )
                    .Select(cm => cm.Certification.Rating)
                    .FirstOrDefault(),
                CertificationCountry = movie
                    .CertificationMovies.Where(cm =>
                        cm.Certification.Iso31661 == country || cm.Certification.Iso31661 == "US"
                    )
                    .Select(cm => cm.Certification.Iso31661)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        if (movies.Count == 0)
            return movies;

        ILookup<int, SpecialGenreProjection> genresLookup = (
            await ctx
                .Movies.AsNoTracking()
                .Where(m => ids.Contains(m.Id))
                .SelectMany(
                    m => m.GenreMovies,
                    (m, gm) =>
                        new
                        {
                            MovieId = m.Id,
                            Id = gm.GenreId,
                            gm.Genre.Name,
                        }
                )
                .ToListAsync(ct)
        ).ToLookup(x => x.MovieId, x => new SpecialGenreProjection { Id = x.Id, Name = x.Name });

        var rawImages = await ctx
            .Movies.AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .SelectMany(
                m => m.Images,
                (m, i) =>
                    new
                    {
                        MovieId = m.Id,
                        i.Id,
                        i.Site,
                        i.FilePath,
                        Width = i.Width ?? 0,
                        i.Type,
                        Height = i.Height ?? 0,
                        i.Iso6391,
                        VoteAverage = i.VoteAverage ?? 0,
                        VoteCount = i.VoteCount ?? 0,
                        ColorPalette = i._colorPalette,
                    }
            )
            .Where(i =>
                (i.Type == "backdrop" || i.Type == "poster")
                && (i.Iso6391 == "en" || i.Iso6391 == null)
            )
            .ToListAsync(ct);

        Dictionary<int, List<SpecialImageProjection>> backdropsByMovie = rawImages
            .Where(i => i.Type == "backdrop")
            .GroupBy(i => i.MovieId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderByDescending(i => i.VoteAverage)
                        .ThenBy(i => i.Id)
                        .Take(2)
                        .Select(i => new SpecialImageProjection
                        {
                            Id = i.Id,
                            Site = i.Site,
                            FilePath = i.FilePath,
                            Width = i.Width,
                            Type = i.Type,
                            Height = i.Height,
                            Iso6391 = i.Iso6391,
                            VoteAverage = i.VoteAverage,
                            VoteCount = i.VoteCount,
                            ColorPalette = i.ColorPalette,
                        })
                        .ToList()
            );

        Dictionary<int, List<SpecialImageProjection>> postersByMovie = rawImages
            .Where(i => i.Type == "poster")
            .GroupBy(i => i.MovieId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderByDescending(i => i.VoteAverage)
                        .ThenBy(i => i.Id)
                        .Take(2)
                        .Select(i => new SpecialImageProjection
                        {
                            Id = i.Id,
                            Site = i.Site,
                            FilePath = i.FilePath,
                            Width = i.Width,
                            Type = i.Type,
                            Height = i.Height,
                            Iso6391 = i.Iso6391,
                            VoteAverage = i.VoteAverage,
                            VoteCount = i.VoteCount,
                            ColorPalette = i.ColorPalette,
                        })
                        .ToList()
            );

        ILookup<int, SpecialCastProjection> castLookup = (
            await ctx
                .Movies.AsNoTracking()
                .Where(m => ids.Contains(m.Id))
                .SelectMany(
                    m => m.Cast,
                    (m, c) =>
                        new
                        {
                            MovieId = m.Id,
                            PersonId = c.Person.Id,
                            PersonName = c.Person.Name,
                            PersonProfile = c.Person.Profile,
                            PersonKnownForDepartment = c.Person.KnownForDepartment,
                            PersonColorPalette = c.Person._colorPalette,
                            PersonDeathDay = c.Person.DeathDay,
                            PersonGender = c.Person.Gender,
                            c.Role.Character,
                            c.Role.Order,
                        }
                )
                .ToListAsync(ct)
        )
            .GroupBy(x => x.MovieId)
            .SelectMany(
                g => g.OrderBy(x => x.Order).Take(15),
                (g, x) =>
                    new
                    {
                        g.Key,
                        Cast = new SpecialCastProjection
                        {
                            PersonId = x.PersonId,
                            PersonName = x.PersonName,
                            PersonProfile = x.PersonProfile,
                            PersonKnownForDepartment = x.PersonKnownForDepartment,
                            PersonColorPalette = x.PersonColorPalette,
                            PersonDeathDay = x.PersonDeathDay,
                            PersonGender = x.PersonGender,
                            Character = x.Character,
                            Order = x.Order,
                        },
                    }
            )
            .ToLookup(x => x.Key, x => x.Cast);

        ILookup<int, SpecialCrewProjection> crewLookup = (
            await ctx
                .Movies.AsNoTracking()
                .Where(m => ids.Contains(m.Id))
                .SelectMany(
                    m => m.Crew,
                    (m, c) =>
                        new
                        {
                            MovieId = m.Id,
                            PersonId = c.Person.Id,
                            PersonName = c.Person.Name,
                            PersonProfile = c.Person.Profile,
                            PersonKnownForDepartment = c.Person.KnownForDepartment,
                            PersonColorPalette = c.Person._colorPalette,
                            PersonDeathDay = c.Person.DeathDay,
                            PersonGender = c.Person.Gender,
                            c.Job.Task,
                            c.Job.Order,
                        }
                )
                .ToListAsync(ct)
        )
            .GroupBy(x => x.MovieId)
            .SelectMany(
                g => g.OrderBy(x => x.Order).Take(15),
                (g, x) =>
                    new
                    {
                        g.Key,
                        Crew = new SpecialCrewProjection
                        {
                            PersonId = x.PersonId,
                            PersonName = x.PersonName,
                            PersonProfile = x.PersonProfile,
                            PersonKnownForDepartment = x.PersonKnownForDepartment,
                            PersonColorPalette = x.PersonColorPalette,
                            PersonDeathDay = x.PersonDeathDay,
                            PersonGender = x.PersonGender,
                            Task = x.Task,
                            Order = x.Order,
                        },
                    }
            )
            .ToLookup(x => x.Key, x => x.Crew);

        foreach (SpecialMovieProjection movie in movies)
        {
            movie.Genres = genresLookup[movie.Id].ToList();
            movie.Backdrops = backdropsByMovie.GetValueOrDefault(movie.Id, []);
            movie.Posters = postersByMovie.GetValueOrDefault(movie.Id, []);
            movie.Cast = castLookup[movie.Id].ToList();
            movie.Crew = crewLookup[movie.Id].ToList();
        }

        return movies;
    }

    public static async Task<List<SpecialTvProjection>> GetSpecialTvProjectionsAsync(
        MediaContext ctx,
        Guid userId,
        IEnumerable<int> tvIds,
        string country,
        CancellationToken ct = default
    )
    {
        List<int> ids = tvIds.ToList();
        if (ids.Count == 0)
            return [];

        // Scalar fields only — no nested .ToList()/.ToArray() to avoid SQLite APPLY
        List<SpecialTvProjection> tvs = await ctx
            .Tvs.AsNoTracking()
            .Where(tv => ids.Contains(tv.Id))
            .Select(tv => new SpecialTvProjection
            {
                Id = tv.Id,
                Title = tv.Title,
                Overview = tv.Overview,
                Backdrop = tv.Backdrop,
                Poster = tv.Poster,
                ColorPalette = tv._colorPalette.OrEmpty(),
                FirstAirDate = tv.FirstAirDate,
                Duration = tv.Duration,
                VoteAverage = tv.VoteAverage,
                Trailer = tv.Trailer,
                Logo = tv
                    .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                    .Select(i => i.FilePath)
                    .FirstOrDefault(),
                NumberOfEpisodes = tv.Episodes.Count(e => e.SeasonNumber > 0),
                HaveEpisodes = tv.Episodes.Count(e => e.SeasonNumber > 0 && e.VideoFiles.Any()),
                CertificationRating = tv
                    .CertificationTvs.Where(ct2 =>
                        ct2.Certification.Iso31661 == country || ct2.Certification.Iso31661 == "US"
                    )
                    .Select(ct2 => ct2.Certification.Rating)
                    .FirstOrDefault(),
                CertificationCountry = tv
                    .CertificationTvs.Where(ct2 =>
                        ct2.Certification.Iso31661 == country || ct2.Certification.Iso31661 == "US"
                    )
                    .Select(ct2 => ct2.Certification.Iso31661)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        if (tvs.Count == 0)
            return tvs;

        var allEpisodes = await ctx
            .Tvs.AsNoTracking()
            .Where(tv => ids.Contains(tv.Id))
            .SelectMany(
                tv => tv.Episodes,
                (tv, e) =>
                    new
                    {
                        TvId = tv.Id,
                        EpisodeId = e.Id,
                        e.SeasonNumber,
                        Duration = e.VideoFiles.Select(vf => vf.Duration).FirstOrDefault(),
                    }
            )
            .ToListAsync(ct);

        Dictionary<int, int[]> episodeIdsByTv = allEpisodes
            .GroupBy(x => x.TvId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.EpisodeId).ToArray());

        Dictionary<int, List<string?>> episodeDurationsByTv = allEpisodes
            .Where(x => x.SeasonNumber > 0)
            .GroupBy(x => x.TvId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Duration).ToList());

        ILookup<int, SpecialGenreProjection> genresLookup = (
            await ctx
                .Tvs.AsNoTracking()
                .Where(tv => ids.Contains(tv.Id))
                .SelectMany(
                    tv => tv.GenreTvs,
                    (tv, gt) =>
                        new
                        {
                            TvId = tv.Id,
                            Id = gt.GenreId,
                            gt.Genre.Name,
                        }
                )
                .ToListAsync(ct)
        ).ToLookup(x => x.TvId, x => new SpecialGenreProjection { Id = x.Id, Name = x.Name });

        var rawImages = await ctx
            .Tvs.AsNoTracking()
            .Where(tv => ids.Contains(tv.Id))
            .SelectMany(
                tv => tv.Images,
                (tv, i) =>
                    new
                    {
                        TvId = tv.Id,
                        i.Id,
                        i.Site,
                        i.FilePath,
                        Width = i.Width ?? 0,
                        i.Type,
                        Height = i.Height ?? 0,
                        i.Iso6391,
                        VoteAverage = i.VoteAverage ?? 0,
                        VoteCount = i.VoteCount ?? 0,
                        ColorPalette = i._colorPalette,
                    }
            )
            .Where(i =>
                (i.Type == "backdrop" || i.Type == "poster")
                && (i.Iso6391 == "en" || i.Iso6391 == null)
            )
            .ToListAsync(ct);

        Dictionary<int, List<SpecialImageProjection>> backdropsByTv = rawImages
            .Where(i => i.Type == "backdrop")
            .GroupBy(i => i.TvId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderByDescending(i => i.VoteAverage)
                        .ThenBy(i => i.Id)
                        .Take(2)
                        .Select(i => new SpecialImageProjection
                        {
                            Id = i.Id,
                            Site = i.Site,
                            FilePath = i.FilePath,
                            Width = i.Width,
                            Type = i.Type,
                            Height = i.Height,
                            Iso6391 = i.Iso6391,
                            VoteAverage = i.VoteAverage,
                            VoteCount = i.VoteCount,
                            ColorPalette = i.ColorPalette,
                        })
                        .ToList()
            );

        Dictionary<int, List<SpecialImageProjection>> postersByTv = rawImages
            .Where(i => i.Type == "poster")
            .GroupBy(i => i.TvId)
            .ToDictionary(
                g => g.Key,
                g =>
                    g.OrderByDescending(i => i.VoteAverage)
                        .ThenBy(i => i.Id)
                        .Take(2)
                        .Select(i => new SpecialImageProjection
                        {
                            Id = i.Id,
                            Site = i.Site,
                            FilePath = i.FilePath,
                            Width = i.Width,
                            Type = i.Type,
                            Height = i.Height,
                            Iso6391 = i.Iso6391,
                            VoteAverage = i.VoteAverage,
                            VoteCount = i.VoteCount,
                            ColorPalette = i.ColorPalette,
                        })
                        .ToList()
            );

        ILookup<int, SpecialCastProjection> castLookup = (
            await ctx
                .Tvs.AsNoTracking()
                .Where(tv => ids.Contains(tv.Id))
                .SelectMany(
                    tv => tv.Cast,
                    (tv, c) =>
                        new
                        {
                            TvId = tv.Id,
                            PersonId = c.Person.Id,
                            PersonName = c.Person.Name,
                            PersonProfile = c.Person.Profile,
                            PersonKnownForDepartment = c.Person.KnownForDepartment,
                            PersonColorPalette = c.Person._colorPalette,
                            PersonDeathDay = c.Person.DeathDay,
                            PersonGender = c.Person.Gender,
                            c.Role.Character,
                            c.Role.Order,
                        }
                )
                .ToListAsync(ct)
        )
            .GroupBy(x => x.TvId)
            .SelectMany(
                g => g.OrderBy(x => x.Order).Take(15),
                (g, x) =>
                    new
                    {
                        g.Key,
                        Cast = new SpecialCastProjection
                        {
                            PersonId = x.PersonId,
                            PersonName = x.PersonName,
                            PersonProfile = x.PersonProfile,
                            PersonKnownForDepartment = x.PersonKnownForDepartment,
                            PersonColorPalette = x.PersonColorPalette,
                            PersonDeathDay = x.PersonDeathDay,
                            PersonGender = x.PersonGender,
                            Character = x.Character,
                            Order = x.Order,
                        },
                    }
            )
            .ToLookup(x => x.Key, x => x.Cast);

        ILookup<int, SpecialCrewProjection> crewLookup = (
            await ctx
                .Tvs.AsNoTracking()
                .Where(tv => ids.Contains(tv.Id))
                .SelectMany(
                    tv => tv.Crew,
                    (tv, c) =>
                        new
                        {
                            TvId = tv.Id,
                            PersonId = c.Person.Id,
                            PersonName = c.Person.Name,
                            PersonProfile = c.Person.Profile,
                            PersonKnownForDepartment = c.Person.KnownForDepartment,
                            PersonColorPalette = c.Person._colorPalette,
                            PersonDeathDay = c.Person.DeathDay,
                            PersonGender = c.Person.Gender,
                            c.Job.Task,
                            c.Job.Order,
                        }
                )
                .ToListAsync(ct)
        )
            .GroupBy(x => x.TvId)
            .SelectMany(
                g => g.OrderBy(x => x.Order).Take(15),
                (g, x) =>
                    new
                    {
                        g.Key,
                        Crew = new SpecialCrewProjection
                        {
                            PersonId = x.PersonId,
                            PersonName = x.PersonName,
                            PersonProfile = x.PersonProfile,
                            PersonKnownForDepartment = x.PersonKnownForDepartment,
                            PersonColorPalette = x.PersonColorPalette,
                            PersonDeathDay = x.PersonDeathDay,
                            PersonGender = x.PersonGender,
                            Task = x.Task,
                            Order = x.Order,
                        },
                    }
            )
            .ToLookup(x => x.Key, x => x.Crew);

        foreach (SpecialTvProjection tv in tvs)
        {
            tv.EpisodeIds = episodeIdsByTv.GetValueOrDefault(tv.Id, []);
            tv.EpisodeDurations = episodeDurationsByTv.GetValueOrDefault(tv.Id, []);
            tv.Genres = genresLookup[tv.Id].ToList();
            tv.Backdrops = backdropsByTv.GetValueOrDefault(tv.Id, []);
            tv.Posters = postersByTv.GetValueOrDefault(tv.Id, []);
            tv.Cast = castLookup[tv.Id].ToList();
            tv.Crew = crewLookup[tv.Id].ToList();
        }

        return tvs;
    }

    public async Task<Special?> GetSpecialAsync(
        Guid userId,
        Ulid id,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await WithFilesAndUser(OneSpecial(context, id), userId).FirstOrDefaultAsync(ct);
    }

    public async Task<Special?> GetSpecialWithTvAsync(
        Guid userId,
        Ulid id,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<Special> withShow = OneSpecial(context, id)
            .Include(special => special.Items.OrderBy(specialItem => specialItem.Order))
                .ThenInclude(specialItem => specialItem.Episode)
                    .ThenInclude(episode => episode!.Tv);

        return await WithFilesAndUser(withShow, userId).FirstOrDefaultAsync(ct);
    }

    private static IQueryable<Special> OneSpecial(MediaContext context, Ulid id) =>
        context.Specials.AsNoTracking().AsSplitQuery().Where(special => special.Id == id);

    // The movie files and the episode files, each with this user's play data, and the user's row.
    private static IQueryable<Special> WithFilesAndUser(IQueryable<Special> query, Guid userId) =>
        query
            .Include(special => special.Items.OrderBy(specialItem => specialItem.Order))
                .ThenInclude(specialItem => specialItem.Movie)
                    .ThenInclude(movie => movie!.VideoFiles)
                        .ThenInclude(file =>
                            file.UserData.Where(data => data.UserId.Equals(userId))
                        )
            .Include(special => special.Items.OrderBy(specialItem => specialItem.Order))
                .ThenInclude(specialItem => specialItem.Episode)
                    .ThenInclude(episode => episode!.VideoFiles)
                        .ThenInclude(file =>
                            file.UserData.Where(data => data.UserId.Equals(userId))
                        )
            .Include(special => special.SpecialUser.Where(row => row.UserId.Equals(userId)));

    private static readonly Func<
        MediaContext,
        Guid,
        Ulid,
        Task<Special?>
    > GetSpecialAvailableQuery = EF.CompileAsyncQuery(
        (MediaContext mediaContext, Guid userId, Ulid id) =>
            mediaContext
                .Specials.AsNoTracking()
                .Where(special => special.Id == id)
                .Include(special => special.Items)
                    .ThenInclude(specialItem => specialItem.Movie)
                        .ThenInclude(movie => movie!.VideoFiles)
                            .ThenInclude(file => file.UserData)
                .Include(special => special.Items)
                    .ThenInclude(specialItem => specialItem.Episode)
                        .ThenInclude(episode => episode!.VideoFiles)
                            .ThenInclude(file => file.UserData)
                .FirstOrDefault()
    );

    public async Task<Special?> GetSpecialAvailableAsync(Guid userId, Ulid id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await GetSpecialAvailableQuery(context, userId, id);
    }

    public async Task<List<Special>> GetSpecialItems(
        Guid userId,
        string? language,
        string country,
        int take = 1,
        int page = 0,
        CancellationToken ct = default
    )
    {
        await using MediaContext db = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<Special> specials = db
            .Specials.AsNoTracking()
            .AsSplitQuery()
            .Include(special => special.SpecialUser.Where(su => su.UserId == userId))
            .Include(special => special.WatchListItems.Where(w => w.UserId == userId));

        return await InShelfOrder(WithMovieCertification(WithPlayableFiles(specials), country))
            .Skip(page * take)
            .Take(take)
            .ToListAsync(ct);
    }

    // The movie files and episode files that sit in a library folder.
    private static IQueryable<Special> WithPlayableFiles(IQueryable<Special> query) =>
        query
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m => m!.VideoFiles.Where(v => v.Folder != null))
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.VideoFiles.Where(v => v.Folder != null));

    // A special that holds at least one movie or episode with a file in a library folder.
    private static IQueryable<Special> PlayableSpecials(MediaContext context) =>
        context
            .Specials.AsNoTracking()
            .AsSingleQuery()
            .Where(special =>
                special.Items.Any(item =>
                    (item.Movie != null && item.Movie.VideoFiles.Any(v => v.Folder != null))
                    || (item.Episode != null && item.Episode.VideoFiles.Any(v => v.Folder != null))
                )
            );

    private static IQueryable<Special> InShelfOrder(IQueryable<Special> query) =>
        query
            .OrderBy(special => special.Order)
            .ThenBy(special => special.TitleSort)
            .ThenBy(special => special.Id);

    // The first US or local certification of each movie.
    private static IQueryable<Special> WithMovieCertification(
        IQueryable<Special> query,
        string country
    ) =>
        query
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m =>
                        m!
                            .CertificationMovies.Where(c =>
                                c.Certification.Iso31661 == "US"
                                || c.Certification.Iso31661 == country
                            )
                            .OrderBy(c => c.CertificationId)
                            .Take(1)
                    )
                        .ThenInclude(c => c.Certification);

    public async Task<Special?> GetSpecialPlaylistAsync(
        Guid userId,
        Ulid id,
        string language,
        string country,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Specials.AsNoTracking()
            .AsSplitQuery()
            .Where(special => special.Id == id)
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m => m!.Translations.Where(t => t.Iso6391 == language))
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m =>
                        m!
                            .Images.Where(i => i.Type == "logo")
                            .OrderByDescending(i => i.VoteAverage)
                            .ThenBy(i => i.Id)
                            .Take(1)
                    )
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m => m!.VideoFiles.Where(v => v.Folder != null))
                        .ThenInclude(v => v.Metadata)
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m => m!.VideoFiles.Where(v => v.Folder != null))
                        .ThenInclude(v =>
                            v.UserData.Where(ud => ud.UserId == userId && ud.Type == "specials")
                        )
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m => m!.MovieUser.Where(mu => mu.UserId == userId))
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
                    .ThenInclude(m =>
                        m!
                            .CertificationMovies.Where(c =>
                                c.Certification.Iso31661 == "US"
                                || c.Certification.Iso31661 == country
                            )
                            .OrderBy(c => c.CertificationId)
                            .Take(1)
                    )
                        .ThenInclude(c => c.Certification)
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Season)
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Translations.Where(t => t.Iso6391 == language))
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e =>
                        e!
                            .Images.Where(i => i.Type == "logo")
                            .OrderByDescending(i => i.VoteAverage)
                            .ThenBy(i => i.Id)
                            .Take(1)
                    )
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.VideoFiles.Where(v => v.Folder != null))
                        .ThenInclude(v => v.Metadata)
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.VideoFiles.Where(v => v.Folder != null))
                        .ThenInclude(v => v.UserData.Where(ud => ud.UserId == userId))
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Tv)
                        .ThenInclude(tv => tv.Translations.Where(t => t.Iso6391 == language))
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Tv)
                        .ThenInclude(tv =>
                            tv.Images.Where(i => i.Type == "logo")
                                .OrderByDescending(i => i.VoteAverage)
                                .ThenBy(i => i.Id)
                                .Take(1)
                        )
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Tv)
                        .ThenInclude(tv => tv.TvUser.Where(tu => tu.UserId == userId))
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(e => e!.Tv)
                        .ThenInclude(tv =>
                            tv.CertificationTvs.Where(c =>
                                    c.Certification.Iso31661 == "US"
                                    || c.Certification.Iso31661 == country
                                )
                                .OrderBy(c => c.CertificationId)
                                .Take(1)
                        )
                            .ThenInclude(c => c.Certification)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<SpecialItemProjections> GetSpecialItemProjectionsAsync(
        Guid userId,
        IEnumerable<int> movieIds,
        IEnumerable<int> tvIds,
        string country,
        CancellationToken ct = default
    )
    {
        // Movies and TVs run on separate contexts so the two queries can execute
        // in parallel without sharing a (non-thread-safe) DbContext.
        Task<List<SpecialMovieProjection>> moviesTask = Task.Run(
            async () =>
            {
                await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
                return await GetSpecialMovieProjectionsAsync(ctx, userId, movieIds, country, ct);
            },
            ct
        );

        Task<List<SpecialTvProjection>> tvsTask = Task.Run(
            async () =>
            {
                await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
                return await GetSpecialTvProjectionsAsync(ctx, userId, tvIds, country, ct);
            },
            ct
        );

        await Task.WhenAll([moviesTask, tvsTask]);

        return new(moviesTask.Result, tvsTask.Result);
    }

    public async Task<List<Special>> GetAllSpecialsAdminAsync(CancellationToken ct = default)
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        return await InShelfOrder(ctx.Specials.AsNoTracking()).ToListAsync(ct);
    }

    public async Task<Special?> GetSpecialByIdAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context
            .Specials.AsNoTracking()
            .Where(special => special.Id == id)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<List<Special>> GetAllSpecialsSortableAsync(CancellationToken ct = default)
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        return await ctx.Specials.AsNoTracking().ToListAsync(ct);
    }

    public async Task<List<Special>> GetAllSpecialsForRescanAsync(CancellationToken ct = default)
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        return await InShelfOrder(SpecialsWithRescanTargets(ctx)).ToListAsync(ct);
    }

    public async Task<Special?> GetSpecialForRescanAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        return await SpecialsWithRescanTargets(ctx)
            .FirstOrDefaultAsync(special => special.Id == id, ct);
    }

    /// <summary>
    /// A file rescan is addressed per movie and per show, so a special's items are loaded
    /// with the movie, or the episode's show, that carries the library to rescan in.
    /// </summary>
    private static IQueryable<Special> SpecialsWithRescanTargets(MediaContext ctx) =>
        ctx
            .Specials.AsNoTracking()
            .Include(special => special.Items)
                .ThenInclude(item => item.Movie)
            .Include(special => special.Items)
                .ThenInclude(item => item.Episode)
                    .ThenInclude(episode => episode!.Tv);

    public async Task<List<SpecialItem>> GetSpecialItemsAdminAsync(
        Ulid id,
        CancellationToken ct = default
    )
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        return await ctx
            .SpecialItems.AsNoTracking()
            .Where(si => si.SpecialId == id)
            .Include(si => si.Movie)
                .ThenInclude(m => m!.VideoFiles)
            .Include(si => si.Episode)
                .ThenInclude(e => e!.Tv)
            .Include(si => si.Episode)
                .ThenInclude(e => e!.VideoFiles)
            .OrderBy(si => si.Order)
            .ToListAsync(ct);
    }

    public async Task<List<Movie>> SearchMoviesAsync(
        string query,
        int take,
        CancellationToken ct = default
    )
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        string normalized = query.ToLower();
        return await ctx
            .Movies.AsNoTracking()
            .Where(m => m.Title.ToLower().Contains(normalized))
            .Include(m => m.VideoFiles)
            .OrderBy(m => m.Title)
            .ThenBy(m => m.Id)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<List<Episode>> SearchEpisodesAsync(
        string query,
        int take,
        CancellationToken ct = default
    )
    {
        await using MediaContext ctx = await contextFactory.CreateDbContextAsync(ct);
        string normalized = query.ToLower();
        return await ctx
            .Episodes.AsNoTracking()
            .Where(e =>
                (e.Title != null && e.Title.ToLower().Contains(normalized))
                || e.Tv.Title.ToLower().Contains(normalized)
            )
            .Include(e => e.Tv)
            .Include(e => e.VideoFiles)
            .OrderBy(e => e.Tv.Title)
            .ThenBy(e => e.SeasonNumber)
            .ThenBy(e => e.EpisodeNumber)
            .Take(take)
            .ToListAsync(ct);
    }
}
