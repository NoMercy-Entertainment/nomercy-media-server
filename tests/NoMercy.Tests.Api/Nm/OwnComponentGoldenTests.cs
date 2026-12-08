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

using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Database;
using NoMercy.Design;
using Xunit;

// Not `.Nm`: that namespace shadows the builder class of the same name.
namespace NoMercy.Tests.Api.NmComponents;

/// <summary>
/// The own set's builder against the DTOs the API sends today. Installed apps
/// read today's keys, so the builder has to write the same JSON.
/// </summary>
[Trait("Category", "Unit")]
public class OwnComponentGoldenTests
{
    private static readonly JsonSerializerSettings ApiSettings =
        new MvcNewtonsoftJsonOptions().SerializerSettings;

    private static void ShouldEqualToday(object builder, object today)
    {
        JToken built = JToken.Parse(JsonConvert.SerializeObject(builder, ApiSettings));
        JToken sent = JToken.Parse(JsonConvert.SerializeObject(today, ApiSettings));

        (built.ToString() == sent.ToString())
            .Should()
            .BeTrue(
                "the keys and their order are today's.\nbuilder:\n{0}\ntoday:\n{1}",
                built.ToString(),
                sent.ToString()
            );
    }

    private static ComponentEnvelope TodayCard(Ulid id, string title) =>
        new()
        {
            Id = id,
            Component = "NMCard",
            Props = new Dictionary<string, object?> { ["id"] = id, ["title"] = title },
        };

    private static NmComponent BuiltCard(Ulid id, string title) =>
        new()
        {
            Id = id.ToString(),
            Component = "NMCard",
            Props = new Dictionary<string, object?> { ["id"] = id, ["title"] = title },
        };

    [Fact]
    public void Carousel_Empty_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Carousel()
            .WithId(id)
            .WithTitle("Continue watching")
            .Build()
            .WithId(id);
        NmComponent built = Nm.Carousel(id.ToString()).Title("Continue watching");

        ShouldEqualToday(built, today);
    }

    [Fact]
    public void Carousel_WithTwoCards_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();
        Ulid first = Ulid.NewUlid();
        Ulid second = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Carousel()
            .WithId(id)
            .WithTitle("Sample row")
            .WithItems(TodayCard(first, "First"), TodayCard(second, "Second"))
            .Build()
            .WithId(id);
        NmComponent built = Nm.Carousel(id.ToString())
            .Title("Sample row")
            .Add(BuiltCard(first, "First"), BuiltCard(second, "Second"));

        ShouldEqualToday(built, today);
    }

    [Fact]
    public void Carousel_WithMoreLinkAndNeighbours_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();
        Ulid previous = Ulid.NewUlid();
        Ulid next = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Carousel()
            .WithId(id)
            .WithTitle("Sample row")
            .WithMoreLink("/library/00000000000000000000000000")
            .WithNavigation(previous, next)
            .Build()
            .WithId(id);
        CarouselProps todayProps = (CarouselProps)today.Props;
        NmComponent built = Nm.Carousel(id.ToString())
            .Title("Sample row")
            .MoreLink("/library/00000000000000000000000000")
            .MoreLinkText(todayProps.MoreLinkText!)
            .PreviousId(previous.ToString())
            .NextId(next.ToString());

        ShouldEqualToday(built, today);
    }

    [Fact]
    public void Container_WithLayoutAndProperties_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();
        Ulid card = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Container()
            .WithId(id)
            .WithTitle("Sample group")
            .WithItems(TodayCard(card, "First"))
            .WithProperties(new() { ["columns"] = 3, ["dense"] = true })
            .Build()
            .WithId(id);
        ((NmContainerProps)today.Props).Layout = "grid";
        NmComponent built = Nm.Container(id.ToString())
            .Title("Sample group")
            .Layout("grid")
            .Properties(new Dictionary<string, object> { ["columns"] = 3, ["dense"] = true })
            .Add(BuiltCard(card, "First"));

        ShouldEqualToday(built, today);
    }

    [Fact]
    public void HomeCard_Full_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();
        ColorPalette palette = new() { Poster = new() { Primary = "#112233" } };
        RatingClass rating = new()
        {
            Rating = "PG",
            Meaning = "Parental guidance",
            Order = 3,
            Iso31661 = "US",
            Image = "/US/US_PG.svg",
        };

        HomeCardData data = new()
        {
            Id = 4242,
            Title = "Sample title",
            Overview = "A made-up overview.",
            Link = new("/movie/4242", UriKind.Relative),
            Rating = rating,
            Year = 2001,
            Duration = 95,
            Backdrop = "/backdrop.jpg",
            Poster = "/poster.jpg",
            PosterIsTextless = true,
            Logo = "/logo.png",
            ColorPalette = palette,
            HaveItems = 1,
            NumberOfItems = 2,
            MediaType = "movie",
            Videos =
            [
                new()
                {
                    Id = "abc",
                    Name = "Trailer",
                    Site = "YouTube",
                    Type = "Trailer",
                },
            ],
            VideoId = "abc",
        };
        ComponentEnvelope today = Component
            .HomeCard(data)
            .WithId(id)
            .WithTitle("Sample title")
            .WithWatch()
            .Build()
            .WithId(id);

        NmComponent built = Nm.HomeCard(id.ToString())
            .Watch(true)
            .TitleId(4242)
            .Title("Sample title")
            .Overview("A made-up overview.")
            .Link("/movie/4242")
            .Rating(rating)
            .Year(2001)
            .Duration(95)
            .Backdrop("/backdrop.jpg")
            .Poster("/poster.jpg")
            .PosterIsTextless(true)
            .Logo("/logo.png")
            .ColorPalette(palette)
            .HaveItems(1)
            .NumberOfItems(2)
            .MediaType("movie")
            .Videos([
                new()
                {
                    Id = "abc",
                    Name = "Trailer",
                    Site = "YouTube",
                    Type = "Trailer",
                },
            ])
            .VideoId("abc");

        ShouldEqualToday(built, today);
    }

    [Fact]
    public void HomeCard_WithOnlyATitle_WritesTodaysJson()
    {
        Ulid id = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .HomeCard(new() { Title = "Sample title" })
            .WithId(id)
            .WithTitle("Sample title")
            .Build()
            .WithId(id);
        NmComponent built = Nm.HomeCard(id.ToString()).Title("Sample title");

        ShouldEqualToday(built, today);
    }
}
