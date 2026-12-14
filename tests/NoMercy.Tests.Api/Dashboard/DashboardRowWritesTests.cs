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
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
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

    private static Mock<IIncompleteEncodeRepository> EncodeRepository(
        IncompleteEncode row,
        Ulid folder,
        VideoFile? video
    )
    {
        Mock<IIncompleteEncodeRepository> repository = new();
        repository.Setup(value => value.FindAsync(row.Id)).ReturnsAsync(row);
        repository
            .Setup(value => value.FindFolderLibraryAsync(folder))
            .ReturnsAsync(new FolderLibrary(folder, Ulid.NewUlid()));
        repository.Setup(value => value.FindVideoFileForMediaAsync(42)).ReturnsAsync(video);

        return repository;
    }

    [Fact]
    public async Task Retry_RowWithAFileAndAFolder_QueuesTheEncodeAndRemovesTheRecord()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        VideoFile video = new() { HostFolder = "/media/films/", Filename = "/Sample.mkv" };
        Mock<IIncompleteEncodeRepository> repository = EncodeRepository(row, folder, video);
        Mock<IJobDispatcher> dispatcher = new();

        EncodeRetry outcome = await new IncompleteEncodeWrites(repository.Object, dispatcher.Object)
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
        repository.Verify(value => value.RemoveAsync(row), Times.Once);
    }

    [Fact]
    public async Task Retry_RowWithoutAVideoFile_KeepsTheRecordAndQueuesNothing()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        Mock<IIncompleteEncodeRepository> repository = EncodeRepository(row, folder, null);
        Mock<IJobDispatcher> dispatcher = new();

        EncodeRetry outcome = await new IncompleteEncodeWrites(repository.Object, dispatcher.Object)
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.VideoFileMissing);
        repository.Verify(value => value.RemoveAsync(It.IsAny<IncompleteEncode>()), Times.Never);
        dispatcher.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Retry_RowWithABadFolderId_AnswersFolderInvalid()
    {
        IncompleteEncode row = Row("not-a-ulid");
        Mock<IIncompleteEncodeRepository> repository = EncodeRepository(row, Ulid.NewUlid(), null);

        EncodeRetry outcome = await new IncompleteEncodeWrites(repository.Object, Mock.Of<IJobDispatcher>())
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.FolderInvalid);
    }

    [Fact]
    public async Task Retry_UnknownRow_AnswersNotFound()
    {
        EncodeRetry outcome = await new IncompleteEncodeWrites(
                Mock.Of<IIncompleteEncodeRepository>(),
                Mock.Of<IJobDispatcher>()
            )
            .Retry(99, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.NotFound);
    }

    [Fact]
    public async Task Retry_QueueThatIsStopped_KeepsTheRecord()
    {
        Ulid folder = Ulid.NewUlid();
        IncompleteEncode row = Row(folder.ToString());
        VideoFile video = new() { HostFolder = "/media/films", Filename = "Sample.mkv" };
        Mock<IIncompleteEncodeRepository> repository = EncodeRepository(row, folder, video);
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

        EncodeRetry outcome = await new IncompleteEncodeWrites(repository.Object, dispatcher.Object)
            .Retry(7, CancellationToken.None);

        outcome.Should().Be(EncodeRetry.QueueStopped);
        repository.Verify(value => value.RemoveAsync(It.IsAny<IncompleteEncode>()), Times.Never);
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

        bool found = await new LibraryWrites(repository.Object, Mock.Of<IJobDispatcher>(), bus.Object)
            .SetOrder(library.Id, 4, CancellationToken.None);

        found.Should().BeTrue();
        library.Order.Should().Be(4);
        repository.Verify(value => value.UpdateLibraryAsync(library), Times.Once);
        bus.Verify(value => value.PublishAsync(It.IsAny<NoMercy.Events.Library.LibraryChangedEvent>()), Times.Once);
    }

    [Fact]
    public async Task SetOrder_UnknownLibrary_ChangesNothing()
    {
        Mock<ILibraryRepository> repository = new();
        Mock<IEventBus> bus = new();

        bool found = await new LibraryWrites(repository.Object, Mock.Of<IJobDispatcher>(), bus.Object)
            .SetOrder(Ulid.NewUlid(), 4, CancellationToken.None);

        found.Should().BeFalse();
        repository.Verify(value => value.UpdateLibraryAsync(It.IsAny<Library>()), Times.Never);
        bus.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetOrder_Special_ReordersOnlyThatSpecial()
    {
        Special special = new() { Id = Ulid.NewUlid(), Title = "Extras" };
        Mock<ISpecialRepository> repository = new();
        repository
            .Setup(value => value.GetAllSpecialsSortableAsync(Any))
            .ReturnsAsync([special]);

        bool found = await new SpecialWrites(repository.Object, Mock.Of<IJobDispatcher>())
            .SetOrder(special.Id, 3, CancellationToken.None);

        found.Should().BeTrue();
        repository.Verify(
            value =>
                value.ReorderSpecialsAsync(
                    It.Is<List<SpecialOrder>>(orders => orders.SequenceEqual(new[] { new SpecialOrder(special.Id, 3) })),
                    Any
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task SetOrder_UnknownSpecial_ReordersNothing()
    {
        Mock<ISpecialRepository> repository = new();
        repository.Setup(value => value.GetAllSpecialsSortableAsync(Any)).ReturnsAsync([]);

        bool found = await new SpecialWrites(repository.Object, Mock.Of<IJobDispatcher>())
            .SetOrder(Ulid.NewUlid(), 3, CancellationToken.None);

        found.Should().BeFalse();
        repository.Verify(
            value => value.ReorderSpecialsAsync(It.IsAny<List<SpecialOrder>>(), Any),
            Times.Never
        );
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

    private static UserWrites Users(Mock<IUserRepository> repository, Mock<IEventBus>? bus = null) =>
        new(repository.Object, (bus ?? new()).Object, Mock.Of<IUserCache>());

    [Fact]
    public async Task SetPermission_AllowedOn_ChangesOnlyThatFlag()
    {
        User target = Member();
        Mock<IUserRepository> repository = new();
        repository.Setup(value => value.GetByIdWithLibrariesAsync(target.Id)).ReturnsAsync(target);
        PermissionActor actor = new(Guid.NewGuid(), false);

        PermissionOutcome outcome = await Users(repository)
            .SetPermission(target.Id, actor, "allowed", true, CancellationToken.None);

        outcome.Should().Be(PermissionOutcome.Changed);
        repository.Verify(
            value =>
                value.UpdatePermissionsAsync(
                    target.Id,
                    actor.UserId,
                    true,
                    false,
                    false,
                    true,
                    false,
                    null,
                    It.IsAny<Ulid[]>(),
                    It.IsAny<bool?>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task SetPermission_OnYourself_IsRefusedAndWritesNothing()
    {
        Guid self = Guid.NewGuid();
        Mock<IUserRepository> repository = new();

        PermissionOutcome outcome = await Users(repository)
            .SetPermission(self, new(self, true), "allowed", true, CancellationToken.None);

        outcome.Should().Be(PermissionOutcome.OwnPermissions);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetPermission_OnAnOwner_IsRefused()
    {
        User owner = Member(owner: true);
        Mock<IUserRepository> repository = new();
        repository.Setup(value => value.GetByIdWithLibrariesAsync(owner.Id)).ReturnsAsync(owner);

        PermissionOutcome outcome = await Users(repository)
            .SetPermission(owner.Id, new(Guid.NewGuid(), true), "allowed", true, CancellationToken.None);

        outcome.Should().Be(PermissionOutcome.NotYours);
    }

    [Fact]
    public async Task Update_OnAModeratorWithoutTheManageRight_IsRefused()
    {
        User moderator = Member(manage: true);
        Mock<IUserRepository> repository = new();
        repository
            .Setup(value => value.GetByIdWithLibrariesAsync(moderator.Id))
            .ReturnsAsync(moderator);

        PermissionOutcome outcome = await Users(repository)
            .Update(moderator.Id, new(Guid.NewGuid(), false), new(moderator));

        outcome.Should().Be(PermissionOutcome.NotYours);
    }

    [Fact]
    public async Task Update_UnknownUser_AnswersNotFound()
    {
        PermissionOutcome outcome = await Users(new())
            .Update(Guid.NewGuid(), new(Guid.NewGuid(), true), new());

        outcome.Should().Be(PermissionOutcome.NotFound);
    }

    [Fact]
    public async Task SetPermission_UnknownName_AnswersInvalid()
    {
        User target = Member();
        Mock<IUserRepository> repository = new();
        repository.Setup(value => value.GetByIdWithLibrariesAsync(target.Id)).ReturnsAsync(target);

        Func<Task> act = () =>
            Users(repository)
                .SetPermission(target.Id, new(Guid.NewGuid(), true), "fly", true, CancellationToken.None);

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

        PluginConsentOutcome outcome = await new PluginWrites(manager.Object, consent.Object, grants.Object)
            .Consent(id, [new("network", "")]);

        outcome.Should().Be(PluginConsentOutcome.Granted);
        consent.Verify(value => value.GrantConsent(id, It.IsAny<PluginCapabilities?>(), It.IsAny<Version>()), Times.Once);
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
            )
            .Consent(id, []);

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
            )
            .Consent(Ulid.NewUlid(), []);

        outcome.Should().Be(PluginConsentOutcome.NotFound);
    }
}
