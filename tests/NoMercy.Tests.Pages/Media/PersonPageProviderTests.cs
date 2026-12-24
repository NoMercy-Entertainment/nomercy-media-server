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

using Moq;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Information;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Info.Remote;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.People;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;
using TmdbGender = NoMercy.Database.Models.People.TmdbGender;
using TmdbPersonExternalIds = NoMercy.Database.Models.People.TmdbPersonExternalIds;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The person page knows all credits TMDB has, and falls back to what the server stored.</summary>
[Trait("Category", "MediaPages")]
public class PersonPageProviderTests
{
    private const int Stored = 7101;
    private const int Remote = 9100456;

    private static readonly BudgetDatabase Source = MediaPageCatalog.Catalog;

    private static TmdbPersonAppends RemotePerson(bool isAdult = false) =>
        new()
        {
            Id = Remote,
            Name = "Remy Placeholder",
            Adult = isAdult,
            TmdbGender = Providers.TMDB.Models.People.TmdbGender.NonBinary,
            Biography = "The default text.",
            ExternalIds = new TmdbPersonExternalIds { ImdbId = "nm0000000" },
            Images = new()
            {
                Profiles =
                [
                    new() { FilePath = "/one.jpg" },
                    new() { FilePath = "/two.jpg" },
                ],
            },
            CombinedCredits = new()
            {
                Cast =
                [
                    new()
                    {
                        Id = 1,
                        CreditId = "old",
                        MediaType = MediaTypes.MovieMediaType,
                        Title = "Old Film",
                        Character = "Someone",
                        ReleaseDate = new DateTime(1999, 1, 2),
                    },
                    new()
                    {
                        Id = 2,
                        CreditId = "adult",
                        Adult = true,
                        MediaType = MediaTypes.MovieMediaType,
                        Title = "Adult Film",
                        ReleaseDate = new DateTime(2001, 1, 2),
                    },
                ],
                Crew =
                [
                    new()
                    {
                        Id = 3,
                        CreditId = "new",
                        MediaType = MediaTypes.TvMediaType,
                        Name = "New Show",
                        Job = "Director",
                        EpisodeCount = 4,
                        VoteCount = 12,
                        FirstAirDate = new DateTime(2020, 1, 2),
                    },
                ],
            },
        };

    private static PersonPageProvider Provider(TmdbPersonAppends? remote, bool allowAdult = false)
    {
        Mock<IPersonMetadataProvider> metadata = new();
        metadata
            .Setup(provider =>
                provider.GetPersonAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())
            )
            .ReturnsAsync(remote);
        ViewerContexts contexts = Source.Viewing();

        return new(
            new RemotePeople(metadata.Object, contexts.Viewer),
            new PersonDetailQueries(contexts),
            Mock.Of<IServerConfiguration>(config => config.ShowAdultContent == allowAdult),
            contexts.Viewer
        );
    }

    private static async Task<PersonRecord> Found(PersonPageProvider provider, int id)
    {
        PersonRecord? person = await provider.FindAsync(id, CancellationToken.None);

        return Assert.IsType<PersonRecord>(person);
    }

    [Fact]
    public async Task RemotePerson_HasTheirPortraitsLinksAndGender()
    {
        PersonRecord person = await Found(Provider(RemotePerson()), Remote);

        Assert.Equal("Remy Placeholder", person.Facts.Name);
        Assert.Equal("The default text.", person.Facts.Biography);
        Assert.Equal("nm0000000", person.Facts.ExternalIds?.ImdbId);
        Assert.Equal(TmdbGender.NonBinary, person.Gender);
        Assert.Equal(["/one.jpg", "/two.jpg"], person.Pictures);
    }

    [Fact]
    public async Task RemoteCredits_AreNewestFirstWithoutAdultTitles()
    {
        PersonRecord person = await Found(Provider(RemotePerson()), Remote);

        Assert.Equal(["new", "old"], person.Credits.Select(credit => credit.CreditId));
        Assert.Equal(["New Show", "Old Film"], person.Credits.Select(credit => credit.Title));
        Assert.Equal(["Director", "Someone"], person.Credits.Select(credit => credit.Role));
        Assert.Equal([false, true], person.Credits.Select(credit => credit.IsActing));
        Assert.Equal([4, 0], person.Credits.Select(credit => credit.Episodes));
    }

    [Fact]
    public async Task RemoteCredits_HoldAdultTitlesWhenTheServerAllowsThem()
    {
        PersonRecord person = await Found(Provider(RemotePerson(), allowAdult: true), Remote);

        Assert.Equal(["new", "adult", "old"], person.Credits.Select(credit => credit.CreditId));
    }

    [Fact]
    public async Task Biography_IsTheOneOfTheViewersCountry()
    {
        TmdbPersonAppends remote = RemotePerson();
        remote.Translations = new()
        {
            Translations =
            [
                new()
                {
                    Iso31661 = Source.Viewing().Viewer.Country,
                    TmdbPersonTranslationData = new() { Overview = "The text of this country." },
                },
            ],
        };

        PersonRecord person = await Found(Provider(remote), Remote);

        Assert.Equal("The text of this country.", person.Facts.Biography);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task AdultPerson_ShowsOnlyWhenTheServerAllowsIt(bool allowAdult, bool isShown)
    {
        PersonPageProvider provider = Provider(RemotePerson(isAdult: true), allowAdult);

        PersonRecord? person = await provider.FindAsync(Remote, CancellationToken.None);

        Assert.Equal(isShown, person is not null);
    }

    [Fact]
    public async Task StoredPerson_IsTheAnswerWhenTmdbHasNone()
    {
        PersonRecord person = await Found(Provider(remote: null), Stored);

        Assert.Equal("Dee Placeholder", person.Facts.Name);
        Assert.Equal("Made up.", person.Facts.Biography);
        // Movie 404 is in a library the viewer may not open.
        Assert.Equal(
            ["movie/401", "tv/2001"],
            person.Credits.Where(credit => credit.IsActing).Select(PathOf).Order()
        );
        PersonCredit job = Assert.Single(person.Credits, credit => !credit.IsActing);
        Assert.Equal("movie/401", PathOf(job));
        Assert.Equal("Director", job.Role);
    }

    [Fact]
    public async Task UnknownPerson_IsNobody()
    {
        Assert.Null(await Provider(remote: null).FindAsync(Remote, CancellationToken.None));
    }

    [Fact]
    public async Task Playable_HoldsNoHiddenTitle()
    {
        PersonDetailQueries people = new(Source.Viewing());

        List<TitleCardRow> cards = await people.Playable(
            movieIds: [401, 404],
            tvIds: [2001],
            language: "en",
            CancellationToken.None
        );

        Assert.Equal([401, 2001], cards.Select(card => card.Id).Order());
    }

    private static string PathOf(PersonCredit credit) => $"{credit.Kind}/{credit.TitleId}";
}
