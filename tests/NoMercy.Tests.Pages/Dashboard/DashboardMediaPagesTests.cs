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
using NoMercy.Database.Models.Security;
using NoMercy.Database.Models.TvShows;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Problems;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardMediaPagesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private const string Address = "192.0.2.44";

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    private static SecuritySettings Defaults() => new(true, 5, 10, 60, 1440, "192.0.2.1");

    private static Mock<ISecurityWrites> Security()
    {
        Mock<ISecurityWrites> writes = new();
        writes.Setup(value => value.Settings()).Returns(Defaults());
        writes
            .Setup(value => value.Bans(Any))
            .ReturnsAsync([
                new IpBan
                {
                    Address = Address,
                    Reason = "Manual",
                    OffenceCount = 2,
                    BannedAt = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc),
                },
            ]);

        return writes;
    }

    private static SecurityPageController SecurityPage(
        Mock<ISecurityWrites> writes,
        IChangePublisher publisher,
        params string[] rights
    ) =>
        new(writes.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(publisher, rights),
        };

    [Fact]
    public async Task Bans_SecurityManager_ListsTheBansWithTheUnbanAction()
    {
        SecurityPageController page = SecurityPage(
            Security(),
            Publisher().Object,
            MediaPermissionKeys.SecurityManage
        );

        NMDataTable? table = await page.Bans(null);

        DashboardPages.Ids(table).Should().Equal($"ban_{Address}");
        table!.Rows![0].Actions.Should().Equal("unban");
    }

    [Fact]
    public async Task Bans_CallerWithoutTheSecurityRight_GetsNoData()
    {
        SecurityPageController page = SecurityPage(Security(), Publisher().Object);

        NMDataTable? table = await page.Bans(null);

        table.Should().BeNull();
    }

    [Fact]
    public async Task Thresholds_SecurityManager_ListsTheStoredValues()
    {
        SecurityPageController page = SecurityPage(
            Security(),
            Publisher().Object,
            MediaPermissionKeys.SecurityManage
        );

        NMDataTable? table = await page.Thresholds(null);

        DashboardPages.Column(table, "label").Should().Contain("Offence threshold");
    }

    [Fact]
    public void Forms_SecurityManager_HoldsTheBanThresholdAndRotateForms()
    {
        SecurityPageController page = SecurityPage(
            Security(),
            Publisher().Object,
            MediaPermissionKeys.SecurityManage
        );

        NMContainer? forms = page.Forms();

        forms!.Items.Should().HaveCount(3);
    }

    [Fact]
    public async Task Act_Unban_RunsTheWriteAndTellsEveryone()
    {
        Mock<ISecurityWrites> writes = Security();
        writes
            .Setup(value => value.Unban(Address, Any))
            .ReturnsAsync(WriteResult<string>.Done(Address, "Unbanned"));
        Mock<IChangePublisher> publisher = Publisher();
        SecurityPageController page = SecurityPage(
            writes,
            publisher.Object,
            MediaPermissionKeys.SecurityManage
        );

        WriteAnswer answer = await page.Act(new() { RowId = $"ban_{Address}", Action = "unban" });

        writes.Verify(value => value.Unban(Address, Any), Times.Once);
        answer.Change!.Changed.Should().Contain(typeof(IpBan).Name);
    }

    [Fact]
    public async Task Ban_RefusedAddress_ThrowsTheProblemOfTheWrite()
    {
        Mock<ISecurityWrites> writes = Security();
        writes
            .Setup(value => value.Ban("nope", null, 60, Any))
            .ReturnsAsync(
                WriteResult<IpBan>.Refused(WriteStatus.BadRequest, "Not a valid IP address.")
            );
        SecurityPageController page = SecurityPage(
            writes,
            Publisher().Object,
            MediaPermissionKeys.SecurityManage
        );

        Func<Task> ban = () => page.Ban(new() { Address = "nope", Minutes = 60 });

        (await ban.Should().ThrowAsync<ServerError>())
            .Which.Message.Should()
            .Contain("Not a valid IP address.");
    }

    [Fact]
    public async Task RotateToken_Intake_AnswersTheNewTokenAndTellsEveryone()
    {
        Mock<IIntakeWrites> writes = new();
        writes.Setup(value => value.IssueToken(Any)).ReturnsAsync("token-made-up");
        Mock<IChangePublisher> publisher = Publisher();
        IntakePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.IntakeManage
            ),
        };

        WriteAnswer answer = await page.RotateToken();

        answer.Message!.Key.Should().Be("dashboard.intake.new_token");
        JsonConvert.SerializeObject(answer.Message.Values).Should().Contain("token-made-up");
        answer.Change!.Changed.Should().Contain(typeof(IntakeState).Name);
    }

    [Fact]
    public async Task Settings_Intake_ListsTheDropFolderAndTokenState()
    {
        Mock<IIntakeWrites> writes = new();
        writes.Setup(value => value.State(Any)).ReturnsAsync(new IntakeState("/drop", true));
        IntakePageController page = new(writes.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.IntakeManage),
        };

        NMDataTable? table = await page.Settings(null);

        DashboardPages.Column(table, "value").Should().Contain("/drop");
    }

    [Fact]
    public async Task Settings_CallerWithoutTheIntakeRight_GetsNoData()
    {
        Mock<IIntakeWrites> writes = new();
        IntakePageController page = new(writes.Object) { ControllerContext = DashboardPages.As() };

        NMDataTable? table = await page.Settings(null);

        table.Should().BeNull();
        writes.Verify(value => value.State(Any), Times.Never);
    }

    [Fact]
    public async Task Save_Special_RunsTheUpdateAndTellsEveryone()
    {
        Ulid id = Ulid.NewUlid();
        Mock<ISpecialWrites> writes = new();
        writes
            .Setup(value => value.Update(id, It.IsAny<SpecialEdit>(), Any))
            .ReturnsAsync(
                WriteResult<string>.Done("Alpha", "Successfully updated {0} special.", "Alpha")
            );
        Mock<IChangePublisher> publisher = Publisher();
        SpecialEditPageController page = new(null!, writes.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.SpecialsManage
            ),
        };

        WriteAnswer answer = await page.Save(new() { Id = id.ToString(), Title = "Alpha" });

        writes.Verify(
            value => value.Update(id, It.Is<SpecialEdit>(edit => edit.Title == "Alpha"), Any),
            Times.Once
        );
        answer.Message!.Key.Should().Be("Successfully updated Alpha special.");
        answer.Change!.Changed.Should().Contain(typeof(Special).Name);
    }

    [Fact]
    public async Task SaveItems_BadJson_ThrowsAMalformedRequest()
    {
        Mock<ISpecialWrites> writes = new();
        SpecialEditPageController page = new(null!, writes.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.SpecialsManage
            ),
        };

        Func<Task> save = () =>
            page.SaveItems(new() { Id = Ulid.NewUlid().ToString(), Items = "{not a list" });

        await save.Should().ThrowAsync<ServerError>();
        writes.Verify(
            value =>
                value.ReplaceItems(
                    It.IsAny<Ulid>(),
                    It.IsAny<IReadOnlyList<SpecialItemChange>>(),
                    Any
                ),
            Times.Never
        );
    }

    [Fact]
    public async Task Form_CallerWithoutTheSpecialsRight_GetsNoData()
    {
        SpecialEditPageController page = new(
            null!,
            new Mock<ISpecialWrites>().Object,
            DashboardPages.Settings()
        )
        {
            ControllerContext = DashboardPages.As(),
        };

        NMContainer? form = await page.Form(Ulid.NewUlid().ToString());

        form.Should().BeNull();
    }
}
