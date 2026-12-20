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

using System.Net;
using System.Reflection;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Pages.Media;
using NoMercy.Pages.Media.Home;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>
/// A media page carries no version or access mark of its own: the base class holds them.
/// The page must still answer on /api/v1 and refuse a caller who is not signed in.
/// </summary>
[Trait("Category", "Home")]
public class MediaPageAccessTests(NoMercyApiFactory factory) : IClassFixture<NoMercyApiFactory>
{
    private const string Library = "01JZ0000000000000000000001";

    public static TheoryData<Type> Pages =>
        [
            typeof(HomePageController),
            typeof(LibrariesPageController),
            typeof(LibraryPageController),
            typeof(LibraryLetterPageController),
        ];

    [Theory]
    [MemberData(nameof(Pages))]
    public void APage_HasNoVersionOrAccessMarkOfItsOwn(Type page)
    {
        Assert.True(page.IsSubclassOf(typeof(MediaPage)));
        Assert.Empty(page.GetCustomAttributes<AuthorizeAttribute>(inherit: false));
        Assert.Empty(page.GetCustomAttributes<ApiVersionAttribute>(inherit: false));
    }

    [Theory]
    [InlineData("/api/v1/pages/home")]
    [InlineData("/api/v1/pages/libraries")]
    [InlineData($"/api/v1/pages/libraries/{Library}")]
    [InlineData($"/api/v1/pages/libraries/{Library}/letter/A")]
    [InlineData("/api/v1/pages/home/Genres")]
    public async Task APage_RefusesACallerWhoIsNotSignedIn(string address)
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsUnauthenticated()
            .GetAsync(address);

        Assert.Contains(
            response.StatusCode,
            new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden }
        );
    }

    [Theory]
    [InlineData("/api/v1/pages/home")]
    [InlineData("/api/v1/pages/libraries")]
    [InlineData($"/api/v1/pages/libraries/{Library}")]
    [InlineData($"/api/v1/pages/libraries/{Library}/letter/A")]
    public async Task APage_AnswersASignedInUserOnVersionOne(string address)
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .GetAsync(address);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // A slot with nothing to show now answers 204 when it is asked alone.
    // [When(MediaTypes.TvMediaType)]: a movie has no seasons, so its Seasons slot is not processed: 204 too.
    [Theory]
    [InlineData("/api/v1/pages/movie/9999999/Seasons")]
    public async Task ASlotWithNothingToShow_IsNoContent(string address)
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .GetAsync(address);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ASlotOfAnUnknownTitle_IsNotFound()
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .GetAsync("/api/v1/pages/movie/9999999/Similar");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // A page about a title where no slot found anything: that title does not exist.
    [Fact]
    public async Task AnInfoPageOfAnUnknownTitle_IsNotFound()
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .GetAsync("/api/v1/pages/movie/9999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void TheInfoPageController_ResolvesFromTheServerServices()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        InfoPageController controller = ActivatorUtilities.CreateInstance<InfoPageController>(
            scope.ServiceProvider
        );

        Assert.IsType<InfoPageController>(controller);
    }
}
