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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.NewtonSoftConverters;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace NoMercy.Tests.Api.Contracts;

public sealed record GuardMovie(int Id, string Title);

public sealed record GuardShow(int Id, string Title);

public union GuardItem(GuardMovie, GuardShow);

public sealed record GuardCard(string Kind, GuardItem Item);

/// <summary>
/// A union that slips past rule NMS110 into a JSON writer of the server is written as its plain
/// value and is never read. Proven through the settings the server really uses.
/// </summary>
[Trait("Category", "Contract")]
public sealed class UnionJsonGuardTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static readonly GuardCard Card = new("row", new GuardMovie(1, "Made-up title"));

    private JsonSerializerSettings ApiSettings =>
        factory
            .Services.GetRequiredService<IOptions<MvcNewtonsoftJsonOptions>>()
            .Value.SerializerSettings;

    private System.Text.Json.JsonSerializerOptions HttpSettings =>
        factory.Services.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;

    [Fact]
    public void TheApiWriter_WritesAUnionAsItsPlainValue() =>
        ItemOf(JsonConvert.SerializeObject(Card, ApiSettings)).Should().Be(1);

    [Fact]
    public void TheHubWriter_WritesAUnionAsItsPlainValue() =>
        ItemOf(JsonConvert.SerializeObject(Card, JsonHelper.Settings)).Should().Be(1);

    [Fact]
    public void TheHttpJsonWriter_WritesAUnionAsItsPlainValue() =>
        ItemOf(System.Text.Json.JsonSerializer.Serialize(Card, HttpSettings)).Should().Be(1);

    [Fact]
    public void TheApiReader_RefusesAUnion()
    {
        Action read = () =>
            JsonConvert.DeserializeObject<GuardCard>(
                """{"kind":"row","item":{"id":1}}""",
                ApiSettings
            );

        read.Should().Throw<JsonSerializationException>().WithMessage("*never read from JSON*");
    }

    [Fact]
    public void TheHttpJsonReader_RefusesAUnion()
    {
        Action read = () =>
            System.Text.Json.JsonSerializer.Deserialize<GuardCard>(
                """{"kind":"row","item":{"id":1}}""",
                HttpSettings
            );

        read.Should().Throw<System.Text.Json.JsonException>().WithMessage("*never read from JSON*");
    }

    // The id of the written item, read straight under "item": a wrapped union has no id there.
    private static int? ItemOf(string json)
    {
        JToken? item = JObject.Parse(json).GetValue("item", StringComparison.OrdinalIgnoreCase);

        return (item as JObject)?.GetValue("id", StringComparison.OrdinalIgnoreCase)?.Value<int>();
    }
}
