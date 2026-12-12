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

using NoMercy.Api.Hubs;
using NoMercy.Realtime.Playback;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class PlaybackResultsTests
{
    [Theory]
    [InlineData("invalid_input", 400)]
    [InlineData("forbidden", 403)]
    [InlineData("not_found", 404)]
    [InlineData("operation_failed", 500)]
    [InlineData("anything_else", 500)]
    public void Of_WithAnErrorCode_AnswersTheMatchingStatus(string errorCode, int status)
    {
        PlaybackResult result = PlaybackResults.Of(new(false, errorCode, "why"));

        result.Status.Should().Be(status);
        result.Detail.Should().Be("why");
    }

    [Fact]
    public void Of_WithASuccessfulCommand_Answers200()
    {
        PlaybackResults.Of(HubCommandResult.Success()).Status.Should().Be(200);
    }

    [Fact]
    public void WithState_WithAState_Answers200AndTheSameState()
    {
        object state = new();

        PlaybackResult result = PlaybackResults.WithState(state);

        result.Status.Should().Be(200);
        result.State.Should().BeSameAs(state);
    }
}
