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
using Newtonsoft.Json.Linq;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// The kind words come from tools/plugin-contract/contract/kinds.json, the one
/// file the C#, TypeScript and Kotlin vocabularies are all written from. A kind
/// edited by hand in any of them is a plugin that lands nowhere on one client.
/// </summary>
public class PluginKindContractTests
{
    private static JArray Kinds()
    {
        string path = RepoPaths.At("tools", "plugin-contract", "contract", "kinds.json");
        return JArray.Parse(File.ReadAllText(path));
    }

    [Fact]
    public void Every_kind_in_the_contract_is_in_PluginKind_All_in_the_same_order()
    {
        string[] declared = Kinds().Select(kind => kind.Value<string>("name")!).ToArray();

        PluginKind.All.Should().Equal(declared);
    }

    [Fact]
    public void The_top_level_kinds_are_the_ones_the_contract_marks_top_level()
    {
        string[] declared = Kinds()
            .Where(kind => kind.Value<bool>("topLevel"))
            .Select(kind => kind.Value<string>("name")!)
            .ToArray();

        PluginKind.TopLevel.Should().Equal(declared);
        PluginKind.All.Where(PluginKind.IsTopLevel).Should().Equal(declared);
    }

    [Fact]
    public void Every_kind_a_slot_uses_is_a_declared_kind()
    {
        string path = RepoPaths.At("tools", "plugin-contract", "contract", "slots.json");
        string[] used = JArray.Parse(File.ReadAllText(path))
            .Select(slot => slot.Value<string>("kind")!)
            .Distinct()
            .ToArray();

        used.Should().BeSubsetOf(PluginKind.All);
    }
}
