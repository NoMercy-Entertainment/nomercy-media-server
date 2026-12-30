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
using NoMercy.NmSystem.Extensions;

namespace NoMercy.MediaProcessing.Files;

/// <summary>
/// The one rule every identification path (folder scan, file watcher, Add content)
/// uses to choose among TMDB search results.
/// </summary>
public static class TitleMatchScorer
{
    public const double MinConfidence = 50.0;

    /// <summary>Points the best candidate must lead the runner-up by.</summary>
    public const double AmbiguityMargin = 10.0;

    private const double YearBonus = 25.0;

    // Release years differ by one between regions and festival versus general release.
    private const double NearYearBonus = 15.0;

    public static double Score(
        string candidateTitle,
        DateTime? candidateDate,
        string parsedTitle,
        string? parsedYear
    )
    {
        double score = FuzzyMatcher.MatchPercentage(candidateTitle, parsedTitle);
        if (int.TryParse(parsedYear, out int year) && candidateDate is { } date)
        {
            int distance = Math.Abs(date.Year - year);
            if (distance == 0)
                score += YearBonus;
            else if (distance == 1)
                score += NearYearBonus;
        }
        return score;
    }

    /// <summary>
    /// The best scored candidate, or null when its title does not look like the
    /// parsed one closely enough to trust, or when two are too close to call.
    /// </summary>
    /// <param name="names">Every name the candidate is known by; the closest one counts.</param>
    /// <param name="tieBreakers">Asked in order; one that no tied candidate passes is skipped.</param>
    public static T? PickBest<T>(
        IEnumerable<T> candidates,
        Func<T, IEnumerable<string?>> names,
        Func<T, DateTime?> date,
        string parsedTitle,
        string? parsedYear,
        IReadOnlyList<Func<T, bool>> tieBreakers
    )
        where T : class
    {
        List<(T Candidate, double Score)> ranked =
        [
            .. candidates
                .Select(candidate =>
                    (
                        Candidate: candidate,
                        Score: names(candidate)
                            .Select(name =>
                                Score(
                                    name ?? string.Empty,
                                    date(candidate),
                                    parsedTitle,
                                    parsedYear
                                )
                            )
                            .DefaultIfEmpty()
                            .Max()
                    )
                )
                .OrderByDescending(entry => entry.Score),
        ];
        if (ranked.Count == 0)
            return null;

        List<T> tied =
        [
            .. ranked
                .Where(entry => ranked[0].Score - entry.Score < AmbiguityMargin)
                .Select(entry => entry.Candidate),
        ];
        foreach (Func<T, bool> passes in tieBreakers)
        {
            if (tied.Count > 1 && tied.Any(passes))
                tied.RemoveAll(candidate => !passes(candidate));
        }

        // Too close to call: the caller skips it so the item is not guessed.
        if (tied.Count > 1)
            return null;

        double similarity = names(tied[0])
            .Select(name => FuzzyMatcher.MatchPercentage(name ?? string.Empty, parsedTitle))
            .DefaultIfEmpty()
            .Max();
        return similarity < MinConfidence ? null : tied[0];
    }
}
