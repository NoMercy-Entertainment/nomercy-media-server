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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.Plugins;
using NoMercy.Design;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Api.Plugins;

[Trait("Category", "Unit")]
public class PluginOwnNodeTests
{
    private static readonly JsonSerializerSettings ApiSettings =
        new MvcNewtonsoftJsonOptions().SerializerSettings;

    [Fact]
    public void Node_CarouselFromOwnProps_WritesTodaysKeysInTodaysOrder()
    {
        Ulid id = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Carousel()
            .WithId(id)
            .WithTitle("Sample row")
            .Build()
            .WithId(id);
        PluginComponent node = PluginDesign.Node(
            id.ToString(),
            Nm.Carousel(id.ToString()).Title("Sample row")
        );

        JObject sent = JObject.Parse(Json(node));
        JObject expected = JObject.Parse(Json(today));

        sent["component"]!.Value<string>().Should().Be("NMCarousel");
        Keys(sent["props"]!).Should().Equal(Keys(expected["props"]!));
    }

    [Fact]
    public void Node_ContainerFromOwnProps_WritesTodaysKeysInTodaysOrder()
    {
        Ulid id = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .Container()
            .WithId(id)
            .WithTitle("Sample group")
            .Build()
            .WithId(id);
        ((NmContainerProps)today.Props).Layout = "grid";
        PluginComponent node = PluginDesign.Node(
            id.ToString(),
            Nm.Container(id.ToString()).Title("Sample group").Layout("grid")
        );

        JObject sent = JObject.Parse(Json(node));
        JObject expected = JObject.Parse(Json(today));

        sent["component"]!.Value<string>().Should().Be("NMContainer");
        Keys(sent["props"]!).Should().Equal(Keys(expected["props"]!));
    }

    [Fact]
    public void Node_HomeCardFromOwnProps_WritesTodaysKeysInTodaysOrder()
    {
        Ulid id = Ulid.NewUlid();

        ComponentEnvelope today = Component
            .HomeCard(new HomeCardData { Id = 4242, Title = "Sample title" })
            .WithId(id)
            .WithTitle("Sample title")
            .WithWatch()
            .Build()
            .WithId(id);
        PluginComponent node = PluginDesign.Node(
            id.ToString(),
            Nm.HomeCard(id.ToString()).TitleId(4242).Title("Sample title").Watch(true)
        );

        JObject sent = JObject.Parse(Json(node));
        JObject expected = JObject.Parse(Json(today));

        sent["component"]!.Value<string>().Should().Be("NMHomeCard");
        Keys(sent["props"]!).Should().Equal(Keys(expected["props"]!));
        Keys(sent["props"]!["data"]!).Should().Equal(Keys(expected["props"]!["data"]!));
    }

    [Fact]
    public void Apply_RowBuiltFromOwnProps_TrimsToTheRowCap()
    {
        PluginView view = PluginViews.Declarative(
            PluginDesign.Node("row", Nm.Carousel("row").Title("Sample row").Add(Cards("row", 50)))
        );

        PluginView sent = PluginShelfCaps.Apply(view, PluginPageRequest.First, out int trimmed);

        trimmed.Should().Be(50 - PluginPaging.MaximumRowCards);
        JObject.Parse(Json(sent))["components"]![0]!["props"]!["items"]!
            .Should()
            .HaveCount(PluginPaging.MaximumRowCards);
    }

    [Fact]
    public void Apply_RowNestedInAnOwnContainer_TrimsToTheRowCap()
    {
        PluginView view = PluginViews.Declarative(
            PluginDesign.Node(
                "wrap",
                Nm.Container("wrap").Add(Nm.Carousel("row").Add(Cards("row", 50)))
            )
        );

        PluginView sent = PluginShelfCaps.Apply(view, PluginPageRequest.First, out int trimmed);

        trimmed.Should().Be(50 - PluginPaging.MaximumRowCards);
        JObject.Parse(Json(sent))["components"]![0]!["props"]!["items"]![0]!["props"]!["items"]!
            .Should()
            .HaveCount(PluginPaging.MaximumRowCards);
    }

    [Fact]
    public void Apply_AppendForARowBuiltFromOwnProps_AnswersWithThatRowHeldToTheLimit()
    {
        PluginView view = PluginViews.Declarative(
            PluginDesign.Node(
                "wrap",
                Nm.Container("wrap").Add(Nm.Carousel("row").Add(Cards("row", 30)))
            )
        );

        PluginView sent = PluginShelfCaps.Apply(
            view,
            PluginPageRequest.From(
                new Dictionary<string, string> { ["append"] = "row", ["limit"] = "5" }
            ),
            out int trimmed
        );

        sent.Components.Should().ContainSingle().Which.Id.Should().Be("row");
        JObject.Parse(Json(sent))["components"]![0]!["props"]!["items"]!.Should().HaveCount(5);
        trimmed.Should().Be(25);
    }

    [Fact]
    public void FindForbidden_ForbiddenComponentInsideAnOwnContainer_IsFound()
    {
        NmComponent forbidden = new()
        {
            Id = Ulid.NewUlid().ToString(),
            Component = NmPluginForbiddenComponents.ServerComponent,
        };
        PluginView view = PluginViews.Declarative(
            PluginDesign.Node("wrap", Nm.Container("wrap").Add(forbidden))
        );

        PluginViewComponentGuard
            .FindForbidden(view)
            .Should()
            .Be(NmPluginForbiddenComponents.ServerComponent);
    }

    [Fact]
    public void FindForbidden_OwnContainerWithOnlyAllowedChildren_ReturnsNull()
    {
        PluginView view = PluginViews.Declarative(
            PluginDesign.Node(
                "wrap",
                Nm.Container("wrap").Add(Nm.Carousel("row").Add(Cards("row", 3)))
            )
        );

        PluginViewComponentGuard.FindForbidden(view).Should().BeNull();
    }

    private static NmComponent[] Cards(string row, int count) =>
        [
            .. Enumerable
                .Range(0, count)
                .Select(index => new NmComponent
                {
                    Id = $"{row}-{index}",
                    Component = "NMCard",
                    Props = new Dictionary<string, object?>
                    {
                        ["id"] = $"{row}-{index}",
                        ["title"] = $"Item {index}",
                    },
                }),
        ];

    private static List<string> Keys(JToken token) =>
        [.. ((JObject)token).Properties().Select(property => property.Name)];

    private static string Json(object value) => JsonConvert.SerializeObject(value, ApiSettings);
}
