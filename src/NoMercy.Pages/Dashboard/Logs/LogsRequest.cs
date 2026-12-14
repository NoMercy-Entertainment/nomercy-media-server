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

using Newtonsoft.Json;
using NoMercy.NmSystem.Dto;
using NoMercy.Pages.Dashboard.Tables;

namespace NoMercy.Pages.Dashboard.Logs;

/// <summary>What a client sends to the logs slot: the sort and the filters. Every field is optional.</summary>
public sealed record LogsRequest : TableSort
{
    public const string LevelField = "level";
    public const string TypeField = "type";
    public const string TextField = "filter";

    [JsonProperty(LevelField)]
    public string? Level { get; init; }

    [JsonProperty(TypeField)]
    public string? Type { get; init; }

    [JsonProperty(TextField)]
    public string? Text { get; init; }
}

internal static class LogsRequestExtensions
{
    /// <summary>The same match the old list makes: type and level by name, the text inside the message.</summary>
    public static bool Matches(this LogsRequest? request, LogEntry entry) =>
        request is null
        || (
            Same(request.Type, entry.Type)
            && Same(request.Level, entry.Level)
            && (
                string.IsNullOrEmpty(request.Text)
                || entry.Message.Contains(request.Text, StringComparison.OrdinalIgnoreCase)
            )
        );

    private static bool Same(string? wanted, string actual) =>
        string.IsNullOrEmpty(wanted) || string.Equals(wanted, actual, StringComparison.OrdinalIgnoreCase);
}
