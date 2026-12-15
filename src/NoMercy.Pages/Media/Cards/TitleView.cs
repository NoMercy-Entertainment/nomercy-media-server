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

using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using static NoMercy.Pages.Media.Cards.HeadOptional;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The head of a movie or show page: the facts of today's GET /movie/{id} and GET /tv/{id}, with the like and watch list buttons.</summary>
public static class TitleView
{
    public static NMInfoHead ToInfoHead(PageCard card, TitleHeadFacts facts, bool liked, bool onWatchList)
    {
        Uri link = new(card.Link, UriKind.Relative);
        NMInfoHead head = new NMInfoHead()
            .WithMediaId(card.Id)
            .WithTitle(card.Title)
            .WithLink(card.Link)
            .WithYear(facts.Year)
            .WithDuration(facts.DurationSeconds)
            .WithVoteAverage(facts.VoteAverage)
            .WithWatched(facts.Watched)
            .WithFavorite(liked)
            .WithWatchlist(onWatchList)
            .WithExternalIds(new InfoHeadIds(facts.ImdbId, facts.TvdbId))
            .WithActions(TitleActions.Like(link, liked), TitleActions.WatchList(link, onWatchList));

        return WithLists(WithImages(head, card, facts), facts);
    }

    private static NMInfoHead WithImages(NMInfoHead head, PageCard card, TitleHeadFacts facts)
    {
        head = Set(head, card.Overview, (own, value) => own.WithOverview(value));
        head = Set(head, card.Poster, (own, value) => own.WithPoster(value));
        head = Set(head, card.Backdrop, (own, value) => own.WithBackdrop(value));
        head = Set(head, card.Logo, (own, value) => own.WithLogo(value));

        return Set(head, facts.Certification, (own, value) => own.WithCertification(value));
    }

    private static NMInfoHead WithLists(NMInfoHead head, TitleHeadFacts facts) =>
        head.WithGenres([.. facts.Genres.Select(tag => new InfoHeadGenre(Id(tag), tag.Name))])
            .WithKeywords([.. facts.Keywords.Select(tag => new InfoHeadKeyword(Id(tag), tag.Name))])
            .WithVideos(
                [
                    .. facts.Videos.Select(video => new InfoHeadVideo(
                        video.Src,
                        video.Type,
                        video.Name,
                        video.Site
                    )),
                ]
            )
            .WithBackdrops([.. facts.Backdrops.Select(src => new InfoHeadImage(src))])
            .WithWatchProviders(
                [
                    .. facts.Providers.Select(provider => new InfoHeadProvider(
                        provider.ProviderId.ToString(),
                        provider.Name,
                        provider.Type,
                        provider.CountryCode,
                        provider.Logo,
                        provider.Link
                    )),
                ]
            )
            .WithCompanies(
                [.. facts.Companies.Select(tag => new InfoHeadCompany(Id(tag), tag.Name, tag.Image))]
            )
            .WithNetworks(
                [.. facts.Networks.Select(tag => new InfoHeadNetwork(Id(tag), tag.Name, tag.Image))]
            )
            .WithCreators(
                [
                    .. facts.Creators.Select(tag => new InfoHeadCreator(
                        Id(tag),
                        tag.Name,
                        tag.Image,
                        $"/person/{tag.Id}"
                    )),
                ]
            );

    private static string Id(HeadTag tag) => tag.Id.ToString();
}
