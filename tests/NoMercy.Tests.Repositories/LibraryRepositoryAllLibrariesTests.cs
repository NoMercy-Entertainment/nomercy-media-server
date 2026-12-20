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
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class LibraryRepositoryAllLibrariesTests : IDisposable
{
    private static readonly Guid FlaggedUserId = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid PlainUserId = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly LibraryRepository _repository;

    public LibraryRepositoryAllLibrariesTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        _repository = new(_factory);

        using MediaContext context = _factory.CreateDbContext();
        context.Users.Add(
            new()
            {
                Id = FlaggedUserId,
                Email = "flagged@example.com",
                Name = "Flagged",
                Allowed = true,
                AllLibraries = true,
            }
        );
        context.Users.Add(
            new()
            {
                Id = PlainUserId,
                Email = "plain@example.com",
                Name = "Plain",
                Allowed = true,
            }
        );
        context.SaveChanges();
    }

    [Fact]
    public async Task AddLibraryAsync_GivesTheNewLibraryToFlaggedUsersAndNotToOthers()
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Created later",
            Type = MediaTypes.MovieMediaType,
        };

        await _repository.AddLibraryAsync(library, SeedConstants.UserId);

        await using MediaContext verify = _factory.CreateDbContext();
        List<Guid> holders = await verify
            .LibraryUser.Where(lu => lu.LibraryId == library.Id)
            .Select(lu => lu.UserId)
            .ToListAsync();

        holders.Should().BeEquivalentTo([SeedConstants.UserId, FlaggedUserId]);
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
}
