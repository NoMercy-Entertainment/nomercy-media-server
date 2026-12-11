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

using Microsoft.Extensions.Time.Testing;
using NoMercy.Setup.Boot;

namespace NoMercy.Tests.Setup.Boot;

public class BootProgressTests
{
    private readonly FakeTimeProvider _clock = new(
        new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)
    );

    private BootProgress Create() => new(_clock);

    [Fact]
    public void Steps_AtStart_ListEveryStepInBootOrderAllWaiting()
    {
        BootProgress progress = Create();

        List<BootStep> order = progress.Steps.Select(s => s.Step).ToList();

        order
            .Should()
            .Equal(
                BootStep.WaitingForPreviousServer,
                BootStep.RestoringBackup,
                BootStep.UpdatingDatabase,
                BootStep.PreparingData,
                BootStep.LoadingMetadata,
                BootStep.CheckingSignIn,
                BootStep.LoadingPlugins,
                BootStep.StartingWebServer,
                BootStep.WaitingForSignIn,
                BootStep.Registering,
                BootStep.GettingCertificate,
                BootStep.StartingSecureWebServer,
                BootStep.Ready
            );
        progress.Steps.Should().OnlyContain(s => s.State == BootStepState.Waiting);
    }

    [Fact]
    public void Begin_Step_MarksItRunningWithStartTime()
    {
        BootProgress progress = Create();

        progress.Begin(BootStep.UpdatingDatabase, "applying 3 migrations");

        BootStepSnapshot step = progress.Get(BootStep.UpdatingDatabase);
        step.State.Should().Be(BootStepState.Running);
        step.StartedAt.Should().Be(_clock.GetUtcNow());
        step.FinishedAt.Should().BeNull();
        step.Detail.Should().Be("applying 3 migrations");
    }

    [Fact]
    public void Begin_StepAlreadyRunning_KeepsItsFirstStartTime()
    {
        BootProgress progress = Create();
        progress.Begin(BootStep.LoadingMetadata);
        DateTimeOffset first = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromSeconds(5));

        progress.Begin(BootStep.LoadingMetadata);

        progress.Get(BootStep.LoadingMetadata).StartedAt.Should().Be(first);
    }

    [Fact]
    public void Complete_RunningStep_MarksDoneWithFinishTime()
    {
        BootProgress progress = Create();
        progress.Begin(BootStep.PreparingData);
        _clock.Advance(TimeSpan.FromSeconds(2));

        progress.Complete(BootStep.PreparingData);

        BootStepSnapshot step = progress.Get(BootStep.PreparingData);
        step.State.Should().Be(BootStepState.Done);
        step.FinishedAt.Should().Be(_clock.GetUtcNow());
        step.StartedAt.Should().Be(_clock.GetUtcNow() - TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Skip_StepThatNeverRan_IsDoneAtOnceWithEqualTimes()
    {
        BootProgress progress = Create();

        progress.Skip(BootStep.RestoringBackup, "nothing to restore");

        BootStepSnapshot step = progress.Get(BootStep.RestoringBackup);
        step.State.Should().Be(BootStepState.Done);
        step.StartedAt.Should().Be(step.FinishedAt);
        step.Detail.Should().Be("nothing to restore");
    }

    [Fact]
    public void Fail_RunningStep_MarksFailedWithReason()
    {
        BootProgress progress = Create();
        progress.Begin(BootStep.Registering);

        progress.Fail(BootStep.Registering, "the server could not be reached");

        BootStepSnapshot step = progress.Get(BootStep.Registering);
        step.State.Should().Be(BootStepState.Failed);
        step.Detail.Should().Be("the server could not be reached");
        progress.LastError.Should().Be("the server could not be reached");
    }

    [Fact]
    public void Begin_FailedStep_RunsAgainAndClearsTheError()
    {
        BootProgress progress = Create();
        progress.Begin(BootStep.Registering);
        progress.Fail(BootStep.Registering, "offline");
        _clock.Advance(TimeSpan.FromSeconds(30));

        progress.Begin(BootStep.Registering);

        BootStepSnapshot step = progress.Get(BootStep.Registering);
        step.State.Should().Be(BootStepState.Running);
        step.StartedAt.Should().Be(_clock.GetUtcNow());
        step.FinishedAt.Should().BeNull();
        progress.LastError.Should().BeNull();
    }

    [Fact]
    public void Running_WithOneStepRunning_ReturnsThatStep()
    {
        BootProgress progress = Create();
        progress.Complete(BootStep.WaitingForPreviousServer);
        progress.Begin(BootStep.UpdatingDatabase);

        progress.Running!.Step.Should().Be(BootStep.UpdatingDatabase);
    }

    [Fact]
    public void Running_WithNothingRunning_IsNull()
    {
        BootProgress progress = Create();

        progress.Running.Should().BeNull();
    }

    [Fact]
    public void Label_EveryStep_HasItsOwnNonEmptyWords()
    {
        List<string> labels = Enum.GetValues<BootStep>().Select(BootStepWords.Label).ToList();

        labels.Should().OnlyContain(l => l.Length > 0);
        labels.Should().OnlyHaveUniqueItems();
        BootStepWords.Label(BootStep.WaitingForSignIn).Should().Be("Waiting for you to sign in");
    }

    [Fact]
    public void Changed_EveryStateChange_RaisesWithThatStep()
    {
        BootProgress progress = Create();
        List<(BootStep Step, BootStepState State)> seen = [];
        progress.Changed += step => seen.Add((step.Step, step.State));

        progress.Begin(BootStep.CheckingSignIn);
        progress.Complete(BootStep.CheckingSignIn);

        seen.Should()
            .Equal(
                (BootStep.CheckingSignIn, BootStepState.Running),
                (BootStep.CheckingSignIn, BootStepState.Done)
            );
    }

    [Fact]
    public void Changed_NothingChanges_DoesNotRaise()
    {
        BootProgress progress = Create();
        progress.Complete(BootStep.Ready);
        int raised = 0;
        progress.Changed += _ => raised++;

        progress.Complete(BootStep.Ready);

        raised.Should().Be(0);
    }

    [Fact]
    public async Task ParallelReports_AllLand_WithoutLosingAStep()
    {
        BootProgress progress = Create();
        List<BootStep> all = Enum.GetValues<BootStep>().ToList();

        await Task.WhenAll(
            Enumerable
                .Range(0, 200)
                .Select(i =>
                    Task.Run(() =>
                    {
                        BootStep step = all[i % all.Count];
                        progress.Begin(step);
                        progress.Complete(step);
                    })
                )
        );

        progress.Steps.Should().OnlyContain(s => s.State == BootStepState.Done);
    }

    private static readonly BootStep[] DataSteps =
    [
        BootStep.WaitingForPreviousServer,
        BootStep.RestoringBackup,
        BootStep.UpdatingDatabase,
        BootStep.PreparingData,
        BootStep.LoadingMetadata,
    ];

    // The calls the server makes, in the order it makes them (BootOrchestrator, ServerBootstrapper, HostLifecycleHooks).
    public static TheoryData<string, (string Call, BootStep Step)[]> RealSequences() =>
        new()
        {
            {
                "setup path: sign-in after the setup web server",
                [
                    .. DataSteps.Select(s => ("skip", s)),
                    ("begin", BootStep.CheckingSignIn),
                    ("complete", BootStep.CheckingSignIn),
                    ("begin", BootStep.WaitingForSignIn),
                    ("begin", BootStep.LoadingPlugins),
                    ("complete", BootStep.LoadingPlugins),
                    ("begin", BootStep.StartingWebServer),
                    ("complete", BootStep.StartingWebServer),
                    ("complete", BootStep.WaitingForSignIn),
                    ("begin", BootStep.Registering),
                    ("complete", BootStep.Registering),
                    ("begin", BootStep.GettingCertificate),
                    ("complete", BootStep.GettingCertificate),
                    ("begin", BootStep.StartingSecureWebServer),
                    ("complete", BootStep.StartingSecureWebServer),
                    ("complete", BootStep.Ready),
                ]
            },
            {
                "signed-in path: one secure host",
                [
                    .. DataSteps.Select(s => ("skip", s)),
                    ("begin", BootStep.CheckingSignIn),
                    ("complete", BootStep.CheckingSignIn),
                    ("skip", BootStep.WaitingForSignIn),
                    ("begin", BootStep.Registering),
                    ("complete", BootStep.Registering),
                    ("begin", BootStep.GettingCertificate),
                    ("complete", BootStep.GettingCertificate),
                    ("begin", BootStep.LoadingPlugins),
                    ("complete", BootStep.LoadingPlugins),
                    ("begin", BootStep.StartingWebServer),
                    ("complete", BootStep.StartingWebServer),
                    ("skip", BootStep.StartingSecureWebServer),
                    ("complete", BootStep.Ready),
                ]
            },
        };

    [Theory]
    [MemberData(nameof(RealSequences))]
    public void Steps_ForEveryRealSequence_NeverListADoneRowAfterAnUnfinishedRow(
        string path,
        (string Call, BootStep Step)[] calls
    )
    {
        BootProgress progress = Create();
        List<string> problems = [];

        foreach ((string call, BootStep step) in calls)
        {
            if (call == "begin")
                progress.Begin(step);
            else
                progress.Complete(step);

            IReadOnlyList<BootStepSnapshot> rows = progress.Steps;
            int firstOpen = rows.ToList()
                .FindIndex(r => r.State is BootStepState.Waiting or BootStepState.Running);
            if (firstOpen >= 0 && rows.Skip(firstOpen).Any(r => r.State == BootStepState.Done))
                problems.Add(
                    $"after {call} {step}: {string.Join(", ", rows.Select(r => $"{r.Step}={r.State}"))}"
                );
        }

        problems.Should().BeEmpty(path);
        progress.Steps.Should().OnlyContain(s => s.State == BootStepState.Done);
    }
}
