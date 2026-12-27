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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.People;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The person a title's answer names as its writer and as its director.</summary>
internal sealed record CrewLeads(int? Writer, int? Director);

/// <summary>One crew credit, as much of it as the choice of a lead needs.</summary>
internal sealed record CrewSeat(int PersonId, string? Task, int? Order, int? EpisodeId, int Id);

/// <summary>The lists of a head: tags by id, trailers, backdrops and providers.</summary>
internal static class TitleHeadLists
{
    public const string WriterTask = "Writer";
    public const string DirectorTask = "Director";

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
                .Select(link => link.Company)
                .Select(CompanyTag),
            false => context
                .CompanyMovie.Where(link => link.MovieId == id)
                .Select(link => link.Company)
                .Select(CompanyTag),
        };

    private static readonly Expression<Func<Company, HeadTag>> CompanyTag = company => new HeadTag(
        company.Id,
        company.Name,
        company.Logo
    )
    {
        Homepage = company.Homepage,
    };

    public static IQueryable<HeadTag> Networks(MediaContext context, int id) =>
        context
            .NetworkTv.Where(link => link.TvId == id)
            .Select(link => new HeadTag(link.NetworkId, link.Network.Name, link.Network.Logo)
            {
                Homepage = link.Network.Homepage,
            });

    public static IQueryable<HeadTag> Creators(MediaContext context, int id) =>
        context
            .Creators.Where(link => link.TvId == id)
            .Select(link => new HeadTag(link.PersonId, link.Person.Name, link.Person.Profile));

    /// <summary>The cast of a title; a show also takes the guests of its episodes.</summary>
    public static IQueryable<Cast> CastOfTitle(MediaContext context, bool isShow, int id) =>
        isShow switch
        {
            true => context
                .Casts.Where(cast => cast.TvId == id)
                .Concat(context.Casts.Where(cast => cast.Episode!.TvId == id)),
            false => context.Casts.Where(cast => cast.MovieId == id),
        };

    /// <summary>The crew of a title; a show also takes the crew of its episodes.</summary>
    public static IQueryable<Crew> CrewOfTitle(MediaContext context, bool isShow, int id) =>
        isShow switch
        {
            // Two reads in one, so each uses its own index.
            true => context
                .Crews.Where(crew => crew.TvId == id)
                .Concat(context.Crews.Where(crew => crew.Episode!.TvId == id)),
            false => context.Crews.Where(crew => crew.MovieId == id),
        };

    /// <summary>Who today's answer names: in a show each person counts once, with the job that comes first.</summary>
    public static async Task<CrewLeads> LeadsOf(
        MediaContext context,
        bool isShow,
        int id,
        CancellationToken ct
    )
    {
        List<CrewSeat> seats = await CrewOfTitle(context, isShow, id)
            .AsNoTracking()
            .Select(crew => new CrewSeat(
                crew.PersonId,
                crew.Job.Task,
                crew.Job.Order,
                crew.EpisodeId,
                crew.Id
            ))
            .ToListAsync(ct);

        IEnumerable<CrewSeat> inOrder = seats
            .OrderBy(seat => seat.Order is null)
            .ThenBy(seat => seat.Order)
            .ThenBy(seat => seat.EpisodeId is null)
            .ThenBy(seat => seat.EpisodeId)
            .ThenBy(seat => seat.Id);
        // A film's director can be its writer too.
        List<CrewSeat> people = isShow switch
        {
            true => [.. inOrder.DistinctBy(seat => seat.PersonId)],
            false => [.. inOrder],
        };

        return new(
            people.Find(seat => seat.Task == WriterTask)?.PersonId,
            people.Find(seat => seat.Task == DirectorTask)?.PersonId
        );
    }

    /// <summary>The writer and the director as tags, read together.</summary>
    public static Task<List<HeadTag>> TagsOf(
        MediaContext context,
        CrewLeads leads,
        CancellationToken ct
    ) =>
        context
            .People.Where(person => person.Id == leads.Writer || person.Id == leads.Director)
            .Select(person => new HeadTag(person.Id, person.Name, person.Profile))
            .AsNoTracking()
            .ToListAsync(ct);

    /// <summary>The tags by id, so the order never changes.</summary>
    public static async Task<List<HeadTag>> Listed(IQueryable<HeadTag> tags, CancellationToken ct)
    {
        List<HeadTag> rows = await tags.AsNoTracking().ToListAsync(ct);

        return [.. rows.OrderBy(tag => tag.Id)];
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
            .OrderByDescending(media => media.WatchProvider.DisplayPriority)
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
