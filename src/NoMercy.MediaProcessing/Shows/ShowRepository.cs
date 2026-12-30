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
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Imports;
using NoMercy.Database.Queries.Recommendations;
using NoMercy.Database.Queries.TvShows;
using NoMercy.MediaProcessing.Common;
using NoMercy.Providers.TMDB.Models.TV;

namespace NoMercy.MediaProcessing.Shows;

public class ShowRepository(MediaContext context) : TitleImportRepository(context), IShowRepository
{
    public async Task AddAsync(Tv tv, bool folderDateIsReal) =>
        await TvImportEdits.AddAsync(Context, tv, folderDateIsReal);

    public async Task Remove(int id) => await TitleImportRemoval.RemoveShowAsync(Context, id);

    public async Task LinkToLibrary(Library library, Tv tv, string? addedBy = null) =>
        await TvImportLibraryEdits.LinkToLibrary(Context, library, tv, addedBy);

    public Task<Library?> GetLibraryByTypeAsync(string type) =>
        TvImportLibraryEdits.GetLibraryByTypeAsync(Context, type);

    public Task<Library?> GetLibraryByIdAsync(Ulid id) =>
        TvImportLibraryEdits.GetLibraryByIdAsync(Context, id);

    public Task<Ulid?> GetCurrentLibraryIdAsync(int tvId) =>
        TvImportLibraryEdits.GetCurrentLibraryIdAsync(Context, tvId);

    public async Task<bool> EnsureFiledUnderLibraryTypeAsync(int tvId, string libraryType) =>
        await TvImportLibraryEdits.EnsureFiledUnderLibraryTypeAsync(Context, tvId, libraryType);

    public Task StoreAlternativeTitles(IEnumerable<AlternativeTitle> alternativeTitles) =>
        TvImportMetadataEdits.StoreAlternativeTitles(Context, alternativeTitles);

    public Task StoreTranslations(IEnumerable<Translation> translations) =>
        ImportedTranslationEdits.StoreShowAsync(Context, translations);

    public IEnumerable<CertificationTv> GetCertificationTvs(
        TmdbTvShowAppends tv,
        IEnumerable<CertificationCriteria> certificationCriteria
    ) =>
        TitleImportEdits
            .Certifications(Context)
            .Where(certification =>
                certificationCriteria.Any(criteria =>
                    criteria.Iso31661 == certification.Iso31661
                    && criteria.Certification == certification.Rating
                )
            )
            .Select(certification => new CertificationTv
            {
                CertificationId = certification.Id,
                TvId = tv.Id,
            });

    public Task StoreContentRatings(IEnumerable<CertificationTv> certifications) =>
        TvImportMetadataEdits.StoreContentRatings(Context, certifications);

    public Task StoreSimilar(IEnumerable<Similar> similar) =>
        RelatedTitleImportEdits.StoreShowSimilarAsync(Context, similar);

    public Task StoreRecommendations(IEnumerable<Recommendation> recommendations) =>
        RelatedTitleImportEdits.StoreShowRecommendationsAsync(Context, recommendations);

    public Task StoreVideos(IEnumerable<Media> videos) =>
        ImportedTitleArtworkEdits.StoreShowVideosAsync(Context, videos);

    public Task StoreImages(IEnumerable<Image> images) =>
        ImportedTitleArtworkEdits.StoreShowImagesAsync(Context, images);

    public Task StoreKeywords(IEnumerable<Keyword> keywords) =>
        TitleImportEdits.StoreKeywords(Context, keywords.ToArray());

    public Task LinkKeywordsToTv(IEnumerable<KeywordTv> keywordTvs) =>
        TvImportMetadataEdits.LinkKeywordsToTv(Context, keywordTvs);

    public Task StoreGenres(IEnumerable<GenreTv> genreTvs) =>
        TvImportMetadataEdits.StoreGenres(Context, genreTvs);

    public Task StoreAnimeThemes(IEnumerable<AnimeThemeTv> animeThemeTvs) =>
        TvImportAnimeEdits.StoreAnimeThemes(Context, animeThemeTvs);

    public Task StoreAnimeDemographics(IEnumerable<AnimeDemographicTv> animeDemographicTvs) =>
        TvImportAnimeEdits.StoreAnimeDemographics(Context, animeDemographicTvs);

    public async Task StoreAnimeSeason(int tvId, int year, string quarter) =>
        await TvImportAnimeEdits.StoreAnimeSeason(Context, tvId, year, quarter);

    public Task<bool> HasAnimeThemesAsync(int tvId) =>
        TvImportAnimeEdits.HasAnimeThemesAsync(Context, tvId);

    public Task<bool> HasAnimeDemographicsAsync(int tvId) =>
        TvImportAnimeEdits.HasAnimeDemographicsAsync(Context, tvId);

    public async Task StoreNetworks(IEnumerable<Network> networks) =>
        await TvImportProviderEdits.StoreNetworks(Context, networks);

    public async Task StoreNetworkTvs(IEnumerable<NetworkTv> networkTvs) =>
        await TvImportProviderEdits.StoreNetworkTvs(Context, networkTvs);

    public Task StoreCompanyTvs(List<CompanyTv> companyTvs) =>
        TvImportProviderEdits.StoreCompanyTvs(Context, companyTvs);

    public async Task StoreWatchProviderMedias(List<WatchProviderMedia> watchProviderMedias) =>
        await WatchProviderImportEdits.StoreShowLinksAsync(Context, watchProviderMedias);
}
