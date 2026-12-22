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
using Newtonsoft.Json;
using NoMercy.Api.DTOs.Media.Components;
using Xunit;

namespace NoMercy.Tests.Api.Dtos;

/// <summary>The update trigger a component sends to the client: when to refetch, which link, what to replace.</summary>
public class UpdateDtoTests
{
    [Fact]
    public void OnPageLoad_WithReplaceId_SerializesTheTriggerLinkAndBody()
    {
        Ulid replaceId = Ulid.NewUlid();

        string json = JsonConvert.SerializeObject(UpdateDto.OnPageLoad("/home/row", replaceId));

        json.Should()
            .Be($"{{\"when\":\"pageLoad\",\"link\":\"/home/row\",\"body\":{{\"replace_id\":\"{replaceId}\"}}}}");
    }

    [Fact]
    public void OnPageLoad_WithoutReplaceId_OmitsTheBody()
    {
        string json = JsonConvert.SerializeObject(UpdateDto.OnPageLoad("/home/row"));

        json.Should().Be("{\"when\":\"pageLoad\",\"link\":\"/home/row\"}");
    }

    [Fact]
    public void OnInterval_WithReplaceId_SerializesTheIntervalLinkAndBody()
    {
        Ulid replaceId = Ulid.NewUlid();

        string json = JsonConvert.SerializeObject(
            UpdateDto.OnInterval("/home/row", 5000, replaceId)
        );

        json.Should()
            .Be($"{{\"when\":\"interval:5000\",\"link\":\"/home/row\",\"body\":{{\"replace_id\":\"{replaceId}\"}}}}");
    }

    [Fact]
    public void OnInterval_WithoutReplaceId_OmitsTheBody()
    {
        string json = JsonConvert.SerializeObject(UpdateDto.OnInterval("/home/row", 250));

        json.Should().Be("{\"when\":\"interval:250\",\"link\":\"/home/row\"}");
    }
}
