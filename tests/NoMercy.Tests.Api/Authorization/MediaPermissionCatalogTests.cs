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

using System.Collections.Frozen;
using System.Reflection;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaPermissionCatalogTests
{
    private static readonly MediaPermissionLevel[] Levels = Enum.GetValues<MediaPermissionLevel>();

    private static List<FieldInfo> KeyConstants() =>
        typeof(MediaPermissionKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .ToList();

    private static string PascalCaseOf(string key) =>
        string.Concat(key.Split('.').Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    [Fact]
    public void KeyConstants_AreExactlyTheCatalogKeys()
    {
        List<string> constants = KeyConstants()
            .Select(field => field.GetRawConstantValue())
            .OfType<string>()
            .ToList();

        constants.Should().OnlyHaveUniqueItems();
        constants.Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void KeyConstants_AreNamedAfterTheirKey()
    {
        List<string> misnamed = KeyConstants()
            .Where(field =>
                field.GetRawConstantValue() is string key && field.Name != PascalCaseOf(key)
            )
            .Select(field => field.Name)
            .ToList();

        misnamed.Should().BeEmpty();
    }

    [Fact]
    public void Level_HasViewerManagerAndOwner()
    {
        Enum.GetNames<MediaPermissionLevel>().Should().Equal("Viewer", "Manager", "Owner");
    }

    [Fact]
    public void OpticalUse_IsTheOnlyAddOn_AtTheManagerLevel()
    {
        List<MediaPermissionDefinition> addOns = MediaPermissionCatalog
            .All.Where(definition => definition.IsAddOn)
            .ToList();

        addOns.Should().ContainSingle().Which.Key.Should().Be(MediaPermissionKeys.OpticalUse);
        addOns[0].Level.Should().Be(MediaPermissionLevel.Manager);
    }

    [Fact]
    public void Keys_AndEveryRoleBundle_AreFrozenSets()
    {
        MediaPermissionCatalog.Keys.Should().BeAssignableTo<FrozenSet<string>>();
        MediaRole.Owner.Keys.Should().BeAssignableTo<FrozenSet<string>>();
        MediaRole.Manager.Keys.Should().BeAssignableTo<FrozenSet<string>>();
        MediaRole.Viewer.Keys.Should().BeAssignableTo<FrozenSet<string>>();
        MediaRole.Guest.Keys.Should().BeAssignableTo<FrozenSet<string>>();
    }

    [Theory]
    [InlineData("activity.read")]
    [InlineData("activity.manage")]
    public void All_MarksTheActivityRightsSensitive(string key)
    {
        MediaPermissionCatalog
            .All.Single(definition => definition.Key == key)
            .IsSensitive.Should()
            .BeTrue();
    }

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
