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

namespace NoMercy.Realtime.Users;

/// <summary>What a setting.changed payload must hold: a synced name and one raw value (string, number or boolean).</summary>
public static class SettingChangeRules
{
    public const string NameField = "name";
    public const string ValueField = "value";

    /// <summary>The first field that is not valid, or null when the change may be passed on.</summary>
    public static string? FirstInvalidField(JToken? payload, UserSettingsOptions options)
    {
        if (payload is not JObject change)
            return "payload";

        if (
            change[NameField] is not JValue { Value: string name }
            || !options.SyncedNames.Contains(name)
        )
            return NameField;

        if (change[ValueField] is not JValue value || !IsRaw(value, options))
            return ValueField;

        return null;
    }

    private static bool IsRaw(JValue value, UserSettingsOptions options) =>
        value.Type switch
        {
            JTokenType.Boolean or JTokenType.Integer => true,
            JTokenType.Float => double.IsFinite(value.Value<double>()),
            JTokenType.String => value.Value<string>()!.Length <= options.MaxTextLength,
            _ => false,
        };
}
