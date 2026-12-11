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

using Newtonsoft.Json.Linq;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>
/// The shape of a Rune answer: its slots (key, link, update rules, components) and every prop path
/// of every component with the kind of its value. Two answers from different data have the same shape.
/// </summary>
public static class AnswerShape
{
    public static SortedSet<string> Of(JObject answer)
    {
        SortedSet<string> shape = [];

        if (answer["slots"] is JArray slots)
        {
            foreach (JObject slot in slots.OfType<JObject>())
                AddSlot(slot, shape);
        }
        else
        {
            AddSlot(answer, shape);
        }

        return shape;
    }

    /// <summary>Every line of the engine shape the page lacks, and every line only the page has.</summary>
    public static List<string> Differences(string file, JObject engine, JObject page)
    {
        SortedSet<string> expected = Of(engine);
        SortedSet<string> actual = Of(page);
        List<string> lines = [];

        lines.AddRange(expected.Except(actual).Select(line => $"{file} | page lacks | {line}"));
        lines.AddRange(actual.Except(expected).Select(line => $"{file} | only page | {line}"));

        return lines;
    }

    private static void AddSlot(JObject slot, SortedSet<string> shape)
    {
        string name = slot["key"] switch
        {
            JArray { Count: > 0 } key => key.Last!.ToString(),
            _ => "(page)",
        };
        string prefix = $"slot {name}";

        shape.Add($"{prefix} link {Text(slot["link"])}");
        shape.Add($"{prefix} update {Text(slot["update"])}");

        if (slot["components"] is not JArray components)
            return;

        foreach (JObject component in components.OfType<JObject>())
        {
            shape.Add($"{prefix} has {component["component"]}");
            AddComponent(component, shape);
        }
    }

    private static string Text(JToken? token) =>
        token switch
        {
            null => "(none)",
            JValue value => value.ToString(),
            _ => token.ToString(Newtonsoft.Json.Formatting.None),
        };

    private static void AddComponent(JObject component, SortedSet<string> shape)
    {
        string name = component["component"]?.ToString() ?? "(unnamed)";

        foreach (JProperty property in component.Properties())
        {
            if (property.Name == "component")
                continue;

            AddValue(name, property.Name, property.Value, shape);
        }
    }

    private static void AddValue(
        string component,
        string path,
        JToken value,
        SortedSet<string> shape
    )
    {
        switch (value)
        {
            case JObject child when child["component"] is not null:
                shape.Add($"{component} {path} -> {child["component"]}");
                AddComponent(child, shape);
                break;
            case JObject child:
                shape.Add($"{component} {path}: object");
                foreach (JProperty property in child.Properties())
                    AddValue(component, $"{path}.{property.Name}", property.Value, shape);
                break;
            case JArray list:
                shape.Add($"{component} {path}: list");
                foreach (JToken item in list)
                    AddValue(component, $"{path}[]", item, shape);
                break;
            default:
                shape.Add($"{component} {path}: {value.Type.ToString().ToLowerInvariant()}");
                break;
        }
    }
}
