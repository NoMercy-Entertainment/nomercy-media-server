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

using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class BootSignInClientTests
{
    private const string OpenPrompt =
        """{"state":"open","user_code":"ABCD-1234","verification_uri":"https://auth.example.test/device","verification_uri_complete":"https://auth.example.test/device?user_code=ABCD-1234","expires_at":"2030-01-01T00:00:00Z"}""";

    [Fact]
    public async Task StartAsync_PostsBootSignIn_AndReturnsTheDeviceCode()
    {
        await using ScriptedManagementServer server = new(request =>
            request switch
            {
                "POST /boot/sign-in" => (200, OpenPrompt),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        BootSignInClient client = new(connection);

        SignInPrompt? prompt = await client.StartAsync().WaitAsync(TimeSpan.FromSeconds(10));

        prompt.Should().NotBeNull();
        prompt!.UserCode.Should().Be("ABCD-1234");
        prompt.VerificationUriComplete.Should().Contain("user_code=ABCD-1234");
        prompt.IsOpen.Should().BeTrue();
        server.Requests.Should().Contain("POST /boot/sign-in");
    }

    [Fact]
    public async Task GetCurrentAsync_ReadsTheSignInPart_OfBootStatus()
    {
        await using ScriptedManagementServer server = new(request =>
            request switch
            {
                "GET /boot/status" => (200, $$"""{"sign_in":{{OpenPrompt}},"steps":[]}"""),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        BootSignInClient client = new(connection);

        SignInPrompt? prompt = await client.GetCurrentAsync().WaitAsync(TimeSpan.FromSeconds(10));

        prompt!.State.Should().Be("open");
        prompt.NeedsSignIn.Should().BeFalse();
    }

    [Fact]
    public async Task GetStatusAsync_ReadsEveryBootStepWithItsStateAndDetail()
    {
        const string body = """
            {"sign_in":{"state":"none"},"last_error":"Database is locked","steps":[
            {"id":"database","label":"Preparing the database","state":"done","detail":null},
            {"id":"migrations","label":"Updating the database","state":"failed","detail":"Database is locked"},
            {"id":"api","label":"Starting the API","state":"waiting","detail":null}]}
            """;
        await using ScriptedManagementServer server = new(request =>
            request switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        BootSignInClient client = new(connection);

        BootStatus? status = await client.GetStatusAsync().WaitAsync(TimeSpan.FromSeconds(10));

        status!.Steps.Select(s => s.State).Should().Equal("done", "failed", "waiting");
        status.Steps[1].Label.Should().Be("Updating the database");
        status.Steps[1].Detail.Should().Be("Database is locked");
        status.LastError.Should().Be("Database is locked");
        status.SignIn.State.Should().Be("none");
    }

    [Theory]
    [InlineData("none", true)]
    [InlineData("expired", true)]
    [InlineData("open", false)]
    [InlineData("signed_in", false)]
    public void NeedsSignIn_IsTrueOnlyWhenNoCodeIsLive(string state, bool expected)
    {
        new SignInPrompt { State = state }
            .NeedsSignIn.Should()
            .Be(expected);
    }
}
