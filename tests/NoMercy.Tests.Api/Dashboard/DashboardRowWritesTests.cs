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
using Moq;
using NoMercy.Api.DashboardWrites;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Encoder;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Specials;
using NoMercy.Database.Queries.Users;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardRowWritesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private static IncompleteEncode Row(string folderId) =>
        new()
        {
            Id = 7,
            MediaId = 42,
            FolderId = folderId,
            Title = "Sample film",
            MissingRenditions = "1080p",
            AttemptsMade = 1,
            FirstSeenAt = DateTime.UtcNow,
            LastSeenAt = DateTime.UtcNow,
        };

    private static InMemoryMedia EncodeMedia(IncompleteEncode row, Ulid folder, VideoFile? video)
    {
        InMemoryMedia media = new(row, new FolderLibrary(folder, Ulid.NewUlid()));
        if (video is not null)
        {
            video.MovieId = 42;
            media.Seed(context => context.VideoFiles.Add(video));
        }

        return media;
    }

    private static IncompleteEncodeWrites EncodeWrites(
        InMemoryMedia media,
        IJobDispatcher dispatcher
    ) => new(new IncompleteEncodeQueries(media), new IncompleteEncodeEdits(media), dispatcher);

    private static int RowsLeft(InMemoryMedia media)
    {
        using MediaContext check = media.CreateDbContext();
        return check.IncompleteEncodes.Count();
    }

    [Fact]
    public async Task Retry_RowWithAFileAndAFolder_QueuesTheEncodeAndRemovesTheRecord()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        VideoFile video = new() { HostFolder = "/media/films/", Filename = "/Sample.mkv" };
        using InMemoryMedia media = EncodeMedia(row, folder, video);
        Mock<IJobDispatcher> dispatcher = new();

        EncodeRetry outcome = await EncodeWrites(media, dispatcher.Object)
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.Queued);
        dispatcher.Verify(value =>
            value.DispatchJob<VideoEncodeJob>(
                It.IsAny<Ulid>(),
                folder,
                "42",
                "/media/films/Sample.mkv"
            )
        );
        RowsLeft(media).Should().Be(0);
    }

    [Fact]
    public async Task Retry_RowWithoutAVideoFile_KeepsTheRecordAndQueuesNothing()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        using InMemoryMedia media = EncodeMedia(row, folder, null);
        Mock<IJobDispatcher> dispatcher = new();

        EncodeRetry outcome = await EncodeWrites(media, dispatcher.Object)
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.VideoFileMissing);
        RowsLeft(media).Should().Be(1);
        dispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Retry_RowWithABadFolderId_AnswersFolderInvalid()
    {
        IncompleteEncode row = Row("not-a-ulid");
        using InMemoryMedia media = EncodeMedia(row, Ulid.NewUlid(), null);

        EncodeRetry outcome = await EncodeWrites(media, Mock.Of<IJobDispatcher>())
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.FolderInvalid);
    }

    [Fact]
    public async Task Retry_UnknownRow_AnswersNotFound()
    {
        using InMemoryMedia media = new();

        EncodeRetry outcome = await EncodeWrites(media, Mock.Of<IJobDispatcher>())
            .Retry(99, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.NotFound);
    }

    [Fact]
    public async Task Retry_QueueThatIsStopped_KeepsTheRecord()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        VideoFile video = new() { HostFolder = "/media/films", Filename = "Sample.mkv" };
        using InMemoryMedia media = EncodeMedia(row, folder, video);
        Mock<IJobDispatcher> dispatcher = new();
        dispatcher
            .Setup(value =>
                value.DispatchJob<VideoEncodeJob>(
                    It.IsAny<Ulid>(),
                    It.IsAny<Ulid>(),
                    It.IsAny<string>(),
                    It.IsAny<string>()
                )
            )
            .Throws<InvalidOperationException>();

        EncodeRetry outcome = await EncodeWrites(media, dispatcher.Object)
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.QueueStopped);
        RowsLeft(media).Should().Be(1);
    }

    [Fact]
    public async Task SetOrder_Library_StoresTheOrderAndTellsTheEventBus()
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Films",
            Type = "movie",
            Order = 1,
        };
        Mock<ILibraryRepository> repository = new();
        repository.Setup(value => value.GetLibraryByIdAsync(library.Id)).ReturnsAsync(library);
        Mock<IEventBus> bus = new();

        bool found = await new LibraryWrites(
            repository.Object,
            Mock.Of<IJobDispatcher>(),
            bus.Object
        ).SetOrder(library.Id, 4, CancellationToken.None);

        found.Should().BeTrue();
        library.Order.Should().Be(4);
        repository.Verify(value => value.UpdateLibraryAsync(library), Times.Once);
        bus.Verify(
            value => value.PublishAsync(It.IsAny<NoMercy.Events.Library.LibraryChangedEvent>()),
            Times.Once
        );
    }

    [Fact]
    public async Task SetOrder_UnknownLibrary_ChangesNothing()
    {
        Mock<ILibraryRepository> repository = new();
        Mock<IEventBus> bus = new();

        bool found = await new LibraryWrites(
            repository.Object,
            Mock.Of<IJobDispatcher>(),
            bus.Object
        ).SetOrder(Ulid.NewUlid(), 4, CancellationToken.None);

        found.Should().BeFalse();
        repository.Verify(value => value.UpdateLibraryAsync(It.IsAny<Library>()), Times.Never);
        bus.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetOrder_Special_ReordersOnlyThatSpecial()
    {
        Special special = new() { Id = Ulid.NewUlid(), Title = "Extras" };
        Special other = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Other",
            Order = 8,
        };
        InMemoryMedia media = new(special, other);

        bool found = await SpecialWritesOver(media).SetOrder(special.Id, 3, CancellationToken.None);

        found.Should().BeTrue();
        OrderOf(media, special.Id).Should().Be(3);
        OrderOf(media, other.Id).Should().Be(8);
    }

    private static SpecialWrites SpecialWritesOver(InMemoryMedia media)
    {
        SpecialEdits edits = new(media);
        return new(new(media), edits, new(edits), Mock.Of<IJobDispatcher>());
    }

    private static int OrderOf(InMemoryMedia media, Ulid id)
    {
        using MediaContext context = media.CreateDbContext();
        return context.Specials.Single(special => special.Id == id).Order;
    }

    [Fact]
    public async Task SetOrder_UnknownSpecial_ReordersNothing()
    {
        Special existing = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Extras",
            Order = 8,
        };
        InMemoryMedia media = new(existing);

        bool found = await SpecialWritesOver(media)
            .SetOrder(Ulid.NewUlid(), 3, CancellationToken.None);

        found.Should().BeFalse();
        OrderOf(media, existing.Id).Should().Be(8);
    }

    private static User Member(bool owner = false, bool manage = false) =>
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Sample",
            Email = "sample@example.test",
            Owner = owner,
            Manage = manage,
            Allowed = false,
            VideoTranscoding = true,
        };

    private static UserWrites Users(InMemoryMedia media, Mock<IEventBus>? bus = null) =>
        new(
            new UserQueries(media),
            new UserEdits(media),
            (bus ?? new()).Object,
            Mock.Of<IUserCache>()
        );

    [Fact]
    public async Task SetPermission_AllowedOn_ChangesOnlyThatFlag()
    {
        User target = Member();
        using InMemoryMedia media = new(target);
        PermissionActor actor = new(Guid.NewGuid(), false);

        PermissionOutcome outcome = await Users(media)
            .SetPermission(target.Id, actor, "allowed", true, CancellationToken.None);

        outcome.Should().Be(PermissionOutcome.Changed);
        using MediaContext check = media.CreateDbContext();
        User stored = check.Users.Single(user => user.Id == target.Id);
        stored.Allowed.Should().BeTrue();
        stored.OpticalAccess.Should().BeFalse();
        stored.AudioTranscoding.Should().BeFalse();
        stored.VideoTranscoding.Should().BeTrue();
        stored.NoTranscoding.Should().BeFalse();
    }

    [Fact]
    public async Task SetPermission_OnYourself_IsRefusedAndWritesNothing()
    {
        User self = Member();
        using InMemoryMedia media = new(self);

        PermissionOutcome outcome = await Users(media)
            .SetPermission(self.Id, new(self.Id, true), "allowed", true, CancellationToken.None);

        outcome.Should().Be(PermissionOutcome.OwnPermissions);
        using MediaContext check = media.CreateDbContext();
        check.Users.Single(user => user.Id == self.Id).Allowed.Should().BeFalse();
    }

    [Fact]
    public async Task SetPermission_OnAnOwner_IsRefused()
    {
        User owner = Member(owner: true);
        using InMemoryMedia media = new(owner);

        PermissionOutcome outcome = await Users(media)
            .SetPermission(
                owner.Id,
                new(Guid.NewGuid(), true),
                "allowed",
                true,
                CancellationToken.None
            );

        outcome.Should().Be(PermissionOutcome.NotYours);
    }

    [Fact]
    public async Task Update_OnAModeratorWithoutTheManageRight_IsRefused()
    {
        User moderator = Member(manage: true);
        using InMemoryMedia media = new(moderator);

        PermissionOutcome outcome = await Users(media)
            .Update(moderator.Id, new(Guid.NewGuid(), false), new(moderator));

        outcome.Should().Be(PermissionOutcome.NotYours);
    }

    [Fact]
    public async Task Update_UnknownUser_AnswersNotFound()
    {
        using InMemoryMedia media = new();

        PermissionOutcome outcome = await Users(media)
            .Update(Guid.NewGuid(), new(Guid.NewGuid(), true), new());

        outcome.Should().Be(PermissionOutcome.NotFound);
    }

    [Fact]
    public async Task SetPermission_UnknownName_AnswersInvalid()
    {
        User target = Member();
        using InMemoryMedia media = new(target);

        Func<Task> act = () =>
            Users(media)
                .SetPermission(
                    target.Id,
                    new(Guid.NewGuid(), true),
                    "fly",
                    true,
                    CancellationToken.None
                );

        (await act.Should().ThrowAsync<NoMercy.Problems.ServerError>())
            .Which.Code.Should()
            .Be(NoMercy.Problems.ProblemCatalogue.Request.Invalid);
    }

    private static PluginInfo Plugin(Ulid id, string? approvalReason = null) =>
        new()
        {
            Id = id,
            Name = "Sample plugin",
            Description = "A made-up plugin",
            Version = new(1, 0),
            Status = PluginStatus.Disabled,
            ApprovalReason = approvalReason,
        };

    [Fact]
    public async Task Consent_InstalledPlugin_RecordsConsentGrantsAndEnables()
    {
        Ulid id = Ulid.NewUlid();
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns([Plugin(id)]);
        Mock<IPluginConsentService> consent = new();
        Mock<IPluginGrantStore> grants = new();

        PluginConsentOutcome outcome = await new PluginWrites(
            manager.Object,
            consent.Object,
            grants.Object
        ).Consent(id, [new("network", "")]);

        outcome.Should().Be(PluginConsentOutcome.Granted);
        consent.Verify(
            value => value.GrantConsent(id, It.IsAny<PluginCapabilities?>(), It.IsAny<Version>()),
            Times.Once
        );
        manager.Verify(value => value.EnablePluginAsync(id, Any), Times.Once);
        grants.Verify(value => value.Grant(id, "network", ""), Times.Never);
    }

    [Fact]
    public async Task Consent_PluginAwaitingApproval_EnablesNothing()
    {
        Ulid id = Ulid.NewUlid();
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns([Plugin(id, "Unsigned")]);

        PluginConsentOutcome outcome = await new PluginWrites(
            manager.Object,
            Mock.Of<IPluginConsentService>(),
            Mock.Of<IPluginGrantStore>()
        ).Consent(id, []);

        outcome.Should().Be(PluginConsentOutcome.AwaitingApproval);
        manager.Verify(value => value.EnablePluginAsync(It.IsAny<Ulid>(), Any), Times.Never);
    }

    [Fact]
    public async Task Consent_UnknownPlugin_AnswersNotFound()
    {
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns([]);

        PluginConsentOutcome outcome = await new PluginWrites(
            manager.Object,
            Mock.Of<IPluginConsentService>(),
            Mock.Of<IPluginGrantStore>()
        ).Consent(Ulid.NewUlid(), []);

        outcome.Should().Be(PluginConsentOutcome.NotFound);
    }
}
