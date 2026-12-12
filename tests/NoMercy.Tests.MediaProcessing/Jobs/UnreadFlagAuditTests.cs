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

using System.Text.RegularExpressions;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// A flag or setting that is stored but never read gates nothing, so the work it
/// was meant to gate runs anyway (the palette generation runaway, #107). Two
/// shapes are found by name: a settable option property that no other code
/// mentions, and a Configuration key that is only ever written. A name that is
/// mentioned elsewhere counts as read, so this is a lower bound, not proof.
/// </summary>
[Trait("Category", "Unit")]
public partial class UnreadFlagAuditTests
{
    // Public contracts and persisted settings that stay although nothing in src reads them.
    private static readonly Dictionary<string, string> KeptMembers = new()
    {
        ["NoMercy.Encoder/Profiles/HlsDerivatives.cs::GenerateMetadataJson"] =
            "serialized in user encoder profile JSON; old profiles carry it",
        ["NoMercy.Encoder/Profiles/HlsDerivatives.cs::WriteOriginalFilename"] =
            "serialized in user encoder profile JSON; old profiles carry it",
        ["NoMercy.PluginSdk.Abstractions/Facades/PluginWorker.cs::RestartOnCrash"] =
            "plugin SDK contract that plugin authors compile against",
        ["NoMercy.PluginSdk.Abstractions/Library/PluginEpgProgram.cs::IsNew"] =
            "plugin SDK contract that plugin authors compile against",
        ["NoMercy.PluginSdk.Abstractions/Live/PluginProviderLimits.cs::ShareOneUpstream"] =
            "plugin SDK contract that plugin authors compile against",
        ["NoMercy.PluginSdk.Abstractions/Media/PluginProxyRequest.cs::FollowRedirects"] =
            "plugin SDK contract that plugin authors compile against",
    };

    private static readonly Dictionary<string, string> KeptConfigKeys = new()
    {
        ["logLevel"] =
            "dashboard setting that users already saved; a boot reader is a separate fix",
        ["internalIp"] =
            "dashboard and CLI setting that users already saved; a boot reader is a separate fix",
        ["externalIp"] = "CLI setting that users already saved; a boot reader is a separate fix",
    };

    [Fact]
    public void Source_NoOptionPropertyIsStoredButNeverRead()
    {
        Dictionary<string, string> files = LoadSource();

        List<string> unread = FindUnreadMembers(files)
            .Where(member => !KeptMembers.ContainsKey(member))
            .ToList();

        unread
            .Should()
            .BeEmpty(
                "a setting nothing reads gates nothing; read it, remove it, or list it in KeptMembers with the reason"
            );
    }

    [Fact]
    public void Source_NoConfigurationKeyIsWrittenButNeverRead()
    {
        Dictionary<string, string> files = LoadSource();

        List<string> unread = FindUnreadConfigKeys(files)
            .Where(key => !KeptConfigKeys.ContainsKey(key))
            .ToList();

        unread
            .Should()
            .BeEmpty(
                "a Configuration row nothing reads is dead weight; read it, stop writing it, or list it in KeptConfigKeys with the reason"
            );
    }

    [Fact]
    public void KeptLists_EveryEntryStillMatches()
    {
        Dictionary<string, string> files = LoadSource();

        HashSet<string> members = FindUnreadMembers(files).ToHashSet();
        HashSet<string> keys = FindUnreadConfigKeys(files).ToHashSet();

        KeptMembers.Keys.Where(member => !members.Contains(member)).Should().BeEmpty();
        KeptConfigKeys.Keys.Where(key => !keys.Contains(key)).Should().BeEmpty();
    }

