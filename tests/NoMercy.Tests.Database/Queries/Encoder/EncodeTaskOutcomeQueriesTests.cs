// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Queries.Encoder;

namespace NoMercy.Tests.Database.Queries.Encoder;

public sealed class EncodeTaskOutcomeQueriesTests
{
    private const string Group = "example-run";
    private const string OtherGroup = "other-run";
    private const string FirstPass = "Pass1";
    private const string SecondPass = "Pass2";
    private const string FirstTask = "example-pass-one";
    private const string SecondTask = "example-pass-two";
    private const string OtherTask = "other-pass-one";

    [Fact]
    public async Task First_outcome_of_kind_matches_the_run_and_pass()
    {
        using InMemoryMedia media = Seed();
        await using MediaContext context = media.CreateDbContext();

        EncodeTaskOutcome? outcome = await context.FirstOutcomeOfKindAsync(Group, FirstPass);

        outcome.Should().NotBeNull().And.BeEquivalentTo(Outcome(FirstTask, Group, FirstPass));
        context.ChangeTracker.Entries<EncodeTaskOutcome>().Should().BeEmpty();
    }

    [Fact]
    public async Task Task_outcomes_match_both_the_run_and_the_requested_ids()
    {
        using InMemoryMedia media = Seed();
        await using MediaContext context = media.CreateDbContext();

        List<EncodeTaskOutcome> outcomes = await context.OutcomesForTasksAsync(
            Group,
            [FirstTask, FirstTask, OtherTask]
        );

        outcomes.Select(outcome => outcome.TaskId).Should().Equal(FirstTask);
        context.ChangeTracker.Entries<EncodeTaskOutcome>().Should().BeEmpty();
    }

    [Fact]
    public async Task Group_outcomes_include_all_passes_of_the_run()
    {
        using InMemoryMedia media = Seed();
        await using MediaContext context = media.CreateDbContext();

        List<EncodeTaskOutcome> outcomes = await context.OutcomesForGroupAsync(Group);

        outcomes.Select(outcome => outcome.TaskId).Should().BeEquivalentTo([FirstTask, SecondTask]);
        context.ChangeTracker.Entries<EncodeTaskOutcome>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_bundle_retry_updates_existing_results_and_inserts_new_results()
    {
        const string AddedTask = "example-new-stream";
        using InMemoryMedia media = new(Outcome(FirstTask, Group, FirstPass));
        await using MediaContext writer = media.CreateDbContext();

        await writer.RecordTaskOutcomesAsync([FirstTask, AddedTask], taskId =>
            SuccessfulOutcome(taskId)
        );

        await using MediaContext reader = media.CreateDbContext();
        List<EncodeTaskOutcome> outcomes = await reader.OutcomesForGroupAsync(Group);

        outcomes.Should().BeEquivalentTo([SuccessfulOutcome(AddedTask), UpdatedFirstOutcome()]);
    }

    private static InMemoryMedia Seed() =>
        new(
            Outcome(OtherTask, OtherGroup, FirstPass),
            Outcome(SecondTask, Group, SecondPass),
            Outcome(FirstTask, Group, FirstPass)
        );

    private static EncodeTaskOutcome Outcome(string taskId, string groupTag, string kind) =>
        new()
        {
            TaskId = taskId,
            GroupTag = groupTag,
            Kind = kind,
            ParentJobId = 12,
            Success = false,
            ErrorMessage = "Example encoder error",
            CompletedAt = DateTime.UnixEpoch,
        };

    private static EncodeTaskOutcome SuccessfulOutcome(string taskId) =>
        new()
        {
            TaskId = taskId,
            GroupTag = Group,
            Kind = SecondPass,
            ParentJobId = 34,
            Success = true,
            OutputArtifactsJson = "/example/video.m3u8",
            CompletedAt = DateTime.UnixEpoch.AddMinutes(1),
        };

    private static EncodeTaskOutcome UpdatedFirstOutcome()
    {
        EncodeTaskOutcome outcome = SuccessfulOutcome(FirstTask);
        outcome.Kind = FirstPass;
        outcome.ParentJobId = 12;
        return outcome;
    }
}
