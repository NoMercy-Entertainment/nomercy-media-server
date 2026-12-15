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

using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Tests.Pages.Media;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Service.Dashboard;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "DashboardPages")]
public class RecommendationListPageTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-0000000000c3");

    private static Mock<IRecommendationSource> Source(string kind, int id, string type)
    {
        Mock<IRecommendationSource> source = new();
        source
            .Setup(value => value.For(Caller, kind, RecommendationsPageSettings.DefaultTake, It.IsAny<CancellationToken>()))
            .ReturnsAsync([NoMercy.Service.Dashboard.RecommendationSource.CardOf(new RecommendationDto { Id = id, Title = $"Title {id}", Type = type })]);

        return source;
    }

    private static RecommendationListPageController Page(Mock<IRecommendationSource> source, string type)
    {
        Mock<IConfigurationStore> config = new();
        ControllerContext context = PageDatabases.ContextFor(Screen.Desktop, user: Caller);
        context.RouteData = new() { Values = { ["type"] = type } };

        return new(source.Object, new(config.Object)) { ControllerContext = context };
    }

    [Theory]
    [InlineData("movies", MediaTypes.MovieMediaType, "movie", 11)]
    [InlineData("tv", MediaTypes.TvMediaType, "tv", 22)]
    [InlineData("anime", MediaTypes.AnimeMediaType, "tv", 33)]
    public async Task Grid_EachType_ListsItsOwnTitlesForTheCaller(string path, string kind, string cardType, int id)
    {
        RecommendationListPageController page = Page(Source(kind, id, cardType), path);

        NMGrid? grid = await page.Grid();

        grid!.Items.Select(item => ((NMCard)item.Props).Title).Should().Equal($"Title {id}");
    }

    [Theory]
    [InlineData("movies", MediaTypes.MovieMediaType, "movie", 11)]
    [InlineData("tv", MediaTypes.TvMediaType, "tv", 22)]
    [InlineData("anime", MediaTypes.AnimeMediaType, "tv", 33)]
    public async Task WholePage_EachType_NamesItsGridAfterTheType(string path, string kind, string cardType, int id)
    {
        RecommendationListPageController page = Page(Source(kind, id, cardType), path);
        page.HttpContext.Request.Path = $"/dashboard/recommendations/{path}";
        PageRenderer renderer = (PageRenderer)page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;

        PageAnswer answer = await renderer.WholePage(page, new Dictionary<string, object?> { ["after"] = null });

        RuneJson.Write(answer).Should().Contain($"#recommendations-{path}");
    }

    [Fact]
    public async Task Grid_UnknownType_IsRefusedAsMalformed()
    {
        RecommendationListPageController page = Page(new(), "albums");

        Func<Task> read = () => page.Grid();

        (await read.Should().ThrowAsync<ServerError>()).Which.Message.Should().Be(RecommendationListPageController.BadType);
    }

    [Fact]
    public async Task Grid_CardLink_OpensTheDetailPage()
    {
        RecommendationListPageController page = Page(Source(MediaTypes.MovieMediaType, 603, "movie"), "movies");
        NMGrid? grid = await page.Grid();
        string link = ((NMCard)grid!.Items.Single().Props).Link!;
        string[] parts = link.Trim('/').Split('/');
        Mock<IRecommendationInsight> insight = new();
        insight
            .Setup(value => value.Detail(It.IsAny<Guid>(), parts[2], int.Parse(parts[3]), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RecommendationDetail(603, "Made up", null, null, null, null, "movie", 1999, 8.1, ["Drama"], []));
        RecommendationDetailPageController detail = new(insight.Object, new Mock<IRecommendationAdds>().Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.MediaRead),
        };

        NMDataTable? facts = await detail.Detail(parts[2], int.Parse(parts[3]), null);

        link.Should().Be("/dashboard/recommendations/movie/603");
        DashboardPages.Column(facts, "value").Should().Contain("Made up");
    }
}
