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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Networking.Cast;
using NoMercy.Setup.Cast;
using Xunit;

namespace NoMercy.Tests.Api;

/// <summary>
/// Regression pin for MusicHub.ChangeDeviceCommand's server-side Cast
/// panel-wake LAUNCH. Commit 9804a201 fired this LAUNCH (SelectChromecast +
/// LaunchAndroidReceiver via IChromeCastService) for every TV-target
/// ChangeDevice, dropping the liveness gate; cast_shell then missed the
/// running APK on the Cast Connect path, fell back to the Web Receiver over
/// the playing native app, and the liveness sweep force-ended the session
/// ~15s later. 374b57d5 restored the gate inside what is now
/// CastPanelWakeLauncher. These tests go red if that gate is ever dropped
/// again, regardless of what MusicHub itself does around it.
/// </summary>
[Trait("Category", "Unit")]
public class CastPanelWakeLauncherTests
{
    private const string TargetIp = "192.168.1.50";
    private const string ReceiverName = "Living Room TV";

    private static (
        CastPanelWakeLauncher Launcher,
        Mock<IChromeCastService> ChromeCast
    ) MakeLauncher()
    {
        Mock<IChromeCastService> chromeCast = new();
        CastPanelWakeLauncher launcher = new(
            chromeCast.Object,
            NullLogger<CastPanelWakeLauncher>.Instance
        );
        return (launcher, chromeCast);
    }

    // 1ms/2 attempts rather than the real 1s/12 — these tests prove the
    // follow-up's DECISION logic, not its real-world timing budget.
    private static (
        CastPanelWakeLauncher Launcher,
        Mock<IChromeCastService> ChromeCast
    ) MakeFastFollowUpLauncher()
    {
        Mock<IChromeCastService> chromeCast = new();
        CastPanelWakeLauncher launcher = new(
            chromeCast.Object,
            NullLogger<CastPanelWakeLauncher>.Instance,
            followUpPollIntervalMs: 1,
            followUpPollAttempts: 2,
            appStartPollIntervalMs: 1,
            appStartPollAttempts: 2
        );
        return (launcher, chromeCast);
    }

