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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Libraries;

// Pins the rows the frame menu read inline before it moved onto this brick.
public sealed class LibraryMenuQueryTests : IDisposable
{
    private static readonly Ulid InboxId = Ulid.NewUlid();

    private readonly BudgetDatabase _database = new(extra: AddGrantedInbox);
    private readonly LibraryQueries _queries;

    public LibraryMenuQueryTests() => _queries = new(_database.Viewing());

    [Fact]
    public async Task Menu_ForTheCaller_ListsTheGrantedMediaLibrariesWithTheirOrder()
    {
        List<LibraryMenuRow> expected =
        [
            new(BudgetDatabase.FilmsId, "Films", MediaTypes.MovieMediaType, 0),
            new(BudgetDatabase.SongsId, "Songs", MediaTypes.MusicMediaType, 1),
        ];

        List<LibraryMenuRow> menu = await _queries.Menu(
            BudgetDatabase.Caller,
            CancellationToken.None
        );

        menu.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Menu_WithAGrantedInbox_LeavesTheInboxOut()
    {
        List<LibraryMenuRow> menu = await _queries.Menu(
            BudgetDatabase.Caller,
            CancellationToken.None
        );

        menu.Select(library => library.Id).Should().NotContain(InboxId);
    }

    [Fact]
    public async Task Menu_ForAUserWithoutGrants_IsEmpty()
    {
        Guid stranger = Guid.NewGuid();
        List<LibraryMenuRow> menu = await new LibraryQueries(_database.Viewing(stranger)).Menu(
            stranger,
            CancellationToken.None
        );

        menu.Should().BeEmpty();
    }

    private static void AddGrantedInbox(MediaContext context)
    {
        context.Libraries.Add(
            new Library
            {
                Id = InboxId,
                Title = "Inbox",
                Type = MediaTypes.InboxMediaType,
            }
        );
        context.LibraryUser.Add(new(InboxId, BudgetDatabase.Caller));
    }

    public void Dispose() => _database.Dispose();
}
