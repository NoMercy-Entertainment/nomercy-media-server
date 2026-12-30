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

using System.Text;

namespace NoMercy.Api.Services.Subtitles;

/// <summary>Reads a script once, line by line, into its index.</summary>
public sealed class SubtitleIndexBuilder
{
    private const string EventsSection = "[Events]";

    private readonly StringBuilder _header = new();
    private readonly List<SubtitleIndexEntry> _events = [];
    private AssEventFormat _format = new(AssEventFormat.Canonical);
    private bool _inEvents;
    private bool _hasEvents;
    private int _number;
    private int _skipped;

    /// <summary>Null when the file has no events section.</summary>
    public static async Task<SubtitleIndex?> BuildAsync(
        Stream stream,
        long size,
        long modifiedTicks,
        int lineCap,
        CancellationToken ct
    )
    {
        AssLineReader reader = await AssLineReader.OpenAsync(stream, lineCap, ct);
        SubtitleIndexBuilder builder = new();
        while (await reader.ReadLineAsync(ct) is { } line)
            builder.Add(line);

        if (!builder._hasEvents)
            return null;

        builder._header.Append($"{EventsSection}\nFormat: {AssEventFormat.Canonical}\n");
        return new()
        {
            Size = size,
            ModifiedTicks = modifiedTicks,
            CodePage = reader.Encoding.CodePage,
            Format = builder._format.Line,
            Header = builder._header.ToString(),
            SkippedLines = builder._skipped,
            Events = builder._events,
        };
    }

    private void Add(AssLine line)
    {
        if (line.Text is not { } text)
        {
            _skipped += _inEvents ? 1 : 0;
            return;
        }

        string trimmed = text.Trim();
        if (trimmed.Equals(EventsSection, StringComparison.OrdinalIgnoreCase))
        {
            _inEvents = _hasEvents = true;
            return;
        }

        // Only here may any bracketed line end the section: embedded font data holds brackets.
        if (_inEvents && trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            _inEvents = false;

        if (_inEvents)
            AddEventLine(line, text.TrimStart());
        else
            _header.Append(text).Append('\n');
    }

    private void AddEventLine(AssLine line, string text)
    {
        if (text.StartsWith("Dialogue:", StringComparison.Ordinal))
            AddDialogue(line, text["Dialogue:".Length..].TrimStart());
        else if (text.StartsWith("Format:", StringComparison.Ordinal))
            _format = new(text["Format:".Length..].TrimStart());
        else if (!IsSilent(text))
            _skipped++;
    }

    private static bool IsSilent(string text) =>
        text.Length == 0
        || text.StartsWith(';')
        || text.StartsWith("!:", StringComparison.Ordinal)
        || text.StartsWith("Comment:", StringComparison.Ordinal);

    private void AddDialogue(AssLine line, string body)
    {
        if (!_format.TryRead(body, _number, out AssEvent read))
        {
            _skipped++;
            return;
        }

        if (read.EndMs > read.StartMs)
            _events.Add(
                new(
                    _number,
                    read.StartMs,
                    read.EndMs,
                    line.Offset,
                    line.Length,
                    Encoding.UTF8.GetByteCount(read.Data)
                )
            );
        _number++;
    }
}
