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

namespace NoMercy.Database.Queries.Titles;

/// <summary>The lists of a head: tags by id, trailers, backdrops and providers.</summary>
internal static class TitleHeadLists
{
    private const string TrailerType = "Trailer";
    private const string BackdropType = "backdrop";

    public static IQueryable<HeadTag> Genres(MediaContext context, bool isShow, int id) =>
        isShow switch
        {
            true => context
                .GenreTv.Where(link => link.TvId == id)
                .Select(link => new HeadTag(link.GenreId, link.Genre.Name, null)),
            false => context
                .GenreMovie.Where(link => link.MovieId == id)
                .Select(link => new HeadTag(link.GenreId, link.Genre.Name, null)),
        };

    public static IQueryable<HeadTag> Keywords(MediaContext context, bool isShow, int id) =>
        isShow switch
        {
            true => context
                .KeywordTv.Where(link => link.TvId == id)
                .Select(link => new HeadTag(link.KeywordId, link.Keyword.Name, null)),
            false => context
                .KeywordMovie.Where(link => link.MovieId == id)
                .Select(link => new HeadTag(link.KeywordId, link.Keyword.Name, null)),
        };

    public static IQueryable<HeadTag> Companies(MediaContext context, bool isShow, int id) =>
        isShow switch
        {
            true => context
                .CompanyTv.Where(link => link.TvId == id)
                .Select(link => new HeadTag(link.CompanyId, link.Company.Name, link.Company.Logo)),
            false => context
                .CompanyMovie.Where(link => link.MovieId == id)
                .Select(link => new HeadTag(link.CompanyId, link.Company.Name, link.Company.Logo)),
        };

    public static IQueryable<HeadTag> Networks(MediaContext context, int id) =>
        context
            .NetworkTv.Where(link => link.TvId == id)
            .Select(link => new HeadTag(link.NetworkId, link.Network.Name, link.Network.Logo));

    public static IQueryable<HeadTag> Creators(MediaContext context, int id) =>
        context
            .Creators.Where(link => link.TvId == id)
            .Select(link => new HeadTag(link.PersonId, link.Person.Name, link.Person.Profile));

    /// <summary>The first person of the title with this job task, by the order of their job.</summary>
    public static async Task<List<HeadTag>> CrewOf(
        MediaContext context,
        bool isShow,
        int id,
        string task,
        CancellationToken ct
    )
    {
        List<HeadTag> rows = await context
            .Crews.Where(crew =>
                crew.Job.Task == task && (isShow ? crew.TvId == id : crew.MovieId == id)
            )
            .OrderBy(crew => crew.Job.Order)
            .ThenBy(crew => crew.Id)
            .Select(crew => new HeadTag(crew.PersonId, crew.Person.Name, crew.Person.Profile))
            .Take(1)
            .AsNoTracking()
            .ToListAsync(ct);

        return rows;
    }

    /// <summary>The tags by id, so the order never changes.</summary>
    public static async Task<List<HeadTag>> Listed(IQueryable<HeadTag> tags, CancellationToken ct)
    {
        List<HeadTag> rows = await tags.AsNoTracking().ToListAsync(ct);

        return [.. rows.OrderBy(tag => tag.Id)];
    }

    /// <summary>The first rating of the country, by the order of the stored ratings.</summary>
    public static Task<string?> Certification(
        MediaContext context,
        bool isShow,
        int id,
        string country,
        CancellationToken ct
    )
    {
        IQueryable<Models.Common.Certification> ratings = isShow switch
        {
            true => context
                .CertificationTv.Where(link => link.TvId == id)
                .Select(link => link.Certification),
            false => context
                .CertificationMovie.Where(link => link.MovieId == id)
                .Select(link => link.Certification),
        };

        return ratings
            .Where(rating => rating.Iso31661 == country || rating.Iso31661 == "US")
            .OrderBy(rating => rating.Iso31661 == country ? 0 : 1)
            .ThenBy(rating => rating.Order)
            .Select(rating => rating.Rating)
            .FirstOrDefaultAsync(ct);
    }

    public static Task<List<HeadVideo>> Videos(
        MediaContext context,
        bool isShow,
        int id,
        CancellationToken ct
    ) =>
        context
            .Medias.Where(media =>
                media.Type == TrailerType && (isShow ? media.TvId == id : media.MovieId == id)
            )
            .OrderBy(media => media.Id)
            .Select(media => new HeadVideo(media.Src, media.Type, media.Name, media.Site))
            .AsNoTracking()
            .ToListAsync(ct);

    public static Task<List<string>> Backdrops(
        MediaContext context,
        bool isShow,
        int id,
        CancellationToken ct
    ) =>
        Ranked(context, isShow, id, BackdropType)
            .Select(image => image.FilePath)
            .AsNoTracking()
            .ToListAsync(ct);

    /// <summary>The first backdrop without a language: the picture the info page draws behind the title.</summary>
    public static Task<string?> UntaggedBackdrop(
        MediaContext context,
        bool isShow,
        int id,
        CancellationToken ct
    ) =>
        context
            .Images.Where(image =>
                image.Type == BackdropType
                && image.Iso6391 == null
                && (isShow ? image.TvId == id : image.MovieId == id)
            )
            .OrderBy(image => image.Id)
            .Select(image => image.FilePath)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

    /// <summary>The images of one type of a title, best vote first.</summary>
    public static IQueryable<Models.Media.Image> Ranked(
        MediaContext context,
        bool isShow,
        int id,
        string type
    ) =>
        context
            .Images.Where(image =>
                image.Type == type && (isShow ? image.TvId == id : image.MovieId == id)
            )
            .OrderByDescending(image => image.VoteAverage)
            .ThenBy(image => image.Id);

    public static Task<List<HeadProvider>> Providers(
        MediaContext context,
        bool isShow,
        int id,
        CancellationToken ct
    ) =>
        context
            .WatchProviderMedia.Where(media => isShow ? media.TvId == id : media.MovieId == id)
            .OrderBy(media => media.WatchProvider.DisplayPriority)
            .ThenBy(media => media.WatchProviderId)
            .Select(media => new HeadProvider(
                media.WatchProviderId,
                media.WatchProvider.Name,
                media.ProviderType,
                media.CountryCode,
                media.WatchProvider.Logo,
                media.Link
            ))
            .AsNoTracking()
            .ToListAsync(ct);
}
