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

using System.Reflection;
using NoMercy.Authorization;
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Realtime.Rooms;

[Trait("Category", "Unit")]
public sealed class RoomKeysTests
{
    private static readonly string[] RuledByIdentity = [RoomNames.UserKind, RoomNames.DeviceKind];

    private static readonly string[] RuledByTheirOwnAccess =
    [
        RoomNames.TranscodeKind,
        RoomNames.MusicSessionKind,
        RoomNames.VideoSessionKind,
        RoomNames.PluginKind,
    ];

    [Theory]
    [InlineData(RoomNames.Server, MediaPermissionLevel.Viewer)]
    [InlineData(RoomNames.PageKind, MediaPermissionLevel.Viewer)]
    [InlineData(RoomNames.AnalysisKind, MediaPermissionLevel.Viewer)]
    [InlineData(RoomNames.Dashboard, MediaPermissionLevel.Manager)]
    [InlineData(RoomNames.Ripper, MediaPermissionLevel.Owner)]
    [InlineData(RoomNames.Drives, MediaPermissionLevel.Owner)]
    [InlineData(RoomNames.Activity, MediaPermissionLevel.Owner)]
    [InlineData(RoomNames.JobKind, MediaPermissionLevel.Owner)]
    public void Of_ForAMemberRoomKind_NamesAKeyAtTheLevelOfTheBaseRule(
        string kind,
        MediaPermissionLevel level
    )
    {
        string? key = RoomKeys.Of(kind);

        MediaPermissionCatalog
            .All.Single(definition => definition.Key == key)
            .Level.Should()
            .Be(level);
    }

    [Fact]
    public void Of_ForEveryRoomKind_IsKeyedOrRuledByIdentityOrByItsOwnAccess()
    {
        List<string> kinds = typeof(RoomNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.Name != nameof(RoomNames.PluginEventsRoom))
            .Select(field => RoomNames.KindOf((string)field.GetRawConstantValue()!))
            .Distinct()
            .ToList();

        List<string> unruled = kinds
            .Where(kind => RoomKeys.Of(kind) is null)
            .Except(RuledByIdentity)
            .Except(RuledByTheirOwnAccess)
            .ToList();

        unruled.Should().BeEmpty();
        kinds.Should().Contain(RoomNames.Activity);
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData(RoomNames.UserKind)]
    [InlineData(RoomNames.PluginKind)]
    public void Of_ForAKindWithoutAMemberKey_IsNull(string kind)
    {
        RoomKeys.Of(kind).Should().BeNull();
    }
}
