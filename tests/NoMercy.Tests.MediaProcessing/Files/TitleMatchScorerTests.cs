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
using NoMercy.MediaProcessing.Files;

namespace NoMercy.Tests.MediaProcessing.Files;

public class TitleMatchScorerTests
{
    private sealed record Candidate(int Id, string Title, DateTime? Date);

    private static Candidate? Pick(
        string parsedTitle,
        string? parsedYear,
        params Candidate[] all
    ) =>
        TitleMatchScorer.PickBest(
            all,
            candidate => [candidate.Title],
            candidate => candidate.Date,
            parsedTitle,
            parsedYear,
            tieBreakers: []
        );

    [Fact]
    public void An_exact_title_is_chosen_over_an_earlier_longer_title()
    {
        Candidate? best = Pick(
            "Harbor Lights",
            null,
            new Candidate(1, "Harbor Lights Behind the Scenes", null),
            new Candidate(2, "Harbor Lights", null)
        );

        best.Should().NotBeNull();
        best!.Id.Should().Be(2);
    }

    [Fact]
    public void The_year_breaks_a_tie_between_equal_titles()
    {
        Candidate? best = Pick(
            "Harbor Lights",
            "2026",
            new Candidate(1, "Harbor Lights", new DateTime(2001, 1, 1)),
            new Candidate(2, "Harbor Lights", new DateTime(2026, 5, 1))
        );

        best!.Id.Should().Be(2);
    }

    [Fact]
    public void A_best_candidate_below_the_confidence_floor_is_refused()
    {
        Pick("Harbor Lights", null, new Candidate(1, "Zebra Quarry", null)).Should().BeNull();
    }

    [Fact]
    public void No_candidates_give_no_match()
    {
        Pick("Harbor Lights", null).Should().BeNull();
    }

    [Fact]
    public void Two_candidates_within_ten_points_need_attention_instead_of_a_guess()
    {
        Pick(
                "Harbor Lights",
                null,
                new Candidate(1, "Harbor Lights", new DateTime(1995, 1, 1)),
                new Candidate(2, "Harbor Lights", new DateTime(1986, 1, 1))
            )
            .Should()
            .BeNull();
    }

    [Fact]
    public void A_year_one_off_still_beats_a_far_off_year_of_the_same_title()
    {
        Candidate? best = Pick(
            "Harbor Lights",
            "2001",
            new Candidate(1, "Harbor Lights", new DateTime(1990, 1, 1)),
            new Candidate(2, "Harbor Lights", new DateTime(2002, 1, 1))
        );

        best!.Id.Should().Be(2);
    }

    [Fact]
    public void An_exact_year_beats_a_year_one_off()
    {
        Candidate? best = Pick(
            "Harbor Lights",
            "2001",
            new Candidate(1, "Harbor Lights", new DateTime(2002, 1, 1)),
            new Candidate(2, "Harbor Lights", new DateTime(2001, 1, 1))
        );

        best!.Id.Should().Be(2);
    }

    [Fact]
    public void A_file_named_Heat_without_a_year_asks_instead_of_guessing_between_two_Heats()
    {
        Pick(
                "Heat",
                null,
                new Candidate(1, "Heat", new DateTime(1995, 12, 15)),
                new Candidate(2, "Heat", new DateTime(1986, 4, 1))
            )
            .Should()
            .BeNull();
    }

    [Fact]
    public void A_clear_leader_over_the_runner_up_is_still_chosen()
    {
        Pick(
            "Harbor Lights",
            null,
            new Candidate(1, "Harbor Lights", null),
            new Candidate(2, "Zebra Quarry", null)
        )!
            .Id.Should()
            .Be(1);
    }
}
