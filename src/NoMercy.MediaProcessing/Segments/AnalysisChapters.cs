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

using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;

namespace NoMercy.MediaProcessing.Segments;

/// <summary>
/// Turns the stored intro, credits, recap and outro segments of one episode or
/// movie into a chapter list that covers 0..duration without a gap: the parts
/// between the segments are the main part, a part before the first segment is
/// the cold open (an intro) or the main part, a part after the credits is
/// "After credits". Titles are English, like the encoder's.
/// </summary>
public static class AnalysisChapters
{
    public const string IntroTitle = "Intro";
    public const string RecapTitle = "Recap";
    public const string OutroTitle = "Outro";
    public const string CreditsTitle = "Credits";
    public const string ColdOpenTitle = "Cold open";
    public const string AfterCreditsTitle = "After credits";
    public const string EpisodeTitle = "Episode";
    public const string MovieTitle = "Movie";

    /// <summary>A part shorter than this joins its neighbor instead of becoming a chapter.</summary>
    private const double MinPartSeconds = 1.0;

    public static List<ChapterInfo> Build(
        double durationSeconds,
        IReadOnlyList<ContentSegment> segments,
        bool isMovie
    )
    {
        if (durationSeconds <= 0)
            return [];

        string main = isMovie switch
        {
            true => MovieTitle,
            false => EpisodeTitle,
        };
        List<(string Title, double Start, double End)> parts = [];
        double cursor = 0;
        ContentSegmentType? last = null;

        foreach (
            ContentSegment segment in segments
                .Where(s => s.EndSeconds > s.StartSeconds)
                .OrderBy(s => s.StartSeconds)
        )
        {
            double start = Math.Max(segment.StartSeconds, cursor);
            double end = Math.Min(segment.EndSeconds, durationSeconds);
            if (end - start < MinPartSeconds)
                continue;

            if (start - cursor >= MinPartSeconds)
            {
                string gap = (
                    parts.Count == 0 && segment.SegmentType == ContentSegmentType.Intro,
                    last
                ) switch
                {
                    (true, _) => ColdOpenTitle,
                    (_, ContentSegmentType.Credits) => AfterCreditsTitle,
                    _ => main,
                };
                parts.Add((gap, cursor, start));
            }
            else if (parts.Count > 0)
            {
                parts[^1] = parts[^1] with { End = start };
            }

            double partStart = parts.Count switch
            {
                0 => 0,
                _ => start,
            };
            parts.Add((TitleOf(segment.SegmentType), partStart, end));
            cursor = end;
            last = segment.SegmentType;
        }

        if (parts.Count == 0)
            return [];

        if (durationSeconds - cursor >= MinPartSeconds)
            parts.Add(
                (
                    last switch
                    {
                        ContentSegmentType.Credits => AfterCreditsTitle,
                        _ => main,
                    },
                    cursor,
                    durationSeconds
                )
            );
        else
            parts[^1] = parts[^1] with { End = durationSeconds };

        return
        [
            .. parts.Select(p => new ChapterInfo(
                TimeSpan.FromSeconds(p.Start),
                TimeSpan.FromSeconds(p.End),
                p.Title
            )),
        ];
    }

    private static string TitleOf(ContentSegmentType type) =>
        type switch
        {
            ContentSegmentType.Intro => IntroTitle,
            ContentSegmentType.Recap => RecapTitle,
            ContentSegmentType.Outro => OutroTitle,
            _ => CreditsTitle,
        };
}
