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
using NoMercy.Launcher.ViewModels;
using NoMercy.Tests.Launcher.Services;
using NoMercy.Tests.Launcher.Views;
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
            r switch
            {
                "GET /boot/status" => (200, Status(Open)),
                _ => (200, "{}"),
            }
        );

        model.IsVisible.Should().BeTrue();
        model.ShowCode.Should().BeTrue();
        model.ShowStartButton.Should().BeFalse();
        model.ShowSignInButton.Should().BeTrue();
        model.QrUrl.Should().Be("https://auth.example.test/device?user_code=ABCD-1234");
        model.UserCode.Should().Be("ABCD-1234");
        model.Link.Should().Be("https://auth.example.test/device");
    }

    [Theory]
    [InlineData("""{"state":"none"}""", "Sign in to start using this server.")]
    [InlineData("""{"state":"expired"}""", "The code expired. Get a new one.")]
    public async Task Refresh_NoLiveCode_OffersToStartSignIn(string signIn, string text)
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, Status(signIn)),
                _ => (200, "{}"),
            }
        );

        model.IsVisible.Should().BeTrue();
        model.ShowStartButton.Should().BeTrue();
        model.ShowSignInButton.Should().BeTrue();
        model.QrUrl.Should().BeNull();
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
            r switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            }
        );

        model.HasSteps.Should().BeTrue();
        model
            .Steps.Select(s => (s.Label, s.StateText))
            .Should()
            .Equal(
                ("Preparing the database", "Done"),
                ("Updating the database", "Failed"),
                ("Starting the API", "Waiting"),
                ("Opening the ports", "Running")
            );
        model.Steps[1].Error.Should().Be("Database is locked");
        model.Steps[1].IsFailed.Should().BeTrue();
        model.HasFailure.Should().BeTrue();
        model.ShowDialog.Should().BeTrue();
        model.ShowSignInButton.Should().BeFalse("Retry is the one action while a stage failed");
        model.Steps[0].Error.Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_SignedIn_EndsInSignedIn()
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, Status("""{"state":"signed_in"}""")),
                _ => (200, "{}"),
            }
        );

        model.IsVisible.Should().BeTrue();
        model.IsSignedIn.Should().BeTrue();
        model.Message.Should().Be("Signed in");
        model.ShowStartButton.Should().BeFalse();
        model.ShowCode.Should().BeFalse();
    }

    [Fact]
    public async Task ShowDialog_SignedInWithAllStagesDone_ClosesTheDialog()
    {
        const string done = """
            {"sign_in":{"state":"signed_in"},"steps":[
            {"id":"a","label":"A","state":"done"},{"id":"b","label":"B","state":"done"}]}
            """;
        const string pending = """
            {"sign_in":{"state":"signed_in"},"steps":[
            {"id":"a","label":"A","state":"done"},{"id":"b","label":"B","state":"running"}]}
            """;

        SignInViewModel closed = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, done),
                _ => (200, "{}"),
            }
        );
        SignInViewModel open = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, pending),
                _ => (200, "{}"),
            }
        );

        closed.ShowDialog.Should().BeFalse();
        open.ShowDialog.Should().BeTrue();
    }

    [Fact]
    public async Task ShowDialog_StoredSignInWithAllStagesDone_ClosesTheDialog()
    {
        // A server that starts with a stored sign-in never opens a prompt, so its state stays "none".
        const string done = """
            {"sign_in":{"state":"none"},"steps":[
            {"id":"sign_in","label":"Signed in","state":"done"},{"id":"ready","label":"Ready","state":"done"}]}
            """;

        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, done),
                _ => (200, "{}"),
            }
        );

        model.ShowDialog.Should().BeFalse("every stage is done, so the boot is over");
    }

    [Fact]
    public async Task ProgressTitle_SignedInBetweenStages_ShowsTheNextStageNotSignedIn()
    {
        const string between = """
            {"sign_in":{"state":"signed_in"},"steps":[
            {"id":"auth","label":"Sign in","done_label":"Signed in","state":"done"},
            {"id":"https","label":"Starting the secure web server","state":"waiting"},
            {"id":"ready","label":"Ready","state":"waiting"}]}
            """;

        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, between),
                _ => (200, "{}"),
            }
        );

        model.ShowDialog.Should().BeTrue();
        model.ShowProgress.Should().BeTrue();
        model.ProgressTitle.Should().Be("Starting the secure web server");
    }

    [Fact]
    public async Task Dismiss_HidesTheDialogUntilReopened()
    {
        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, Status("""{"state":"none"}""")),
                _ => (200, "{}"),
            }
        );
        model.ShowDialog.Should().BeTrue();

        model.Dismiss();
        model.ShowDialog.Should().BeFalse();

        model.Reopen();
        model.ShowDialog.Should().BeTrue();
    }

    [Fact]
    public async Task SignIn_CodeIsOpen_OpensTheBrowser_OtherwiseStartsSignIn()
    {
        string? opened = null;
        List<string> requests = [];
        await using ScriptedManagementServer server = new(r =>
        {
            requests.Add(r);
            return r switch
            {
                "POST /boot/sign-in" => (200, Open),
                _ => (200, "{}"),
            };
        });
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), url => opened = url);

        await model.SignInAsync().WaitAsync(TimeSpan.FromSeconds(10));
        opened.Should().BeNull();
        requests.Should().Contain("POST /boot/sign-in");

        await model.SignInAsync().WaitAsync(TimeSpan.FromSeconds(10));
        opened.Should().Be("https://auth.example.test/device?user_code=ABCD-1234");
    }

    private const string SignInStepRunning = """
        {"id":"waiting_for_sign_in","label":"Waiting for you to sign in","state":"running"}
        """;

    [Fact]
    public async Task Button_BeforeTheServerCanTakeASignIn_ShowsPreparingAndIsDisabled()
    {
        string body =
            $$"""{"sign_in":{"state":"none","ready":false},"steps":[{{SignInStepRunning}}]}""";
        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            }
        );

        model.CanSignIn.Should().BeFalse();
        model.SignInButtonEnabled.Should().BeFalse();
        model.SignInButtonText.Should().Be("Preparing sign-in…");
    }

    [Fact]
    public async Task Button_WhenTheServerCanTakeASignIn_IsEnabledWithItsNormalText()
    {
        string body =
            $$"""{"sign_in":{"state":"expired","ready":true},"steps":[{{SignInStepRunning}}]}""";
        SignInViewModel model = await RefreshedAsync(r =>
            r switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            }
        );

        model.SignInButtonEnabled.Should().BeTrue();
        model.SignInButtonText.Should().Be("Sign in with NoMercy");
    }

    [Fact]
    public async Task SignInStep_WhenTheServerIsReady_StartsTheSignInItself_AndShowsTheQrWithoutAClick()
    {
        int posts = 0;
        string body =
            $$"""{"sign_in":{"state":"none","ready":true},"steps":[{{SignInStepRunning}}]}""";
        await using ScriptedManagementServer server = new(r =>
        {
            if (r == "POST /boot/sign-in")
            {
                Interlocked.Increment(ref posts);
                return (200, Open);
            }

            return r switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            };
        });
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });

        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await WaitUntilAsync(() => model.ShowCode);

        posts.Should().Be(1);
        model.QrUrl.Should().Be("https://auth.example.test/device?user_code=ABCD-1234");
        model.UserCode.Should().Be("ABCD-1234");
    }

    [Fact]
    public async Task SignInStep_WhenTheServerIsNotReady_DoesNotStartTheSignIn()
    {
        int posts = 0;
        string body =
            $$"""{"sign_in":{"state":"none","ready":false},"steps":[{{SignInStepRunning}}]}""";
        await using ScriptedManagementServer server = new(r =>
        {
            if (r == "POST /boot/sign-in")
                Interlocked.Increment(ref posts);
            return r switch
            {
                "GET /boot/status" => (200, body),
                _ => (200, "{}"),
            };
        });
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });

        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await Task.Delay(200);

        posts.Should().Be(0);
        model.ShowCode.Should().BeFalse();
    }

    [Fact]
    public async Task Button_WithALiveCode_ReadsOpenInBrowser_AndOpensTheSameLink()
    {
        List<string> opened = [];
        SignInViewModel model = await RefreshedAsync(
            r =>
                r switch
                {
                    "GET /boot/status" => (200, Status(Open)),
                    _ => (200, "{}"),
                },
            opened.Add
        );

        model.SignInButtonText.Should().Be("Open in browser");
        model.SignInButtonEnabled.Should().BeTrue();

        await model.SignInAsync();

        opened.Should().Equal("https://auth.example.test/device?user_code=ABCD-1234");
    }

    // The launcher is English like the installer; a Dutch Windows gave one Dutch button (O7, v0.1.725).
    [Theory]
    [InlineData("en")]
    [InlineData("nl")]
    public void LauncherText_OpenInBrowser_IsEnglishWhateverTheWindowsLanguage(string culture)
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new(culture);
        try
        {
            LauncherText.OpenInBrowser().Should().Be("Open in browser");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = before;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(20);
    }

    [Fact]
    public async Task SignIn_Click_ShowsBusyAtOnceUntilTheServerAnswers()
    {
        using ManualResetEventSlim release = new();
        await using ScriptedManagementServer server = new(r =>
        {
            if (r == "POST /boot/sign-in")
                release.Wait(TimeSpan.FromSeconds(10));
            return r switch
            {
                "POST /boot/sign-in" => (200, Open),
                _ => (200, "{}"),
            };
        });
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });

        Task click = model.SignInAsync();

        model.IsBusy.Should().BeTrue("the click answers before the server does");
        model.SignInButtonEnabled.Should().BeFalse();
        model.SignInButtonText.Should().Be("Signing in…");

        release.Set();
        await click.WaitAsync(TimeSpan.FromSeconds(10));

        model.IsBusy.Should().BeFalse();
        model.ShowCode.Should().BeTrue();
    }

    [Fact]
    public async Task SignIn_FailedCall_ShowsThePlainMessageAndRetriesItself()
    {
        int posts = 0;
        await using ScriptedManagementServer server = new(r =>
            true switch
            {
                _ when r == "POST /boot/sign-in" && Interlocked.Increment(ref posts) <= 2 => (
                    503,
                    """{"error":true,"message":"Sign-in is not ready yet"}"""
                ),
                _ when r is "POST /boot/sign-in" => (200, Open),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(
            new BootSignInClient(connection),
            _ => { },
            TimeSpan.FromMilliseconds(10)
        );
        List<string> errors = [];
        model.PropertyChanged += (_, e) =>
        {
            if (
                e.PropertyName == nameof(SignInViewModel.SignInError)
                && model.SignInError.Length > 0
            )
                errors.Add(model.SignInError);
        };

        await model.SignInAsync().WaitAsync(TimeSpan.FromSeconds(10));

        errors.Should().Contain("The server did not answer. Trying again…");
        posts.Should().Be(3);
        model.ShowCode.Should().BeTrue();
        model.SignInError.Should().BeEmpty();
        model.IsBusy.Should().BeFalse();
    }

    [Fact]
    public void Columns_FollowTheState_OneThenTwoThenOne()
    {
        SignInViewModel model = new(
            new BootSignInClient(new ServerConnection("nomercy-test-no-such-pipe")),
            _ => { }
        );
        BootStatus Status(string signIn, int done, string state = "running") =>
            new()
            {
                SignIn = new() { State = signIn },
                Steps = RealBootStages.Upto(done, state),
            };

        model.ApplyStatus(Status("none", 4));
        int booting = model.ColumnCount;
        model.ApplyStatus(Status("none", 8));
        int signingIn = model.ColumnCount;
        model.ApplyStatus(Status("signed_in", 9));
        int signedIn = model.ColumnCount;

        (booting, signingIn, signedIn).Should().Be((1, 2, 1));
    }

    [Fact]
    public void Columns_AFailedStageKeepsTheSecondColumnForRetry()
    {
        SignInViewModel model = new(
            new BootSignInClient(new ServerConnection("nomercy-test-no-such-pipe")),
            _ => { }
        );

        model.ApplyStatus(
            new()
            {
                SignIn = new() { State = "none" },
                Steps = RealBootStages.Upto(2, "failed", "Disk full"),
            }
        );

        model.ColumnCount.Should().Be(2);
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
            r switch
            {
                "POST /boot/sign-in" => (200, Open),
                _ => (200, "{}"),
            }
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

    private const string MidBoot = """
        {"sign_in":{"state":"signed_in"},"steps":[
        {"id":"sign_in","label":"Signing in","state":"done"},
        {"id":"registering","label":"Connecting to NoMercy","state":"done"},
        {"id":"web","label":"Starting the secure web server","state":"waiting"}]}
        """;

    private static async Task<SignInViewModel> MidBootThenChannelGoneAsync()
    {
        bool channelUp = true;
        await using ScriptedManagementServer server = new(r =>
            (r == "GET /boot/status" && channelUp) switch
            {
                true => (200, MidBoot),
                false => (503, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });
        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        channelUp = false;
        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        return model;
    }

    [Fact]
    public async Task Refresh_ChannelGoneMidBoot_KeepsTheDialogAndTheLastStages()
    {
        SignInViewModel model = await MidBootThenChannelGoneAsync();

        model.ShowDialog.Should().BeTrue();
        model.Steps.Should().HaveCount(3);
        model.Steps[^1].IsWaiting.Should().BeTrue();
    }

    [Fact]
    public async Task Refresh_ChannelGoneWhileACodeIsOpen_DropsTheQrSoItNeverOutlivesTheSignIn()
    {
        const string waitingForSignIn = """
            {"sign_in":{"state":"open","user_code":"ABCD-1234","verification_uri":"https://auth.example.test/device","verification_uri_complete":"https://auth.example.test/device?user_code=ABCD-1234"},"steps":[
            {"id":"waiting_for_sign_in","label":"Waiting for sign-in","state":"running"},
            {"id":"web","label":"Starting the secure web server","state":"waiting"}]}
            """;
        bool channelUp = true;
        await using ScriptedManagementServer server = new(r =>
            (r == "GET /boot/status" && channelUp) switch
            {
                true => (200, waitingForSignIn),
                false => (503, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        SignInViewModel model = new(new BootSignInClient(connection), _ => { });
        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));
        channelUp = false;

        await model.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(10));

        model.QrUrl.Should().BeNull();
        model.ShowCode.Should().BeFalse();
        model.ShowDialog.Should().BeTrue();
    }

    [Fact]
    public void PollInterval_WhileACodeIsOpen_IsShorterThanWhenIdle()
    {
        SignInViewModel model = new(
            new BootSignInClient(new ServerConnection("nomercy-test-no-such-pipe")),
            _ => { }
        );
        TimeSpan idle = model.PollInterval;

        model.Apply(new() { State = "open", UserCode = "ABCD-1234" });

        model.PollInterval.Should().BeLessThan(idle);
    }

    [Fact]
    public async Task ServerRunning_AfterTheChannelIsGone_CompletesTheStagesAndClosesTheDialog()
    {
        SignInViewModel model = await MidBootThenChannelGoneAsync();

        model.ServerRunning();

        model.Steps.Should().OnlyContain(s => s.IsDone);
        model.ShowDialog.Should().BeFalse();
    }
}
