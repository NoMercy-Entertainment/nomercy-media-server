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

using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaPermissionCatalogTests
{
    private static readonly MediaPermissionLevel[] Levels = Enum.GetValues<MediaPermissionLevel>();

    private static bool IsLowercaseDotted(string key)
    {
        string[] parts = key.Split('.');
        return parts.Length == 2
            && parts.All(part => part.Length > 0 && part.All(char.IsAsciiLetterLower));
    }

    [Fact]
    public void All_HoldsEveryKeyOnce()
    {
        List<string> keys = MediaPermissionCatalog
            .All.Select(definition => definition.Key)
            .ToList();

        keys.Should().OnlyHaveUniqueItems();
        MediaPermissionCatalog.Keys.Should().BeEquivalentTo(keys);
    }

    [Fact]
    public void All_UsesLowercaseDottedKeys()
    {
        IEnumerable<string> badKeys = MediaPermissionCatalog.Keys.Where(key =>
            !IsLowercaseDotted(key)
        );

        badKeys.Should().BeEmpty();
    }

    [Fact]
    public void All_GivesEveryKeyACategory()
    {
        IEnumerable<string> withoutCategory = MediaPermissionCatalog
            .All.Where(definition => string.IsNullOrWhiteSpace(definition.Category))
            .Select(definition => definition.Key);

        withoutCategory.Should().BeEmpty();
    }

    [Fact]
    public void KeysAt_PutsEveryKeyInExactlyOneLevel()
    {
        List<string> perLevel = Levels
            .SelectMany(level => MediaPermissionCatalog.KeysAt(level))
            .ToList();

        perLevel.Should().OnlyHaveUniqueItems();
        perLevel.Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void ViewerRole_HoldsTheFourGuestKeys()
    {
        MediaRole.Viewer.Keys.Should().Contain(GuestPermission.Grantable);
        MediaPermissionCatalog
            .KeysAt(MediaPermissionLevel.Viewer)
            .Should()
            .Contain(GuestPermission.Grantable);
    }

    [Fact]
    public void GuestRole_HoldsNothing()
    {
        MediaRole.Guest.Keys.Should().BeEmpty();
    }

    [Fact]
    public void OwnerRole_HoldsEveryKey()
    {
        MediaRole.Owner.Keys.Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void ManagerRole_HoldsNoOwnerKey()
    {
        MediaRole
            .Manager.Keys.Should()
            .NotIntersectWith(MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Owner));
    }

    [Fact]
    public void ManagerRole_HoldsTheOpticalKey()
    {
        MediaRole.Manager.Holds(MediaPermissionKeys.OpticalUse).Should().BeTrue();
    }

    [Fact]
    public void All_MarksEveryOwnerKeySensitive()
    {
        IEnumerable<string> notSensitive = MediaPermissionCatalog
            .All.Where(definition =>
                definition.Level == MediaPermissionLevel.Owner && !definition.IsSensitive
            )
            .Select(definition => definition.Key);

        notSensitive.Should().BeEmpty();
    }

    [Fact]
    public void All_MarksNoViewerKeySensitive()
    {
        IEnumerable<string> sensitive = MediaPermissionCatalog
            .All.Where(definition =>
                definition.Level == MediaPermissionLevel.Viewer && definition.IsSensitive
            )
            .Select(definition => definition.Key);

        sensitive.Should().BeEmpty();
    }

    [Fact]
    public void Contains_Refuses_AnUnknownKey()
    {
        MediaPermissionCatalog.Contains("playback.teleport").Should().BeFalse();
    }
}
