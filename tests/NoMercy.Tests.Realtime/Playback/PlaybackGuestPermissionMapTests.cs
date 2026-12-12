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

using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime.Playback;
using Xunit;

namespace NoMercy.Tests.Realtime.Playback;

/// <summary>Each playback method asks a guest for one exact key; a new method has to be added here on purpose.</summary>
public sealed class PlaybackGuestPermissionMapTests
{
    private static readonly Dictionary<string, string> ExpectedKeys = new()
    {
        ["GetStateCommand"] = GuestPermission.PlaybackRead,
        ["CurrentTimeCommand"] = GuestPermission.PlaybackRead,
        ["CurrentTimeForItemCommand"] = GuestPermission.PlaybackRead,
        ["PlaybackCommand"] = GuestPermission.PlaybackControl,
        ["ChangeVolumeCommand"] = GuestPermission.PlaybackControl,
        ["SetDeviceVolumeCommand"] = GuestPermission.PlaybackControl,
        ["CrossfadeStartCommand"] = GuestPermission.PlaybackControl,
        ["CrossfadeCompleteCommand"] = GuestPermission.PlaybackControl,
        ["CrossfadeCompleteAtCommand"] = GuestPermission.PlaybackControl,
        ["ReportPositionCommand"] = GuestPermission.PlaybackControl,
        ["ReportPositionAtCommand"] = GuestPermission.PlaybackControl,
        ["ReportPositionForItemCommand"] = GuestPermission.PlaybackControl,
        ["StartPlaybackCommand"] = GuestPermission.PlaybackStart,
        ["ChangeDeviceCommand"] = GuestPermission.PlaybackStart,
        ["SetTime"] = GuestPermission.HistoryWrite,
        ["RemoveWatched"] = GuestPermission.HistoryWrite,
    };

    private static readonly PlaybackKind[] Kinds = [PlaybackKind.Video, PlaybackKind.Music];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Methods_EveryMethodOfAKind_AsksForItsExactKey(int kindIndex)
    {
        PlaybackKind kind = Kinds[kindIndex];

        foreach (PlaybackMethod method in kind.Methods.Values)
            ExpectedKeys
                .Should()
                .Contain(new KeyValuePair<string, string>(method.Name, method.Permission));
    }

    [Fact]
    public void Methods_VideoAndMusicTogether_CoverExactlyTheMappedNames()
    {
        IEnumerable<string> names = Kinds
            .SelectMany(kind => kind.Methods.Values.Select(method => method.Name))
            .Distinct();

        names.Should().BeEquivalentTo(ExpectedKeys.Keys);
    }
}
