// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Seeds;

namespace NoMercy.Tests.Database.Queries;

public sealed class LibrarySeedQueriesTests
{
    private readonly Library _library = new()
    {
        Id = Ulid.NewUlid(),
        Title = "Music",
        Type = "music",
        AutoEncodeOnScan = true,
    };
    private readonly Driver _driver = new()
    {
        Id = Driver.SystemLocalDriverId,
        Name = "Sample",
        Type = "local",
    };
    private readonly Folder _folder = new()
    {
        Id = Ulid.NewUlid(),
        DriverId = Driver.SystemLocalDriverId,
        Path = "/one",
    };
    private readonly User _owner = new()
    {
        Id = Guid.NewGuid(),
        Name = "Sample",
        Email = "sample@example.com",
        Owner = true,
        Manage = true,
        NoTranscoding = true,
    };

    [Fact]
    public async Task Seed_updates_the_title_without_resetting_auto_encode()
    {
        using InMemoryMedia media = new(_library);
        await using MediaContext context = media.CreateDbContext();
        _library.Title = "Albums";
        _library.AutoEncodeOnScan = false;
        await LibrarySeedQueries.StoreLibrariesAsync(context, [_library]);
        Library row = await context.Libraries.AsNoTracking().SingleAsync();
        row.Title.Should().Be(_library.Title);
        row.AutoEncodeOnScan.Should().BeTrue();
    }

    [Fact]
    public async Task Folder_refresh_only_updates_the_path()
    {
        Driver other = new()
        {
            Id = Ulid.NewUlid(),
            Name = "Other",
            Type = "local",
        };
        using InMemoryMedia media = new(_driver, other, _folder);
        await using MediaContext context = media.CreateDbContext();
        _folder.Path = "/two";
        _folder.DriverId = other.Id;
        await LibrarySeedQueries.StoreFoldersAsync(context, [_folder]);
        Folder row = await context.Folders.AsNoTracking().SingleAsync();
        row.Path.Should().Be(_folder.Path);
        row.DriverId.Should().Be(_driver.Id);
    }

    [Fact]
    public async Task Repeated_folder_assignment_keeps_one_link()
    {
        using InMemoryMedia media = new(_driver, _folder, _library);
        await using MediaContext context = media.CreateDbContext();
        FolderLibrary link = new(_folder.Id, _library.Id);
        await LibrarySeedQueries.LinkFoldersAsync(context, [link]);
        await LibrarySeedQueries.LinkFoldersAsync(context, [link]);
        FolderLibrary stored = await context.FolderLibrary.AsNoTracking().SingleAsync();
        stored.FolderId.Should().Be(_folder.Id);
        stored.LibraryId.Should().Be(_library.Id);
    }

    [Fact]
    public async Task Preset_is_staged_with_its_source()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        EncodingPreset preset = new()
        {
            Name = "Example",
            ProfileJson = "{}",
            Source = "disk:sample.json",
        };
        LibrarySeedQueries.AddPreset(context, preset);
        await context.SaveChangesAsync();
        (await context.EncodingPresets.AsNoTracking().SingleAsync())
            .Source.Should()
            .Be(preset.Source);
    }

    [Fact]
    public async Task Local_driver_becomes_available_after_save()
    {
        using InMemoryMedia media = new();
        await using MediaContext context = media.CreateDbContext();
        LibrarySeedQueries.AddDriver(context, _driver);
        (await LibrarySeedQueries.HasLocalDriverAsync(context)).Should().BeFalse();
        await context.SaveChangesAsync();
        (await LibrarySeedQueries.HasLocalDriverAsync(context)).Should().BeTrue();
    }

    [Fact]
    public async Task Membership_updates_identity_but_preserves_local_permissions()
    {
        using InMemoryMedia media = new(_owner);
        await using MediaContext context = media.CreateDbContext();
        User incoming = new()
        {
            Id = _owner.Id,
            Name = "Changed",
            Allowed = true,
            Email = "changed@example.com",
            AudioTranscoding = true,
            VideoTranscoding = true,
        };
        await MembershipQueries.StoreUsersAsync(context, [incoming], default);
        User row = await context.Users.AsNoTracking().SingleAsync();
        row.Name.Should().Be(incoming.Name);
        row.Email.Should().Be(incoming.Email);
        row.Owner.Should().BeFalse();
        row.Allowed.Should().BeTrue();
        row.Manage.Should().BeTrue();
        row.AudioTranscoding.Should().Be(_owner.AudioTranscoding);
        row.VideoTranscoding.Should().Be(_owner.VideoTranscoding);
        row.NoTranscoding.Should().BeTrue();
    }

    [Fact]
    public async Task Assigning_the_owner_makes_the_library_assigned()
    {
        using InMemoryMedia media = new(_owner, _library);
        await using MediaContext context = media.CreateDbContext();
        MembershipQueries.Assign(context, _library.Id, _owner.Id);
        await context.SaveChangesAsync();
        (await MembershipQueries.AssignedAsync(context)).Should().Equal(_library.Id);
    }

    [Fact]
    public async Task Duplicate_membership_keeps_one_link()
    {
        using InMemoryMedia media = new(_owner, _library);
        await using MediaContext context = media.CreateDbContext();
        LibraryUser link = new(_library.Id, _owner.Id);
        await MembershipQueries.LinkUsersAsync(context, [link], default);
        await MembershipQueries.LinkUsersAsync(context, [link], default);
        LibraryUser row = await context.LibraryUser.AsNoTracking().SingleAsync();
        row.UserId.Should().Be(_owner.Id);
        row.LibraryId.Should().Be(_library.Id);
    }
}
