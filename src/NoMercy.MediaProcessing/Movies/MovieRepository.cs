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

using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Recommendations;
using NoMercy.MediaProcessing.Common;
using NoMercy.Providers.TMDB.Models.Movies;

namespace NoMercy.MediaProcessing.Movies;

public class MovieRepository(MediaContext context)
    : TitleImportRepository(context),
        IMovieRepository
{
    public async Task Add(Movie movie, bool folderDateIsReal) =>
        await MovieImportEdits.Add(Context, movie, folderDateIsReal);

    public async Task Remove(int id) => await TitleImportRemoval.RemoveMovieAsync(Context, id);

    public Task LinkToLibrary(Library library, Movie movie) =>
        MovieImportEdits.LinkToLibrary(Context, library, movie);

    public Task StoreAlternativeTitles(IEnumerable<AlternativeTitle> alternativeTitles) =>
        MovieImportMetadataEdits.StoreAlternativeTitles(Context, alternativeTitles);

    public Task StoreTranslations(IEnumerable<Translation> translations) =>
        ImportedTranslationEdits.StoreMovieAsync(Context, translations);

    public IEnumerable<CertificationMovie> GetCertificationMovies(
        TmdbMovieAppends movie,
        IEnumerable<CertificationCriteria> certificationCriteria
    )
    {
        return TitleImportEdits
            .Certifications(Context)
            .Where(c =>
                certificationCriteria.Any(cc =>
                    cc.Iso31661 == c.Iso31661 && cc.Certification == c.Rating
                )
            )
            .Select(c => new CertificationMovie { CertificationId = c.Id, MovieId = movie.Id });
    }

    public Task StoreContentRatings(IEnumerable<CertificationMovie> certifications) =>
        MovieImportMetadataEdits.StoreContentRatings(Context, certifications);

    public Task StoreSimilar(IEnumerable<Similar> similar) =>
        RelatedTitleImportEdits.StoreMovieSimilarAsync(Context, similar);

    public Task StoreRecommendations(IEnumerable<Recommendation> recommendations) =>
        RelatedTitleImportEdits.StoreMovieRecommendationsAsync(Context, recommendations);

    public Task StoreVideos(IEnumerable<Media> videos) =>
        ImportedTitleArtworkEdits.StoreMovieVideosAsync(Context, videos);

    public Task StoreImages(IEnumerable<Image> images) =>
        ImportedTitleArtworkEdits.StoreMovieImagesAsync(Context, images);

    public Task StoreKeywords(IEnumerable<Keyword> keywords) =>
        TitleImportEdits.StoreKeywords(Context, keywords);

    public Task LinkKeywordsToMovie(IEnumerable<KeywordMovie> keywordMovies) =>
        MovieImportMetadataEdits.LinkKeywordsToMovie(Context, keywordMovies);

    public Task StoreGenres(IEnumerable<GenreMovie> genreMovies) =>
        MovieImportMetadataEdits.StoreGenres(Context, genreMovies);

    public Task StoreAnimeThemes(IEnumerable<AnimeThemeMovie> animeThemeMovies) =>
        MovieImportAnimeEdits.StoreAnimeThemes(Context, animeThemeMovies);

    public Task StoreAnimeDemographics(IEnumerable<AnimeDemographicMovie> animeDemographicMovies) =>
        MovieImportAnimeEdits.StoreAnimeDemographics(Context, animeDemographicMovies);

    public async Task StoreAnimeSeason(int movieId, int year, string quarter) =>
        await MovieImportAnimeEdits.StoreAnimeSeason(Context, movieId, year, quarter);

    public Task<bool> HasAnimeThemesAsync(int movieId) =>
        MovieImportAnimeEdits.HasAnimeThemesAsync(Context, movieId);

    public Task<bool> HasAnimeDemographicsAsync(int movieId) =>
        MovieImportAnimeEdits.HasAnimeDemographicsAsync(Context, movieId);

    public Task StoreCompanyMovies(List<CompanyMovie> companyMovies) =>
        MovieImportMetadataEdits.StoreCompanyMovies(Context, companyMovies);

    public async Task StoreWatchProviderMedias(List<WatchProviderMedia> watchProviderMedias) =>
        await WatchProviderImportEdits.StoreMovieLinksAsync(Context, watchProviderMedias);
}
