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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.Events.Music;
using NoMercy.Events.Playback;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Changes;
using NoMercy.Realtime;
using NoMercy.Realtime.Features;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The Library and UserData changes reach the users they belong to, and nobody else.</summary>
[Trait("Category", "Unit")]
public sealed class ChangeSenderTests
{
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000006");
    private static readonly Ulid OthersFilms = Ulid.Parse("01JZ0000000000000000000021");

    // The caller sees "Films"; the other user sees only "Other films".
    private static readonly BudgetDatabase TwoViewers = new(movies: 0, shows: 0, extra: SeedOther);

    private static void SeedOther(MediaContext context)
    {
        context.Users.Add(
            new()
            {
                Id = Other,
                Name = "Other Made Up",
                Email = "other-made-up@example.com",
                Allowed = true,
            }
        );
        context.Libraries.Add(
            new()
            {
                Id = OthersFilms,
                Title = "Other films",
                Type = MediaTypes.MovieMediaType,
            }
        );
        context.LibraryUser.Add(new(OthersFilms, Other));
    }

    private readonly InMemoryEventBus _bus = new();
    private readonly Mock<IChangePublisher> _publisher = new();

    private LibraryChange Libraries() => new(_bus, _publisher.Object, new(TwoViewers));

    private void SentOnce<TData>(Guid user) =>
        _publisher.Verify(
            value =>
                value.ToUser(
                    user.ToString(),
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { typeof(TData).Name })
                    )
                ),
            Times.Once
        );

    private static MediaAddedEvent FilmAddedTo(Ulid libraryId) =>
        new()
        {
            MediaId = 11,
            MediaType = MediaTypes.MovieMediaType,
            Title = "Made-up Film",
            LibraryId = libraryId,
        };

    [Fact]
    public async Task A_film_added_by_a_scan_tells_the_user_with_access_and_not_the_one_without()
    {
        using LibraryChange sender = Libraries();

        await _bus.PublishAsync(FilmAddedTo(BudgetDatabase.FilmsId));

        SentOnce<Library>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_film_added_to_another_users_library_tells_only_that_user()
    {
        using LibraryChange sender = Libraries();

        await _bus.PublishAsync(FilmAddedTo(OthersFilms));

        SentOnce<Library>(Other);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task An_edited_album_tells_the_viewers_of_its_library()
    {
        using LibraryChange sender = Libraries();

        await _bus.PublishAsync(
            new MusicAlbumEditedEvent
            {
                LibraryId = BudgetDatabase.FilmsId,
                AlbumId = Guid.NewGuid(),
            }
        );

        SentOnce<Library>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_removed_film_and_an_edited_library_tell_the_viewers_too()
    {
        using LibraryChange sender = Libraries();

        await _bus.PublishAsync(
            new MediaRemovedEvent
            {
                MediaId = 11,
                MediaType = MediaTypes.MovieMediaType,
                Title = "Made-up Film",
                LibraryId = OthersFilms,
            }
        );
        await _bus.PublishAsync(new LibraryChangedEvent { LibraryId = BudgetDatabase.FilmsId });

        SentOnce<Library>(Other);
        SentOnce<Library>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public async Task An_import_tells_the_viewers_only_when_it_added_a_title(int added, int sent)
    {
        using LibraryChange sender = Libraries();

        await _bus.PublishAsync(
            new MediaImportFinishedEvent
            {
                LibraryId = BudgetDatabase.FilmsId,
                Added = added,
                Failed = 0,
            }
        );

        _publisher.Verify(
            value => value.ToUser(BudgetDatabase.Caller.ToString(), It.IsAny<Change>()),
            Times.Exactly(sent)
        );
        _publisher.VerifyNoOtherCalls();
    }

    // The host puts CoalescedChanges before the wire: its window is RealtimeOptions.Changes.Window.
    [Fact]
    public async Task A_big_import_reaches_a_viewer_as_one_change_inside_the_window()
    {
        CoalescedChanges gathered = new(
            _publisher.Object,
            new RealtimeOptions { Changes = new() { Window = TimeSpan.FromHours(1) } },
            TimeProvider.System,
            NullLogger<CoalescedChanges>.Instance
        );
        using LibraryChange sender = new(_bus, gathered, new(TwoViewers));

        foreach (int _ in Enumerable.Range(0, 40))
            await _bus.PublishAsync(FilmAddedTo(BudgetDatabase.FilmsId));

        SentOnce<Library>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Saved_progress_and_a_finished_title_tell_that_user_only()
    {
        using UserDataChange sender = new(_bus, _publisher.Object);

        await _bus.PublishAsync(
            new PlaybackProgressUpdatedEvent
            {
                UserId = BudgetDatabase.Caller,
                MediaId = 11,
                Position = TimeSpan.FromMinutes(5),
                Duration = TimeSpan.FromMinutes(90),
            }
        );

        SentOnce<UserData>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_title_taken_out_of_continue_watching_tells_that_user_only()
    {
        using UserDataChange sender = new(_bus, _publisher.Object);

        await _bus.PublishAsync(
            new ContinueWatchingRemovedEvent { UserId = BudgetDatabase.Caller }
        );

        SentOnce<UserData>(BudgetDatabase.Caller);
        _publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_seen_mark_names_the_title_and_no_whole_slot()
    {
        using UserDataChange sender = new(_bus, _publisher.Object);

        await _bus.PublishAsync(
            new VideoItemSeenEvent
            {
                UserId = BudgetDatabase.Caller,
                ItemId = "11",
                ItemType = MediaTypes.MovieMediaType,
                Seen = true,
            }
        );

        _publisher.Verify(
            value =>
                value.ToUser(
                    BudgetDatabase.Caller.ToString(),
                    It.Is<Change>(change =>
                        change.Changed == null
                        && change.Updated != null
                        && change.Updated.SequenceEqual(new[] { "movie/11" })
                    )
                ),
            Times.Once
        );
        _publisher.VerifyNoOtherCalls();
    }
}
