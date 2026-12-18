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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Users;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class UserRepositoryTests : IDisposable
{
    private static readonly Guid ActingUserId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    private readonly MediaContext _context;
    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly UserQueries _repository;
    private readonly UserEdits _edits;

    public UserRepositoryTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        _context = _factory.CreateDbContext();

        // A separate administrator performing the update. It must exist so that a
        // mis-targeted LibraryUser write would satisfy the FK and surface as a
        // wrong-owner row rather than a constraint failure.
        _context.Users.Add(
            new()
            {
                Id = ActingUserId,
                Email = "admin@nomercy.tv",
                Name = "Acting Admin",
                Allowed = true,
                Manage = true,
            }
        );
        _context.SaveChanges();

        _repository = new(_factory);
        _edits = new(_factory);
    }

    [Fact]
    public async Task UpdatePermissionsAsync_GrantsLibraryAccessToTargetUser_NotActingUser()
    {
        await _edits.UpdatePermissionsAsync(
            targetUserId: SeedConstants.UserId,
            actingUserId: ActingUserId,
            allowed: true,
            opticalAccess: false,
            audioTranscoding: false,
            videoTranscoding: false,
            noTranscoding: false,
            manage: true,
            libraryIds: [SeedConstants.MovieLibraryId]
        );

        await using MediaContext verify = _factory.CreateDbContext();
        List<LibraryUser> rows = await verify
            .LibraryUser.Where(lu => lu.LibraryId == SeedConstants.MovieLibraryId)
            .ToListAsync();

        Assert.Contains(rows, lu => lu.UserId == SeedConstants.UserId);
        Assert.DoesNotContain(rows, lu => lu.UserId == ActingUserId);
    }

    private Task SavePermissionsAsync(IEnumerable<Ulid> libraryIds, bool? allLibraries)
    {
        return _edits.UpdatePermissionsAsync(
            targetUserId: SeedConstants.UserId,
            actingUserId: ActingUserId,
            allowed: true,
            opticalAccess: false,
            audioTranscoding: false,
            videoTranscoding: false,
            noTranscoding: false,
            manage: null,
            libraryIds: libraryIds,
            allLibraries: allLibraries
        );
    }

    [Fact]
    public async Task UpdatePermissionsAsync_AllLibrariesTrue_GrantsEveryLibraryAndSetsTheFlag()
    {
        await SavePermissionsAsync([], allLibraries: true);

        await using MediaContext verify = _factory.CreateDbContext();
        List<Ulid> granted = await verify
            .LibraryUser.Where(lu => lu.UserId == SeedConstants.UserId)
            .Select(lu => lu.LibraryId)
            .ToListAsync();
        List<Ulid> every = await verify.Libraries.Select(l => l.Id).ToListAsync();
        User stored = await verify.Users.SingleAsync(u => u.Id == SeedConstants.UserId);

        stored.AllLibraries.Should().BeTrue();
        granted.Should().BeEquivalentTo(every);
        every.Should().HaveCountGreaterThan(1);
    }

    [Fact]
    public async Task UpdatePermissionsAsync_AllLibrariesFalse_StoresOnlyTheListedLibraries()
    {
        await SavePermissionsAsync([], allLibraries: true);
        await SavePermissionsAsync([SeedConstants.MovieLibraryId], allLibraries: false);

        await using MediaContext verify = _factory.CreateDbContext();
        List<Ulid> granted = await verify
            .LibraryUser.Where(lu => lu.UserId == SeedConstants.UserId)
            .Select(lu => lu.LibraryId)
            .ToListAsync();
        User stored = await verify.Users.SingleAsync(u => u.Id == SeedConstants.UserId);

        stored.AllLibraries.Should().BeFalse();
        granted.Should().BeEquivalentTo([SeedConstants.MovieLibraryId]);
    }

    [Fact]
    public async Task UpdatePermissionsAsync_NoFlagAndNarrowerList_ClearsTheFlag()
    {
        await SavePermissionsAsync([], allLibraries: true);
        await SavePermissionsAsync([SeedConstants.TvLibraryId], allLibraries: null);

        await using MediaContext verify = _factory.CreateDbContext();
        User stored = await verify.Users.SingleAsync(u => u.Id == SeedConstants.UserId);

        stored.AllLibraries.Should().BeFalse();
    }

    [Fact]
    public async Task UpdatePermissionsAsync_NoFlagAndFullList_KeepsTheFlag()
    {
        await SavePermissionsAsync([], allLibraries: true);
        List<Ulid> every = await _context.Libraries.Select(l => l.Id).ToListAsync();

        await SavePermissionsAsync(every, allLibraries: null);

        await using MediaContext verify = _factory.CreateDbContext();
        User stored = await verify.Users.SingleAsync(u => u.Id == SeedConstants.UserId);

        stored.AllLibraries.Should().BeTrue();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CountAllowedAsync_CountsAllowedUsersAndOwnersButNotBlockedUsers()
    {
        _context.Users.Add(
            new()
            {
                Id = Guid.NewGuid(),
                Email = "blocked@nomercy.tv",
                Name = "Blocked",
                Allowed = false,
                Owner = false,
            }
        );
        await _context.SaveChangesAsync();

        int count = await _repository.CountAllowedAsync();

        count.Should().Be(2);
    }
}