    [Fact(
        DisplayName = "cast-behavior 4: a TV app that starts slowly is not replaced by the web receiver"
    )]
    public async Task LaunchIfColdAsync_KeepsTheAppLaunch_WhenTheAppConnectsWithinTheStartWindow()
    {
        Mock<IChromeCastService> chromeCast = new();
        CastPanelWakeLauncher launcher = new(
            chromeCast.Object,
            NullLogger<CastPanelWakeLauncher>.Instance,
            followUpPollIntervalMs: 10,
            followUpPollAttempts: 2,
            appStartPollIntervalMs: 50,
            appStartPollAttempts: 20
        );
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, launchData, false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);
        System.Diagnostics.Stopwatch sinceLaunch = System.Diagnostics.Stopwatch.StartNew();

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            // Later than the follow-up window, well inside the app start window.
            isAppOnlineNow: () => sinceLaunch.ElapsedMilliseconds >= 300,
            targetHasApp: true
        );
        Task finished = await Task.WhenAny(webLaunch.Task, Task.Delay(1_500));

        finished.Should().NotBeSameAs(webLaunch.Task);
    }

    [Fact(
        DisplayName = "cast-behavior 4: a TV never seen with the app gets the web receiver after the short wait"
    )]
    public async Task LaunchIfColdAsync_FallsBackAfterTheShortWait_WhenTheTvWasNeverSeenWithTheApp()
    {
        Mock<IChromeCastService> chromeCast = new();
        CastPanelWakeLauncher launcher = new(
            chromeCast.Object,
            NullLogger<CastPanelWakeLauncher>.Instance,
            followUpPollIntervalMs: 10,
            followUpPollAttempts: 2,
            appStartPollIntervalMs: 1_000,
            appStartPollAttempts: 30
        );
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, launchData, false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isAppOnlineNow: () => false,
            targetHasApp: false
        );
        Task finished = await Task.WhenAny(webLaunch.Task, Task.Delay(TestDeadlines.SafetyNet));

        finished.Should().BeSameAs(webLaunch.Task);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ShouldFireCastWake_ReflectsInverseOfTargetIsLive(bool targetIsLive, bool expected)
    {
        CastPanelWakeLauncher.ShouldFireCastWake(targetIsLive).Should().Be(expected);
    }

    [Fact]
    public async Task LaunchIfColdAsync_NeverTouchesChromeCast_WhenTargetIsLive()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        bool resolveLaunchDataCalled = false;

        await launcher.LaunchIfColdAsync(
            targetIsLive: true,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () =>
            {
                resolveLaunchDataCalled = true;
                return Task.FromResult<LaunchCustomData?>(null);
            }
        );

        resolveLaunchDataCalled
            .Should()
            .BeFalse("a live target must never pay for a token-exchange call it would discard");
        chromeCast.Verify(c => c.FindReceiverNameByIpAsync(It.IsAny<string>()), Times.Never);
        chromeCast.Verify(c => c.SelectChromecast(It.IsAny<string>()), Times.Never);
        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Never
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LaunchIfColdAsync_InvokesSelectAndLaunch_WhenTargetIsNotLive(bool apkOnline)
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: apkOnline,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData)
        );

        chromeCast.Verify(c => c.SelectChromecast(ReceiverName), Times.Once);
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, launchData, apkOnline),
            Times.Once
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_ResolvesLaunchData_OnlyWhenTargetIsNotLive()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        int resolveCallCount = 0;

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () =>
            {
                resolveCallCount++;
                return Task.FromResult<LaunchCustomData?>(null);
            }
        );

        resolveCallCount.Should().Be(1);
    }

    [Fact]
    public async Task LaunchIfColdAsync_SkipsLaunch_WhenNoReceiverDiscoveredAtTargetIp()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync((string?)null);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null)
        );

        chromeCast.Verify(c => c.SelectChromecast(It.IsAny<string>()), Times.Never);
        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Never
        );
    }

    /// <summary>
    /// Regression pin for the Web-Receiver-vs-native-app follow-up handoff.
    /// The initial LAUNCH after a cold CEC wake deliberately claims
    /// useAndroidReceiver=false, since the device-bus can never already be
    /// online at that exact instant — that is what "cold" means. Without a
    /// follow-up once the bus confirms the APK came back, the TV is stuck on
    /// the generic Web Receiver placeholder for the rest of the session.
    /// </summary>
    [Fact]
    public async Task LaunchIfColdAsync_HandsOffToTheRealApp_WhenTheDeviceBusComesOnlineAfterAColdLaunch()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isTargetOnlineNow: () => true
        );

        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, launchData, false),
            Times.Once,
            "the initial, safe Web-Receiver-targeted LAUNCH must still happen"
        );
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, launchData, true),
            Times.Once,
            "the device-bus confirmed the APK was reachable — the follow-up handoff must fire"
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_StaysOnTheWebReceiver_WhenTheDeviceBusNeverComesOnline()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isTargetOnlineNow: () => false
        );

        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Once,
            "a device that never comes back online gets exactly the one safe LAUNCH, no follow-up"
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_NeverPolls_WhenTheFirstLaunchAlreadyClaimedTheApk()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        bool onlineCheckCalled = false;

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isTargetOnlineNow: () =>
            {
                onlineCheckCalled = true;
                return true;
            }
        );

        onlineCheckCalled
            .Should()
            .BeFalse(
                "there is nothing to hand off from when the first LAUNCH already claimed the APK"
            );
        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Once
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_RelaunchesOnTheWebReceiverWithTheToken_WhenTheAppNeverComesOnline()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, launchData, false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isAppOnlineNow: () => false
        );
        Task finished = await Task.WhenAny(webLaunch.Task, Task.Delay(TestDeadlines.SafetyNet));

        finished.Should().BeSameAs(webLaunch.Task);
        chromeCast.Verify(c => c.LaunchAndroidReceiver(ReceiverName, launchData, true), Times.Once);
    }

    // Once the fallback proved the app missing, the next cast must not wait for that app or end the receiver.
    [Fact]
    public async Task LaunchIfColdAsync_LaunchesTheWebReceiverDirectly_AfterTheFallbackFoundNoApp()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData wakeData = new() { AccessToken = "token" };
        LaunchCustomData castData = new() { AccessToken = "token-2" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource fallbackLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, wakeData, false))
            .Callback(() => fallbackLaunch.TrySetResult())
            .Returns(Task.CompletedTask);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(wakeData),
            isAppOnlineNow: () => false,
            targetHasApp: true
        );
        await fallbackLaunch.Task.WaitAsync(TestDeadlines.SafetyNet);
        CastLaunchOutcome cast = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(castData),
            isAppOnlineNow: () => true,
            targetHasApp: true
        );

        cast.Should().Be(CastLaunchOutcome.Launched);
        chromeCast.Verify(c => c.LaunchAndroidReceiver(ReceiverName, castData, false), Times.Once);
        chromeCast.Verify(c => c.LaunchAndroidReceiver(ReceiverName, castData, true), Times.Never);
    }

    // The Cast Connect launch can end the TV's connection; a launch without one is a silent no-op.
    [Fact]
    public async Task LaunchIfColdAsync_ReconnectsBeforeTheWebReceiverFallback()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        int selectsBeforeWebLaunch = 0;
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, launchData, false))
            .Callback(() =>
            {
                selectsBeforeWebLaunch = chromeCast.Invocations.Count(i =>
                    i.Method.Name == nameof(IChromeCastService.SelectChromecast)
                );
                webLaunch.TrySetResult();
            })
            .Returns(Task.CompletedTask);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isAppOnlineNow: () => false
        );
        await webLaunch.Task.WaitAsync(TestDeadlines.SafetyNet);

        selectsBeforeWebLaunch.Should().Be(2);
    }

    // The Web Receiver already on the TV shares the app's device id and drops
    // about 1 s after the Cast Connect launch; the first check saw it as the app.
    [Fact]
    public async Task LaunchIfColdAsync_RelaunchesOnTheWebReceiver_WhenOnlyTheOldWebReceiverWasOnline()
    {
        Mock<IChromeCastService> chromeCast = new();
        CastPanelWakeLauncher launcher = new(
            chromeCast.Object,
            NullLogger<CastPanelWakeLauncher>.Instance,
            followUpPollIntervalMs: 50,
            followUpPollAttempts: 4,
            appStartPollIntervalMs: 50,
            appStartPollAttempts: 4
        );
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, launchData, false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);
        System.Diagnostics.Stopwatch sinceLaunch = System.Diagnostics.Stopwatch.StartNew();

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isAppOnlineNow: () => sinceLaunch.ElapsedMilliseconds < 60,
            targetHasApp: true
        );
        Task finished = await Task.WhenAny(webLaunch.Task, Task.Delay(TestDeadlines.SafetyNet));

        finished.Should().BeSameAs(webLaunch.Task);
    }

    [Fact]
    public async Task LaunchIfColdAsync_KeepsTheAppLaunch_WhenTheAppComesOnline()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData),
            isAppOnlineNow: () => true
        );
        await Task.Delay(200);

        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Once
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_HandoffRightAfterTheWebReceiverFallback_DoesNotEndTheFreshReceiver()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, It.IsAny<object?>(), false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);

        LaunchCustomData playLaunch = new()
        {
            AccessToken = "token",
            Intent = CastIntent.PlayVideo("tv", "240411"),
        };

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(playLaunch),
            isAppOnlineNow: () => false,
            targetHasApp: true
        );
        await webLaunch.Task.WaitAsync(TestDeadlines.SafetyNet);
        CastLaunchOutcome handoff = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(playLaunch),
            targetHasApp: false
        );

        handoff.Should().Be(CastLaunchOutcome.SkippedRecent);
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, It.IsAny<object?>(), false),
            Times.Once
        );
    }

    // 2026-11-30: the web app wakes the TV (idle intent) before it hands off the video. The
    // web receiver of that wake shows only the home page, so the video launch must still go.
    [Fact]
    public async Task LaunchIfColdAsync_VideoHandoffRightAfterAnIdleWakeFallback_LaunchesTheVideo()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) =
            MakeFastFollowUpLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);
        TaskCompletionSource webLaunch = new();
        chromeCast
            .Setup(c => c.LaunchAndroidReceiver(ReceiverName, It.IsAny<object?>(), false))
            .Callback(() => webLaunch.TrySetResult())
            .Returns(Task.CompletedTask);
        LaunchCustomData wakeLaunch = new() { AccessToken = "token" };
        LaunchCustomData playLaunch = new()
        {
            AccessToken = "token",
            Intent = CastIntent.PlayVideo("tv", "240411"),
        };

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(wakeLaunch),
            isAppOnlineNow: () => false,
            targetHasApp: false
        );
        await webLaunch.Task.WaitAsync(TestDeadlines.SafetyNet);
        CastLaunchOutcome handoff = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(playLaunch),
            targetHasApp: false
        );

        handoff.Should().Be(CastLaunchOutcome.Launched);
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, playLaunch, false),
            Times.Once
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_HandoffRightAfterWakeOfRegisteredTv_SendsNoWebReceiverLaunch()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        CastLaunchOutcome wake = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null),
            targetHasApp: true
        );
        CastLaunchOutcome handoff = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null),
            targetHasApp: true
        );

        wake.Should().Be(CastLaunchOutcome.Launched);
        handoff.Should().Be(CastLaunchOutcome.SkippedRecent);
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, It.IsAny<object?>(), false),
            Times.Never
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_HandoffRightAfterWakeOfTvWithoutApp_StillLaunchesWebReceiver()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null),
            targetHasApp: false
        );
        CastLaunchOutcome handoff = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null),
            targetHasApp: false
        );

        handoff.Should().Be(CastLaunchOutcome.Launched);
        chromeCast.Verify(
            c => c.LaunchAndroidReceiver(ReceiverName, It.IsAny<object?>(), false),
            Times.Exactly(2)
        );
    }

    [Fact]
    public async Task LaunchIfColdAsync_RegisteredTvWithNoRecentWake_Launches()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        CastLaunchOutcome outcome = await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: true,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(null),
            targetHasApp: true
        );

        outcome.Should().Be(CastLaunchOutcome.Launched);
    }

    [Fact]
    public async Task LaunchIfColdAsync_NeverPolls_WhenNoOnlineCheckWasGiven()
    {
        (CastPanelWakeLauncher launcher, Mock<IChromeCastService> chromeCast) = MakeLauncher();
        LaunchCustomData launchData = new() { AccessToken = "token" };
        chromeCast.Setup(c => c.FindReceiverNameByIpAsync(TargetIp)).ReturnsAsync(ReceiverName);

        // isTargetOnlineNow omitted — matches every caller before this feature existed.
        await launcher.LaunchIfColdAsync(
            targetIsLive: false,
            targetIp: TargetIp,
            useAndroidReceiver: false,
            resolveLaunchData: () => Task.FromResult<LaunchCustomData?>(launchData)
        );

        chromeCast.Verify(
            c =>
                c.LaunchAndroidReceiver(It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<bool>()),
            Times.Once
        );
    }
}