    [Fact]
    public void Rule_FlagsAnOptionPropertyThatNothingReads()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/WidgetOptions.cs"] =
                "public class WidgetOptions\n{\n    public bool NeverReadFlag { get; set; }\n}",
        };

        FindUnreadMembers(files)
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be("Made.Up/WidgetOptions.cs::NeverReadFlag");
    }

    [Fact]
    public void Rule_FlagsABoolPropertyOnAnyType()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/Thing.cs"] =
                "public class Thing\n{\n    public bool OrphanSwitch { get; init; }\n}",
        };

        FindUnreadMembers(files).Should().ContainSingle();
    }

    [Fact]
    public void Rule_PassesAPropertyThatAnotherFileReads()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/WidgetOptions.cs"] =
                "public class WidgetOptions\n{\n    public bool ReadFlag { get; set; }\n}",
            ["Made.Up/Widget.cs"] = "if (options.ReadFlag) { Run(); }",
        };

        FindUnreadMembers(files).Should().BeEmpty();
    }

    [Fact]
    public void Rule_PassesAWirePropertyWithAJsonName()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/WidgetOptions.cs"] =
                "public class WidgetOptions\n{\n    [JsonProperty(\"wire_flag\")]\n    public bool WireFlag { get; set; }\n}",
        };

        FindUnreadMembers(files).Should().BeEmpty();
    }

    [Fact]
    public void Rule_FlagsAConfigurationKeyThatIsOnlyWritten()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/Writer.cs"] = "await store.SetValueAsync(\"neverReadKey\", value);",
        };

        FindUnreadConfigKeys(files).Should().ContainSingle().Which.Should().Be("neverReadKey");
    }

    [Fact]
    public void Rule_PassesAConfigurationKeyThatIsAlsoRead()
    {
        Dictionary<string, string> files = new()
        {
            ["Made.Up/Writer.cs"] = "await store.SetValueAsync(\"readKey\", value);",
            ["Made.Up/Reader.cs"] = "string? value = store.GetValue(\"readKey\");",
        };

        FindUnreadConfigKeys(files).Should().BeEmpty();
    }

    private static Dictionary<string, string> LoadSource()
    {
        Dictionary<string, string> files = new();

        foreach (string file in RepoPaths.SourceFiles())
        {
            string relative = Path.GetRelativePath(RepoPaths.Src, file).Replace('\\', '/');

            if (relative.Contains("/Migrations/", StringComparison.Ordinal))
                continue;

            files[relative] = File.ReadAllText(file);
        }

        return files;
    }

    // Response models of outside services mirror the other side's shape, so unread fields stay.
    private static bool IsOutsideModel(string relative) =>
        relative.StartsWith("NoMercy.Setup/Dto/", StringComparison.Ordinal)
        || (
            relative.StartsWith("NoMercy.Providers/", StringComparison.Ordinal)
            && relative.Contains("/Models/", StringComparison.Ordinal)
        );

    private static Dictionary<string, int> CountWords(Dictionary<string, string> files)
    {
        Dictionary<string, int> counts = new();

        foreach (string source in files.Values)
        {
            foreach (Match match in WordPattern().Matches(source))
                counts[match.Value] = counts.GetValueOrDefault(match.Value) + 1;
        }

        return counts;
    }

    private static List<string> FindUnreadMembers(Dictionary<string, string> files)
    {
        Dictionary<string, int> counts = CountWords(files);
        List<string> unread = [];

        foreach ((string relative, string source) in files)
        {
            if (IsOutsideModel(relative))
                continue;

            foreach (Match property in PropertyPattern().Matches(source))
            {
                string name = property.Groups["name"].Value;
                string typeName = LastTypeName(source[..property.Index]);
                bool isFlag = property.Groups["type"].Value == "bool";

                if (!isFlag && !SettingTypePattern().IsMatch(typeName))
                    continue;

                if (HasJsonAttribute(source[..property.Index]))
                    continue;

                if (counts.GetValueOrDefault(name) == 1)
                    unread.Add($"{relative}::{name}");
            }
        }

        return unread;
    }

    private static List<string> FindUnreadConfigKeys(Dictionary<string, string> files)
    {
        Dictionary<string, int> writes = new();

        foreach (string source in files.Values)
        {
            foreach (Match write in KeyWritePattern().Matches(source))
            {
                string key = write.Groups["key"].Value;
                writes[key] = writes.GetValueOrDefault(key) + 1;
            }
        }

        List<string> unread = [];

        foreach ((string key, int writeCount) in writes)
        {
            string literal = $"\"{key}\"";
            int mentions = files.Values.Sum(source => CountOccurrences(source, literal));

            if (mentions == writeCount)
                unread.Add(key);
        }

        return unread;
    }

    private static int CountOccurrences(string source, string literal)
    {
        int count = 0;
        int index = source.IndexOf(literal, StringComparison.Ordinal);

        while (index >= 0)
        {
            count++;
            index = source.IndexOf(literal, index + literal.Length, StringComparison.Ordinal);
        }

        return count;
    }

    private static string LastTypeName(string before)
    {
        MatchCollection types = TypeNamePattern().Matches(before);
        return types.Count == 0 ? string.Empty : types[^1].Groups["name"].Value;
    }

    private static bool HasJsonAttribute(string before)
    {
        string[] lines = before.TrimEnd('\n', '\r').Split('\n');

        for (int i = lines.Length - 1; i >= 0 && lines[i].TrimStart().StartsWith('['); i--)
        {
            if (JsonAttributePattern().IsMatch(lines[i]))
                return true;
        }

        return false;
    }

    [GeneratedRegex(@"\b[A-Za-z_]\w*\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WordPattern();

    [GeneratedRegex(
        @"^[ \t]*public\s+(?:required\s+)?(?<type>bool|int|long|double|string)\??\s+(?<name>\w+)\s*\{\s*get;\s*(?:set|init);\s*\}",
        RegexOptions.Multiline,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PropertyPattern();

    [GeneratedRegex(
        @"\b(?:class|record|struct)\s+(?<name>\w+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex TypeNamePattern();

    [GeneratedRegex(
        @"(?:Options|Settings|Configuration|Features|Derivatives|Config)$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SettingTypePattern();

    [GeneratedRegex(
        @"\[\s*(?:JsonProperty|JsonPropertyName|JsonIgnore|JsonConverter)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex JsonAttributePattern();

    [GeneratedRegex(
        @"(?:SetValueAsync|UpsertConfigAsync|UpsertConfig|options\.Add)\(\s*(?:db,\s*)?""(?<key>[A-Za-z][\w.\-:]*)""",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex KeyWritePattern();
}
