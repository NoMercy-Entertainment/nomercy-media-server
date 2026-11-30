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

using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class SignInViewModelTests
{
    private const string Open =
        """{"state":"open","user_code":"ABCD-1234","verification_uri":"https://auth.example.test/device","verification_uri_complete":"https://auth.example.test/device?user_code=ABCD-1234","expires_at":"2030-01-01T00:00:00Z"}""";

    private static string Status(string signIn) => $$"""{"sign_in":{{signIn}},"steps":[]}""";

    private static async Task<SignInViewModel> RefreshedAsync(
        Func<string, (int, string)> respond,
        Action<string>? openUrl = null
    )
    {
        await using ScriptedManagementServer server = new(respond);
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), openUrl ?? (_ => { }));
        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        return model;
    }

    [Fact]
    public async Task Refresh_OpenCode_ShowsTheCodeTheLinkAndNoStartButton()
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r == "GET /boot/status" ? (200, Status(Open)) : (200, "{}")
        );

        model.IsVisible.Should().BeTrue();
        model.ShowCode.Should().BeTrue();
        model.ShowStartButton.Should().BeFalse();
        model.UserCode.Should().Be("ABCD-1234");
        model.Link.Should().Be("https://auth.example.test/device");
    }

    [Theory]
    [InlineData("""{"state":"none"}""", "Sign in to start using this server.")]
    [InlineData("""{"state":"expired"}""", "The code expired. Get a new one.")]
    public async Task Refresh_NoLiveCode_OffersToStartSignIn(string signIn, string text)
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r == "GET /boot/status" ? (200, Status(signIn)) : (200, "{}")
        );

        model.IsVisible.Should().BeTrue();
        model.ShowStartButton.Should().BeTrue();
        model.ShowCode.Should().BeFalse();
        model.Message.Should().Be(text);
    }

    [Fact]
    public async Task Refresh_ListsEveryBootStep_AndShowsTheErrorOfAFailedOne()
    {
        const string body = """
            {"sign_in":{"state":"none"},"steps":[
            {"id":"database","label":"Preparing the database","state":"done"},
            {"id":"migrations","label":"Updating the database","state":"failed","detail":"Database is locked"},
            {"id":"api","label":"Starting the API","state":"waiting"},
            {"id":"ports","label":"Opening the ports","state":"running"}]}
            """;
        SignInViewModel model = await RefreshedAsync(r =>
            r == "GET /boot/status" ? (200, body) : (200, "{}")
        );

        model.HasSteps.Should().BeTrue();
        model.Steps.Select(s => (s.Label, s.StateText)).Should().Equal(
            ("Preparing the database", "Done"),
            ("Updating the database", "Failed"),
            ("Starting the API", "Waiting"),
            ("Opening the ports", "Running")
        );
        model.Steps[1].Error.Should().Be("Database is locked");
        model.Steps[1].IsFailed.Should().BeTrue();
        model.Steps[0].Error.Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_SignedIn_EndsInSignedIn()
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r == "GET /boot/status" ? (200, Status("""{"state":"signed_in"}""")) : (200, "{}")
        );

        model.IsVisible.Should().BeTrue();
        model.Message.Should().Be("Signed in");
        model.ShowStartButton.Should().BeFalse();
        model.ShowCode.Should().BeFalse();
    }

    [Fact]
    public async Task Refresh_NoBootChannel_HidesThePanel()
    {
        SignInViewModel model = new(
            new BootSignInClient(new ServerConnection("nomercy-test-no-such-pipe")),
            _ => { }
        );

        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));

        model.IsVisible.Should().BeFalse();
    }

    [Fact]
    public async Task Start_PostsSignIn_AndShowsTheCode()
    {
        await using ScriptedManagementServer server = new(r =>
            r == "POST /boot/sign-in" ? (200, Open) : (200, "{}")
        );
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });

        await model.StartAsync().WaitAsync(TimeSpan.FromSeconds(10));

        model.UserCode.Should().Be("ABCD-1234");
        model.ShowCode.Should().BeTrue();
    }

    [Fact]
    public void OpenBrowser_OpensTheLinkWithTheCodeFilledIn()
    {
        string? opened = null;
        SignInViewModel model = new(
            new BootSignInClient(new ServerConnection("nomercy-test-no-such-pipe")),
            url => opened = url
        );
        model.Apply(
            new()
            {
                State = "open",
                UserCode = "ABCD-1234",
                VerificationUri = "https://auth.example.test/device",
                VerificationUriComplete = "https://auth.example.test/device?user_code=ABCD-1234",
            }
        );

        model.OpenBrowser();

        opened.Should().Be("https://auth.example.test/device?user_code=ABCD-1234");
    }
}
