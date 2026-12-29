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

using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NoMercy.Api.Services;
using NoMercy.Database.Models.Users;
using NoMercy.Service;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using static NoMercy.Tests.Api.Media.HomeServiceContinueNavigationTests;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "Home")]
public sealed class HomeUpdateLinkTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private const string HomeUrl = "/api/v1/home";
    private const string TvHomeUrl = HomeUrl + "/tv";
    private const string LolomoHomeUrl = HomeUrl + "?version=lolomo";
    private const string HeroLink = "/home/card";
    private const string ContinueLink = "/home/continue";
    private const string CarouselComponent = "NMCarousel";
    private const string HeroComponent = "NMHomeCard";

    [Theory]
    [InlineData(HomeUrl)]
    [InlineData(TvHomeUrl)]
    [InlineData(LolomoHomeUrl)]
    public async Task Home_PageLoadLinksReplaceTheirBlocksWithContentAsync(string url)
    {
        using WebApplicationFactory<Startup> host = HomeWithProgress([InProgress(Guid.NewGuid())]);
        using HttpClient client = host.CreateClient().AsAuthenticated();
        List<JsonElement> blocks = await UpdateBlocksAsync(client, url);
        int expectedUpdates = url switch
        {
            TvHomeUrl => 1,
            _ => 2,
        };
        Assert.Equal(expectedUpdates, blocks.Count);

        JsonElement row = await PostUpdateAsync(
            client,
            BlockFor(blocks, ContinueLink),
            CarouselComponent
        );
        AssertContinueCard(row);

        if (url == TvHomeUrl)
            return;

        JsonElement hero = await PostUpdateAsync(client, BlockFor(blocks, HeroLink), HeroComponent);
        AssertFilm(hero.GetProperty("data"), FilmLink);
    }

    [Theory]
    [InlineData(HomeUrl)]
    [InlineData(TvHomeUrl)]
    [InlineData(LolomoHomeUrl)]
    public async Task Home_RevisitedAfterProgressCleared_ReplacesOldRowWithEmptyCarouselAsync(
        string url
    )
    {
        HashSet<UserData> progress = [InProgress(Guid.NewGuid())];
        using WebApplicationFactory<Startup> host = HomeWithProgress(progress);
        using HttpClient client = host.CreateClient().AsAuthenticated();
        JsonElement cached = BlockFor(await UpdateBlocksAsync(client, url), ContinueLink);
        AssertContinueCard(cached.GetProperty("props"));

        progress.Clear();
        JsonElement replacement = await PostUpdateAsync(client, cached, CarouselComponent);

        Assert.Equal(ContinueId, replacement.GetProperty("id").GetString());
        Assert.Empty(replacement.GetProperty("items").EnumerateArray());
    }

    private WebApplicationFactory<Startup> HomeWithProgress(HashSet<UserData> progress) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<HomeService>();
                services.AddScoped(_ => BuildService(FilmLibrary(), progress));
            })
        );

    private static async Task<List<JsonElement>> UpdateBlocksAsync(HttpClient client, string url)
    {
        using HttpResponseMessage response = await client.GetAsync(url);
        JsonElement data = await HomeControllerTests.ReadDataAsync(response);
        return [.. Blocks(data).Where(block => block.TryGetProperty("update", out _))];
    }

    private static IEnumerable<JsonElement> Blocks(JsonElement data)
    {
        foreach (JsonElement block in data.EnumerateArray())
        {
            if (block.GetProperty("component").GetString() == "NMLolomo")
            {
                foreach (
                    JsonElement child in block
                        .GetProperty("props")
                        .GetProperty("items")
                        .EnumerateArray()
                )
                    yield return child;
            }
            else
                yield return block;
        }
    }

    private static JsonElement BlockFor(IEnumerable<JsonElement> blocks, string link) =>
        Assert.Single(blocks, block =>
            block.GetProperty("update").GetProperty("link").GetString() == link
        );

    private static async Task<JsonElement> PostUpdateAsync(
        HttpClient client,
        JsonElement block,
        string component
    )
    {
        JsonElement update = block.GetProperty("update");
        Assert.Equal("pageLoad", update.GetProperty("when").GetString());
        JsonElement body = update.GetProperty("body");
        string? replaceId = body.GetProperty("replace_id").GetString();
        Assert.Equal(block.GetProperty("id").GetString(), replaceId);
        using StringContent content = new(body.GetRawText(), Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await client.PostAsync(
            "/api/v1" + update.GetProperty("link").GetString(),
            content
        );
        JsonElement data = await HomeControllerTests.ReadDataAsync(response);
        JsonElement replacement = Assert.Single(data.EnumerateArray());

        Assert.Equal(replaceId, replacement.GetProperty("replacing").GetString());
        Assert.Equal(component, replacement.GetProperty("component").GetString());
        return replacement.GetProperty("props");
    }

    private static void AssertContinueCard(JsonElement row)
    {
        Assert.Equal(ContinueId, row.GetProperty("id").GetString());
        JsonElement card = Assert.Single(row.GetProperty("items").EnumerateArray());
        Assert.Equal("NMCard", card.GetProperty("component").GetString());
        AssertFilm(card.GetProperty("props").GetProperty("data"), FilmLink + "/watch");
    }

    private static void AssertFilm(JsonElement film, string link)
    {
        Assert.Equal(FilmTitle, film.GetProperty("title").GetString());
        Assert.Equal(link, film.GetProperty("link").GetString());
    }
}
