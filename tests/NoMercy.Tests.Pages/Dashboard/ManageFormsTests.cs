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
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database.Models.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class ManageFormsTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0);

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static UsersPageController Users(IUserWrites writes) =>
        new(new(Database), writes)
        {
            ControllerContext = DashboardPages.As(Publisher().Object, MediaPermissionKeys.UsersManage),
        };

    private static LibrariesPageController Libraries(ILibraryFormWrites writes) =>
        new(new(Database), Mock.Of<ILibraryWrites>(), writes, Drivers(), new(Database))
        {
            ControllerContext = DashboardPages.As(Publisher().Object, MediaPermissionKeys.LibraryManage),
        };

    private static IDriverWrites Drivers()
    {
        Mock<IDriverWrites> drivers = new();
        drivers
            .Setup(value => value.List(Any))
            .ReturnsAsync([new DriverView(DriverId, "Local disk", "local", null, false, false, 0, default, default)]);

        return drivers.Object;
    }

    private static readonly Ulid DriverId = Ulid.NewUlid();

    private static InboxPageController Inbox(IInboxWrites writes) =>
        new(new(Database), DashboardPages.Settings(), writes)
        {
            ControllerContext = DashboardPages.As(Publisher().Object, MediaPermissionKeys.LibraryManage),
        };

    private static async Task<ServerError> Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<ServerError>()).Which;

    [Fact]
    public async Task NewUserForm_ListsTheFieldsOfTheOldCreateRoute()
    {
        NMContainer? form = await Users(Mock.Of<IUserWrites>()).NewUserForm();

        form.Should().NotBeNull();
        System.Text.Json.JsonSerializer.Serialize(form).Should().Contain("audio_transcoding").And.Contain("email");
    }

    [Fact]
    public async Task Forms_ListTheDriverAsAChoiceAndNoDriverIdTextField()
    {
        NMContainer? forms = await Libraries(Mock.Of<ILibraryFormWrites>()).Forms();

        string json = System.Text.Json.JsonSerializer.Serialize(forms);
        json.Should().Contain(DriverId.ToString()).And.Contain("Local disk");
        json.Should().NotContain("Folder driver id");
    }

    [Fact]
    public void ToNewUser_LibrarySwitchesOn_GrantsOnlyThoseLibraries()
    {
        Ulid shown = Ulid.NewUlid();
        Ulid hidden = Ulid.NewUlid();
        UserForm form = JsonConvert.DeserializeObject<UserForm>(
            $$"""
            {"id":"00000000-0000-4000-8000-000000000001","email":"user@example.test","name":"Test User","library_{{shown}}":true,"library_{{hidden}}":false}
            """
        )!;

        NewUser user = form.ToNewUser();

        user.Libraries.Should().Equal(shown);
    }

    [Fact]
    public async Task CreateUser_WithoutAnEmail_AnswersMalformedAndCreatesNothing()
    {
        Mock<IUserWrites> writes = new();
        UserForm form = new() { Id = "00000000-0000-4000-8000-000000000001", Name = "Test User" };

        ServerError refused = await Refused(() => Users(writes.Object).Create(form));

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateUser_WithAllFields_CreatesAndAnswersTheWriteMessage()
    {
        Mock<IUserWrites> writes = new();
        writes
            .Setup(value => value.Create(It.IsAny<Guid>(), It.IsAny<NewUser>(), Any))
            .ReturnsAsync(WriteResult<string>.Done("Test User", "User created"));
        UserForm form = new()
        {
            Id = "00000000-0000-4000-8000-000000000001",
            Email = "user@example.test",
            Name = "Test User",
        };

        WriteAnswer answer = await Users(writes.Object).Create(form);

        answer.Change.Should().NotBeNull();
        writes.Verify(value => value.Create(It.IsAny<Guid>(), It.IsAny<NewUser>(), Any), Times.Once);
    }

    [Fact]
    public async Task CreateLibrary_WithoutATitle_AnswersMalformedAndCreatesNothing()
    {
        Mock<ILibraryFormWrites> writes = new();
        LibraryForm form = new() { Type = "movie", Path = "/media/test", DriverId = Ulid.NewUlid().ToString() };

        ServerError refused = await Refused(() => Libraries(writes.Object).Create(form));

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MoveItem_WhenTheWriteFindsNoFolder_AnswersNotFound()
    {
        Mock<ILibraryFormWrites> writes = new();
        writes
            .Setup(value => value.Move(7, It.IsAny<Ulid>(), Any))
            .ReturnsAsync(WriteResult<string>.Refused(WriteStatus.NotFound, "Folder not found"));
        MoveForm form = new() { ItemId = 7, FolderId = Ulid.NewUlid().ToString() };

        ServerError refused = await Refused(() => Libraries(writes.Object).Move(form));

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    [Fact]
    public async Task Act_InboxAssignWithALibraryId_AssignsThatItemToThatLibrary()
    {
        Ulid item = Ulid.NewUlid();
        Ulid library = Ulid.NewUlid();
        Mock<IInboxWrites> writes = new();
        writes
            .Setup(value => value.AssignToLibrary(item, library, Any))
            .ReturnsAsync(WriteResult<InboxItem>.Done(new(), "Assigned"));
        RowActionRequest request = new()
        {
            RowId = $"inbox_{item}",
            Action = "assign",
            Value = library.ToString(),
        };

        await Inbox(writes.Object).Act(request);

        writes.Verify(value => value.AssignToLibrary(item, library, Any), Times.Once);
    }

    [Fact]
    public async Task Act_InboxAssignOfAnUnknownItem_AnswersNotFound()
    {
        Mock<IInboxWrites> writes = new();
        writes
            .Setup(value => value.AssignToLibrary(It.IsAny<Ulid>(), It.IsAny<Ulid>(), Any))
            .ReturnsAsync(
                WriteResult<InboxItem>.Refused(WriteStatus.NotFound, "Inbox item not found")
            );
        RowActionRequest request = new()
        {
            RowId = $"inbox_{Ulid.NewUlid()}",
            Action = "assign",
            Value = Ulid.NewUlid().ToString(),
        };

        ServerError refused = await Refused(() => Inbox(writes.Object).Act(request));

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }
}
