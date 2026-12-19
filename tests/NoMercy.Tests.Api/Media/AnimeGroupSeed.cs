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
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Tests.Database.Queries;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// Rows for the anime theme, demographic and season pages: one library the
/// user can see, playable shows and movies in it, and groups linked to them.
/// </summary>
internal sealed class AnimeGroupSeed
{
    private readonly Ulid _library = Ulid.NewUlid();
    private readonly List<object> _rows = [];
    private int _nextShow = 1000;
    private int _nextFile = 1;

    public AnimeGroupSeed(Guid userId)
    {
        _rows.Add(new Library { Id = _library, Title = "Anime" });
        _rows.Add(new LibraryUser(_library, userId));
    }

    public AnimeGroupSeed Show(
        int id,
        string title,
        string? poster = null,
        string? palette = null
    ) => AddShow(id, title, poster, palette, _library);

    private AnimeGroupSeed AddShow(
        int id,
        string title,
        string? poster,
        string? palette,
        Ulid library
    )
    {
        _rows.Add(
            new Tv
            {
                Id = id,
                Title = title,
                TitleSort = title.ToLowerInvariant(),
                Poster = poster,
                LibraryId = library,
                _colorPalette = palette,
            }
        );
        _rows.Add(
            new Episode
            {
                Id = id,
                TvId = id,
                SeasonId = id,
                EpisodeNumber = 1,
                SeasonNumber = 1,
            }
        );
        _rows.Add(
            new VideoFile
            {
                Folder = "/anime",
                Filename = $"show-{_nextFile++}.mkv",
                HostFolder = "/media/anime",
                EpisodeId = id,
            }
        );
        return this;
    }

    /// <summary>A playable show in a library this user has no access to.</summary>
    public AnimeGroupSeed HiddenShow(int id)
    {
        Ulid hidden = Ulid.NewUlid();
        _rows.Add(new Library { Id = hidden, Title = "Hidden" });
        return AddShow(id, "Hidden", null, null, hidden);
    }

    public AnimeGroupSeed Movie(int id, string title)
    {
        _rows.Add(
            new Movie
            {
                Id = id,
                Title = title,
                TitleSort = title.ToLowerInvariant(),
                LibraryId = _library,
            }
        );
        _rows.Add(
            new VideoFile
            {
                Folder = "/anime",
                Filename = $"movie-{_nextFile++}.mkv",
                HostFolder = "/media/anime",
                MovieId = id,
            }
        );
        return this;
    }

    /// <summary>A collection of movies already added with Movie, visible to the user.</summary>
    public AnimeGroupSeed Collection(int id, string title, string titleSort, params int[] movies)
    {
        _rows.Add(
            new Collection
            {
                Id = id,
                Title = title,
                TitleSort = titleSort,
                LibraryId = _library,
            }
        );
        _rows.AddRange(
            movies.Select(movie => new CollectionMovie { CollectionId = id, MovieId = movie })
        );
        return this;
    }

    public AnimeGroupSeed Genre(int id, string name, int[] shows, int[]? movies = null)
    {
        _rows.Add(new Genre { Id = id, Name = name });
        _rows.AddRange(shows.Select(tv => new GenreTv { GenreId = id, TvId = tv }));
        _rows.AddRange(
            (movies ?? []).Select(movie => new GenreMovie { GenreId = id, MovieId = movie })
        );
        return this;
    }

    public AnimeGroupSeed Theme(int id, string name, int[] shows, int[]? movies = null)
    {
        _rows.Add(new AnimeTheme { Id = id, Name = name });
        _rows.AddRange(shows.Select(tv => new AnimeThemeTv { AnimeThemeId = id, TvId = tv }));
        _rows.AddRange(
            (movies ?? []).Select(movie => new AnimeThemeMovie
            {
                AnimeThemeId = id,
                MovieId = movie,
            })
        );
        return this;
    }

    public AnimeGroupSeed Demographic(
        int id,
        string name,
        int[] shows,
        int[]? movies = null,
        string? englishName = null
    )
    {
        _rows.Add(
            new AnimeDemographic
            {
                Id = id,
                Name = name,
                Translations = englishName switch
                {
                    null => [],
                    _ => [new Translation { Iso6391 = "en", Name = englishName }],
                },
            }
        );
        _rows.AddRange(
            shows.Select(tv => new AnimeDemographicTv { AnimeDemographicId = id, TvId = tv })
        );
        _rows.AddRange(
            (movies ?? []).Select(movie => new AnimeDemographicMovie
            {
                AnimeDemographicId = id,
                MovieId = movie,
            })
        );
        return this;
    }

    public AnimeGroupSeed Season(
        int id,
        int year,
        string quarter,
        int[] shows,
        int[]? movies = null
    )
    {
        _rows.Add(
            new AnimeSeason
            {
                Id = id,
                Year = year,
                Quarter = quarter,
            }
        );
        _rows.AddRange(shows.Select(tv => new AnimeSeasonTv { AnimeSeasonId = id, TvId = tv }));
        _rows.AddRange(
            (movies ?? []).Select(movie => new AnimeSeasonMovie
            {
                AnimeSeasonId = id,
                MovieId = movie,
            })
        );
        return this;
    }

    /// <summary>One playable show per poster, in the given order, and the ids of those shows.</summary>
    public int[] ShowsWithPosters(params string[] posters)
    {
        List<int> ids = [];
        foreach (string poster in posters)
        {
            int id = _nextShow++;
            Show(id, $"Show {id}", poster);
            ids.Add(id);
        }

        return [.. ids];
    }

    public InMemoryMedia Build() => new([.. _rows]);
}
