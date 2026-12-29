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

using System.Globalization;

namespace NoMercy.Api.Services.Subtitles;

/// <summary>A script's own <c>Format:</c> line for events, and how a line in it reads.</summary>
public sealed class AssEventFormat
{
    // libass reads a chunk against this order: it needs Layer, Start and End first.
    public const string Canonical =
        "Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text";

    private readonly string[] _fields;

    public AssEventFormat(string line)
    {
        Line = line;
        _fields = [.. line.Split(',').Select(field => field.Trim().ToLowerInvariant())];
    }

    public string Line { get; }

    public bool TryRead(string body, int number, out AssEvent read)
    {
        read = default;
        if (Split(body) is not { } values)
            return false;

        if (
            !TryReadTime(values.GetValueOrDefault("start"), out long start)
            || !TryReadTime(values.GetValueOrDefault("end"), out long end)
        )
            return false;

        // An SSA "Marked" field or a bad layer reads as layer 0.
        _ = int.TryParse(
            values.GetValueOrDefault("layer"),
            CultureInfo.InvariantCulture,
            out int layer
        );
        string name = values.GetValueOrDefault("name") ?? values.GetValueOrDefault("actor", "");
        string data = string.Join(
            ',',
            number.ToString(CultureInfo.InvariantCulture),
            layer.ToString(CultureInfo.InvariantCulture),
            values.GetValueOrDefault("style", "Default"),
            name,
            values.GetValueOrDefault("marginl", "0"),
            values.GetValueOrDefault("marginr", "0"),
            values.GetValueOrDefault("marginv", "0"),
            values.GetValueOrDefault("effect", ""),
            values["text"]
        );
        read = new(start, end, data);
        return true;
    }

    // Text is the last field and keeps its commas; libass needs it last too.
    private Dictionary<string, string>? Split(string body)
    {
        if (_fields[^1] != "text")
            return null;

        Dictionary<string, string> values = [];
        int from = 0;
        foreach (string field in _fields.AsSpan(0, _fields.Length - 1))
        {
            int comma = body.IndexOf(',', from);
            if (comma < 0)
                return null;

            values[field] = body[from..comma].Trim();
            from = comma + 1;
        }

        values["text"] = body[from..].TrimEnd(' ', '\t', '\r');
        return values;
    }

    // H:MM:SS.cc as libass reads it: the last part counts hundredths.
    private static bool TryReadTime(string? text, out long milliseconds)
    {
        milliseconds = 0;
        string[] parts = (text ?? "").Split(':', '.');
        if (parts.Length != 4)
            return false;

        Span<int> numbers = stackalloc int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (
                !int.TryParse(
                    parts[i],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out numbers[i]
                )
            )
                return false;
        }

        milliseconds =
            ((numbers[0] * 60L + numbers[1]) * 60 + numbers[2]) * 1000 + numbers[3] * 10L;
        return true;
    }
}
