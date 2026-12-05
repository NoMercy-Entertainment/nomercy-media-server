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
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api.Dtos;

public class UserPermissionAllLibrariesTests
{
    private static UserPermissionRequest Parse(string json)
    {
        return JsonConvert.DeserializeObject<UserPermissionRequest>(json)!;
    }

    [Fact]
    public void Request_LibrariesNull_ResolvesToAll()
    {
        UserPermissionRequest request = Parse("{\"allowed\":true,\"libraries\":null}");

        request.ResolveAllLibraries().Should().BeTrue();
        request.LibraryIds().Should().BeEmpty();
    }

    [Fact]
    public void Request_ExplicitFlagFalse_WinsOverNullLibraries()
    {
        UserPermissionRequest request = Parse("{\"all_libraries\":false,\"libraries\":null}");

        request.ResolveAllLibraries().Should().BeFalse();
    }

    [Fact]
    public void Request_OldPayloadWithAList_LeavesTheFlagUnsent()
    {
        Ulid libraryId = Ulid.NewUlid();

        UserPermissionRequest request = Parse(
            "{\"allowed\":true,\"libraries\":[\"" + libraryId + "\"]}"
        );

        request.ResolveAllLibraries().Should().BeNull();
        request.LibraryIds().Should().Equal(libraryId);
    }

    [Fact]
    public void Request_OldPayloadWithoutLibraries_IsStillNoLibrariesAndNoFlag()
    {
        UserPermissionRequest request = Parse("{\"allowed\":true}");

        request.ResolveAllLibraries().Should().BeNull();
        request.LibraryIds().Should().BeEmpty();
    }

    [Fact]
    public void Response_PermissionsRequestFromUser_CarriesAllLibraries()
    {
        User user = new()
        {
            Id = Guid.NewGuid(),
            Email = "viewer@example.com",
            Name = "Viewer",
            AllLibraries = true,
        };

        JObject json = JObject.Parse(JsonConvert.SerializeObject(new UserPermissionRequest(user)));

        json["all_libraries"]!.Value<bool>().Should().BeTrue();
        json["libraries"]!.Should().BeOfType<JArray>();
    }

    [Fact]
    public void Response_UserListItem_CarriesAllLibraries()
    {
        User user = new()
        {
            Id = Guid.NewGuid(),
            Email = "viewer@example.com",
            Name = "Viewer",
            AllLibraries = true,
        };

        JObject json = JObject.Parse(
            JsonConvert.SerializeObject(new PermissionsResponseItemDto(user))
        );

        json["all_libraries"]!.Value<bool>().Should().BeTrue();
    }
}
