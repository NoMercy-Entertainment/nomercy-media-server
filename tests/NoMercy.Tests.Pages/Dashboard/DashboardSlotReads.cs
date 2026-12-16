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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Activity;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Activity;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.Pages.Dashboard;

/// <summary>Reads what a dashboard slot answered, so a data test names the values it expects.</summary>
internal static class DashboardSlotReads
{
    /// <summary>The row id of every row, each with the cell of <paramref name="column"/>.</summary>
    public static Dictionary<string, string> ById(NMDataTable? table, string column) =>
        Enumerable
            .Range(0, table!.Rows!.Count)
            .ToDictionary(
                index => table.Rows![index].Id,
                index => DashboardPages.Cell(table, index, column)
            );

    /// <summary>The feed reader both activity pages use, over a real database with the default feed size.</summary>
    public static ActivityFeedReader FeedOf(IDbContextFactory<MediaContext> database)
    {
        Mock<IConfigurationStore> config = new();
        config.Setup(c => c.GetValue(ActivityLogSettings.FeedSizeKey)).Returns((string?)null);

        return new(new ActivityQueries(database), new ActivityLogSettings(config.Object));
    }

    /// <summary>One activity log row of <paramref name="user"/>, at a made-up time.</summary>
    public static ActivityLog Logged(string type, Guid user, int minute, Ulid? device = null) =>
        new()
        {
            Category = ActivityCategory.Playback,
            Type = type,
            Time = new(2026, 12, 10, 20, minute, 0, DateTimeKind.Utc),
            UserId = user,
            DeviceId = device,
        };

    /// <summary>The action name of every form field, each with the value the form shows in it.</summary>
    public static Dictionary<string, string> FieldValues(NMContainer? form)
    {
        Dictionary<string, string> values = [];
        CollectFields(JsonSerializer.SerializeToElement(form, form!.GetType()), values);
        return values;
    }

    private static void CollectFields(JsonElement element, Dictionary<string, string> values)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (
                    element.TryGetProperty("Action", out JsonElement action)
                    && action.ValueKind == JsonValueKind.String
                    && element.TryGetProperty("Value", out JsonElement value)
                )
                    values[action.GetString()!] = value.ValueKind switch
                    {
                        JsonValueKind.Null => string.Empty,
                        _ => value.ToString(),
                    };

                foreach (JsonProperty member in element.EnumerateObject())
                    CollectFields(member.Value, values);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                    CollectFields(item, values);
                break;
        }
    }

    /// <summary>Every string value in the slot answer, whole and exact, so a label or an id is matched as a value.</summary>
    public static List<string> Strings(object? answer)
    {
        List<string> found = [];
        Collect(
            JsonSerializer.SerializeToElement(answer, answer?.GetType() ?? typeof(object)),
            found
        );
        return found;
    }

    private static void Collect(JsonElement element, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                found.Add(element.GetString()!);
                break;
            case JsonValueKind.Object:
                foreach (JsonProperty member in element.EnumerateObject())
                    Collect(member.Value, found);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                    Collect(item, found);
                break;
        }
    }

    /// <summary>The slot answer as the JSON text a client receives.</summary>
    public static string Json(object? answer) =>
        JsonSerializer.Serialize(answer, answer?.GetType() ?? typeof(object));
}
