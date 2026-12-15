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
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Users;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class RowValueActionsTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0);

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static RowActionRequest Request(string rowId, string action, string? value = null) =>
        new()
        {
            RowId = rowId,
            Action = action,
            Value = value,
        };

    private static LibrariesPageController Libraries(ILibraryWrites writes) =>
        new(new(Database), writes, Mock.Of<ILibraryFormWrites>(), Mock.Of<IDriverWrites>(), new(Database))
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.LibraryManage
            ),
        };

    private static SpecialsPageController Specials(ISpecialWrites writes) =>
        new(new(Database), writes)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.SpecialsManage
            ),
        };

    private static IncompleteEncodesPageController Incomplete(IIncompleteEncodeWrites writes) =>
        new(new(Database), DashboardPages.Settings(), writes)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.TasksManage
            ),
        };

    private static UsersPageController Users(IUserWrites writes, params string[] rights) =>
        new(new(Database), writes)
        {
            ControllerContext = DashboardPages.As(Publisher().Object, rights),
        };

    private static PluginsPageController Plugins(IPluginWrites writes) =>
        new(Mock.Of<IPluginManager>(), writes)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.PluginsManage
            ),
        };

    private static async Task<ServerError> Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<ServerError>()).Which;

    [Fact]
    public async Task Act_LibrarySortWithAValue_SetsThatOrderOnThatLibrary()
    {
        Ulid library = Ulid.NewUlid();
        Mock<ILibraryWrites> writes = new();
        writes.Setup(value => value.SetOrder(library, 3, Any)).ReturnsAsync(true);

        await Libraries(writes.Object).Act(Request($"library_{library}", "sort", "3"));

        writes.Verify(value => value.SetOrder(library, 3, Any), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("first")]
    public async Task Act_LibrarySortWithoutAUsableValue_AnswersMalformedAndSortsNothing(
        string? given
    )
    {
        Mock<ILibraryWrites> writes = new();

        ServerError refused = await Refused(() =>
            Libraries(writes.Object).Act(Request($"library_{Ulid.NewUlid()}", "sort", given))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Act_LibrarySortOfAnUnknownLibrary_AnswersNotFound()
    {
        Mock<ILibraryWrites> writes = new();
        writes.Setup(value => value.SetOrder(It.IsAny<Ulid>(), 2, Any)).ReturnsAsync(false);

        ServerError refused = await Refused(() =>
            Libraries(writes.Object).Act(Request($"library_{Ulid.NewUlid()}", "sort", "2"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    [Fact]
    public async Task Act_SpecialSortWithAValue_SetsThatOrderOnThatSpecial()
    {
        Ulid special = Ulid.NewUlid();
        Mock<ISpecialWrites> writes = new();
        writes.Setup(value => value.SetOrder(special, 5, Any)).ReturnsAsync(true);

        await Specials(writes.Object).Act(Request($"special_{special}", "sort", "5"));

        writes.Verify(value => value.SetOrder(special, 5, Any), Times.Once);
    }

    [Fact]
    public async Task Act_SpecialSortWithoutAValue_AnswersMalformed()
    {
        ServerError refused = await Refused(() =>
            Specials(Mock.Of<ISpecialWrites>())
                .Act(Request($"special_{Ulid.NewUlid()}", "sort"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
    }

    [Fact]
    public async Task Act_IncompleteRetry_RunsTheRetryAndTellsEveryone()
    {
        Mock<IIncompleteEncodeWrites> writes = new();
        writes.Setup(value => value.Retry(7, Any)).ReturnsAsync(EncodeRetry.Queued);
        Mock<IChangePublisher> publisher = Publisher();
        IncompleteEncodesPageController page = new(
            new(Database),
            DashboardPages.Settings(),
            writes.Object
        )
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.TasksManage
            ),
        };

        await page.Act(Request("incomplete_7", "retry"));

        publisher.Verify(value =>
            value.ToEveryone(It.Is<Change>(c => c.Changed!.Contains(nameof(IncompleteEncode))))
        );
    }

    [Theory]
    [InlineData(EncodeRetry.NotFound, "server:content/not-found")]
    [InlineData(EncodeRetry.QueueStopped, "server:content/conflict")]
    [InlineData(EncodeRetry.VideoFileMissing, "server:content/conflict")]
    public async Task Act_IncompleteRetryThatDoesNotQueue_AnswersWithTheOldRouteText(
        EncodeRetry outcome,
        string code
    )
    {
        Mock<IIncompleteEncodeWrites> writes = new();
        writes.Setup(value => value.Retry(7, Any)).ReturnsAsync(outcome);

        ServerError refused = await Refused(() =>
            Incomplete(writes.Object).Act(Request("incomplete_7", "retry"))
        );

        refused.Code.Code.Should().Be(code);
    }

    [Fact]
    public async Task Act_PluginConsent_RunsTheConsentWrite()
    {
        Ulid plugin = Ulid.NewUlid();
        Mock<IPluginWrites> writes = new();
        writes
            .Setup(value => value.Consent(plugin, It.IsAny<IEnumerable<ConsentGrant>>()))
            .ReturnsAsync(PluginConsentOutcome.Granted);

        await Plugins(writes.Object).Act(Request($"plugin_{plugin}", "consent"));

        writes.Verify(
            value => value.Consent(plugin, It.IsAny<IEnumerable<ConsentGrant>>()),
            Times.Once
        );
    }

    [Theory]
    [InlineData(PluginConsentOutcome.NotFound, "server:content/not-found")]
    [InlineData(PluginConsentOutcome.AwaitingApproval, "server:request/invalid")]
    public async Task Act_PluginConsentThatIsRefused_AnswersWithTheMatchingProblem(
        PluginConsentOutcome outcome,
        string code
    )
    {
        Mock<IPluginWrites> writes = new();
        writes
            .Setup(value => value.Consent(It.IsAny<Ulid>(), It.IsAny<IEnumerable<ConsentGrant>>()))
            .ReturnsAsync(outcome);

        ServerError refused = await Refused(() =>
            Plugins(writes.Object).Act(Request($"plugin_{Ulid.NewUlid()}", "consent"))
        );

        refused.Code.Code.Should().Be(code);
    }

    [Fact]
    public async Task Users_PermissionsHolder_RowsCarrySetPermission()
    {
        NMDataTable? table = await Users(
                Mock.Of<IUserWrites>(),
                MediaPermissionKeys.UsersManage,
                MediaPermissionKeys.UsersPermissions
            )
            .Users(null);

        (table!.Rows![0].Actions ?? []).Should().Equal("set-permission");
    }

    [Fact]
    public async Task Users_ManagerWithoutThePermissionsRight_RowsCarryNoAction()
    {
        NMDataTable? table = await Users(Mock.Of<IUserWrites>(), MediaPermissionKeys.UsersManage)
            .Users(null);

        table!.Rows![0].Actions.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task Act_SetPermission_PassesTheCallerAndTheOneChange()
    {
        Guid target = Guid.NewGuid();
        Mock<IUserWrites> writes = new();
        writes
            .Setup(value =>
                value.SetPermission(target, It.IsAny<PermissionActor>(), "allowed", true, Any)
            )
            .ReturnsAsync(PermissionOutcome.Changed);

        await Users(
                writes.Object,
                MediaPermissionKeys.UsersManage,
                MediaPermissionKeys.UsersPermissions
            )
            .Act(Request($"user_{target}", "set-permission", "allowed:on"));

        writes.Verify(
            value =>
                value.SetPermission(
                    target,
                    new PermissionActor(DashboardPages.Caller, true),
                    "allowed",
                    true,
                    Any
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData("allowed")]
    [InlineData("allowed:maybe")]
    [InlineData(":on")]
    public async Task Act_SetPermissionWithABadValue_AnswersMalformed(string given)
    {
        ServerError refused = await Refused(() =>
            Users(
                    Mock.Of<IUserWrites>(),
                    MediaPermissionKeys.UsersManage,
                    MediaPermissionKeys.UsersPermissions
                )
                .Act(Request($"user_{Guid.NewGuid()}", "set-permission", given))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
    }

    [Theory]
    [InlineData(PermissionOutcome.NotFound, "server:content/not-found")]
    [InlineData(PermissionOutcome.OwnPermissions, "server:auth/forbidden")]
    [InlineData(PermissionOutcome.NotYours, "server:auth/forbidden")]
    public async Task Act_SetPermissionTheWriteRefuses_AnswersWithTheMatchingProblem(
        PermissionOutcome outcome,
        string code
    )
    {
        Mock<IUserWrites> writes = new();
        writes
            .Setup(value =>
                value.SetPermission(
                    It.IsAny<Guid>(),
                    It.IsAny<PermissionActor>(),
                    It.IsAny<string>(),
                    It.IsAny<bool>(),
                    Any
                )
            )
            .ReturnsAsync(outcome);

        ServerError refused = await Refused(() =>
            Users(
                    writes.Object,
                    MediaPermissionKeys.UsersManage,
                    MediaPermissionKeys.UsersPermissions
                )
                .Act(Request($"user_{Guid.NewGuid()}", "set-permission", "allowed:off"))
        );

        refused.Code.Code.Should().Be(code);
    }
}
