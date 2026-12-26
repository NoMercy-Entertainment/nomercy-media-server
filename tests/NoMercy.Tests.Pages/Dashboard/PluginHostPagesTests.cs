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

using System.Security.Claims;
using FluentAssertions;
using Moq;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.PluginPages;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class PluginHostPagesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private static readonly Ulid Plugin = Ulid.Parse("01JCCCCCCCCCCCCCCCCCCCCCCC");

    private static IPluginManager NoPlugins()
    {
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns([]);

        return manager.Object;
    }

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);
        publisher
            .Setup(value => value.ToUser(It.IsAny<string>(), It.IsAny<Change>()))
            .Returns(Task.CompletedTask);

        return publisher;
    }

    private static Microsoft.AspNetCore.Mvc.ControllerContext Manager() =>
        DashboardPages.As(Publisher().Object, MediaPermissionKeys.PluginsManage);

    private static RowActionRequest Request(string rowId, string action, string? value = null) =>
        new()
        {
            RowId = rowId,
            Action = action,
            Value = value,
        };

    private static async Task<ServerError> Refused(Func<Task> act) =>
        (await act.Should().ThrowAsync<ServerError>()).Which;

    private static string[] FieldNames(NMContainer form) =>
        [
            .. form.Items!.Select(item =>
                ((FieldRule)item.Props.GetType().GetProperty("Field")!.GetValue(item.Props)!).Name
            ),
        ];

    private static PluginRepositoriesPageController Repositories(
        IPluginRepositoryWrites writes,
        IPluginOfflineWrites? offline = null
    ) =>
        new(Mock.Of<IPluginRepository>(), writes, offline ?? Mock.Of<IPluginOfflineWrites>())
        {
            ControllerContext = Manager(),
        };

    [Fact]
    public void NewRepository_ListsTheNameAndTheAddressAsFields()
    {
        FieldNames(Repositories(Mock.Of<IPluginRepositoryWrites>()).NewRepository())
            .Should()
            .Equal("name", "url");
    }

    [Fact]
    public async Task Add_WithoutAName_AnswersMalformedAndAddsNothing()
    {
        Mock<IPluginRepositoryWrites> writes = new();

        ServerError refused = await Refused(() =>
            Repositories(writes.Object).Add(new(null, "https://example.com/index.json"), default)
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Add_WithANameAndAnAddress_AddsTheRepository()
    {
        Mock<IPluginRepositoryWrites> writes = new();
        writes
            .Setup(value => value.Add("Example", "https://example.com/index.json", Any))
            .ReturnsAsync(PluginWrite.Done("dashboard.plugins.repository_added"));

        WriteAnswer answer = await Repositories(writes.Object)
            .Add(new("Example", "https://example.com/index.json"), default);

        answer.Message!.Key.Should().Be("dashboard.plugins.repository_added");
    }

    [Fact]
    public async Task Act_RemoveOfAnUnknownRepository_AnswersNotFound()
    {
        Mock<IPluginRepositoryWrites> writes = new();
        writes
            .Setup(value => value.Remove("missing", Any))
            .ReturnsAsync(PluginWrite.NotFound("No such repository"));

        ServerError refused = await Refused(() =>
            Repositories(writes.Object).Act(Request("repository_missing", "remove"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    [Fact]
    public async Task Act_RemoveOfTheOfficialRepository_AnswersConflict()
    {
        Mock<IPluginRepositoryWrites> writes = new();
        writes
            .Setup(value => value.Remove("official", Any))
            .ReturnsAsync(PluginWrite.Conflict("The official repository stays"));

        ServerError refused = await Refused(() =>
            Repositories(writes.Object).Act(Request("repository_official", "remove"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.Conflict);
    }

    [Fact]
    public async Task SetOfflineMode_WithoutTheSwitch_AnswersMalformed()
    {
        ServerError refused = await Refused(() =>
            Repositories(Mock.Of<IPluginRepositoryWrites>()).SetOfflineMode(new(null, "30"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
    }

    [Fact]
    public async Task SetOfflineMode_WithNoDays_IsRefusedByTheSameRuleAsTheOldRoute()
    {
        Mock<IPluginOfflineWrites> offline = new();
        offline.Setup(value => value.SetMode(true, 0)).Returns(PluginWrite.Invalid("one day"));

        ServerError refused = await Refused(() =>
            Repositories(Mock.Of<IPluginRepositoryWrites>(), offline.Object)
                .SetOfflineMode(new(true, "0"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Invalid);
    }

    private static PluginCataloguePageController Catalogue(IPluginInstallWrites installs) =>
        new(Mock.Of<IPluginRepository>(), NoPlugins(), installs) { ControllerContext = Manager() };

    [Fact]
    public async Task Act_InstallVersion_InstallsThatVersionOfThatPlugin()
    {
        Mock<IPluginInstallWrites> installs = new();
        installs
            .Setup(value => value.Install(Plugin, "1.2.0", Any))
            .ReturnsAsync(PluginWrite.Done("Installed"));

        await Catalogue(installs.Object)
            .Act(Request($"plugin_{Plugin}", "install-version", "1.2.0"));

        installs.Verify(value => value.Install(Plugin, "1.2.0", Any), Times.Once);
    }

    [Fact]
    public async Task Act_InstallVersionWithoutAVersion_AnswersMalformedAndInstallsNothing()
    {
        Mock<IPluginInstallWrites> installs = new();

        ServerError refused = await Refused(() =>
            Catalogue(installs.Object).Act(Request($"plugin_{Plugin}", "install-version"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        installs.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Act_InstallOfAPackageTheMarketplaceChecksRefuse_AnswersInvalid()
    {
        Mock<IPluginInstallWrites> installs = new();
        installs
            .Setup(value => value.Install(Plugin, null, Any))
            .ReturnsAsync(PluginWrite.Invalid("The package signature does not match"));

        ServerError refused = await Refused(() =>
            Catalogue(installs.Object).Act(Request($"plugin_{Plugin}", "install"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Invalid);
    }

    [Fact]
    public async Task Act_InstallOfAnUnknownPlugin_AnswersNotFound()
    {
        Mock<IPluginInstallWrites> installs = new();
        installs
            .Setup(value => value.Install(Plugin, null, Any))
            .ReturnsAsync(PluginWrite.NotFound("Plugin not found"));

        ServerError refused = await Refused(() =>
            Catalogue(installs.Object).Act(Request($"plugin_{Plugin}", "install"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    private static PluginQuotasPageController Quotas(IPluginQuotaWrites writes) =>
        new(NoPlugins(), writes) { ControllerContext = Manager() };

    private static QuotaBody Quota(string? plugin, string? cpu = "50") =>
        new(plugin, cpu, "1048576", "0", "0");

    [Fact]
    public void Quota_ListsThePluginAndTheFourLimitsAsFields()
    {
        FieldNames(Quotas(Mock.Of<IPluginQuotaWrites>()).Quota())
            .Should()
            .Equal("pluginId", "cpuPercent", "memoryBytes", "diskBytes", "uploadBytesPerSecond");
    }

    [Fact]
    public async Task Set_WithoutAPlugin_AnswersMalformedAndSavesNothing()
    {
        Mock<IPluginQuotaWrites> writes = new();

        ServerError refused = await Refused(() => Quotas(writes.Object).Set(Quota(null)));

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
        writes.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Set_WithAWordForALimit_AnswersInvalid()
    {
        ServerError refused = await Refused(() =>
            Quotas(Mock.Of<IPluginQuotaWrites>()).Set(Quota(Plugin.ToString(), "lots"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Invalid);
    }

    [Fact]
    public async Task Set_OfAnUnknownPlugin_AnswersNotFound()
    {
        Mock<IPluginQuotaWrites> writes = new();
        writes
            .Setup(value => value.Set(Plugin, It.IsAny<PluginQuotaInput>()))
            .Returns(PluginWrite.NotFound("Plugin not found"));

        ServerError refused = await Refused(() =>
            Quotas(writes.Object).Set(Quota(Plugin.ToString()))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    [Fact]
    public async Task Set_WithGoodLimits_SavesThemInTheUnitsOfTheOldRoute()
    {
        Mock<IPluginQuotaWrites> writes = new();
        writes
            .Setup(value => value.Set(Plugin, new(50, 1048576, 0, 0)))
            .Returns(PluginWrite.Done("dashboard.plugins.quota_saved"));

        WriteAnswer answer = await Quotas(writes.Object).Set(Quota(Plugin.ToString()));

        answer.Message!.Key.Should().Be("dashboard.plugins.quota_saved");
    }

    private static PluginLanDevicesPageController Devices(IPluginLanDeviceWrites writes) =>
        new(NoPlugins(), writes) { ControllerContext = Manager() };

    [Fact]
    public void NewDevice_ListsThePluginAndTheNameAsFields()
    {
        FieldNames(Devices(Mock.Of<IPluginLanDeviceWrites>()).NewDevice())
            .Should()
            .Equal("pluginId", "name");
    }

    [Fact]
    public async Task Add_OfADeviceWithoutAName_AnswersMalformed()
    {
        ServerError refused = await Refused(() =>
            Devices(Mock.Of<IPluginLanDeviceWrites>()).Add(new(Plugin.ToString(), null))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
    }

    [Fact]
    public async Task Add_OfADevice_TellsTheAddressOnce()
    {
        Mock<IPluginLanDeviceWrites> writes = new();
        writes
            .Setup(value => value.Add(Plugin, "Kitchen tablet"))
            .Returns(
                new PluginWrite<PluginLanDeviceAdded>(
                    PluginWriteStatus.Done,
                    "Device added",
                    new(
                        "device-1",
                        "Kitchen tablet",
                        "secret-1",
                        "/api/v1/plugins/x/lan/device-1/secret-1"
                    )
                )
            );

        WriteAnswer answer = await Devices(writes.Object)
            .Add(new(Plugin.ToString(), "Kitchen tablet"));

        answer.Message!.Key.Should().Be(PluginLanDevicesPageController.AddedKey);
        answer
            .Message.Values.Should()
            .BeEquivalentTo(new { address = "/api/v1/plugins/x/lan/device-1/secret-1" });
    }

    [Fact]
    public async Task Act_RevokeOfADeviceThePluginDoesNotHave_AnswersNotFound()
    {
        Mock<IPluginLanDeviceWrites> writes = new();
        writes
            .Setup(value => value.Remove(Plugin, "device-9"))
            .Returns(PluginWrite.NotFound("This plugin has no such device"));

        ServerError refused = await Refused(() =>
            Devices(writes.Object).Act(Request($"device_{Plugin}_device-9", "revoke"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Content.NotFound);
    }

    [Fact]
    public async Task Act_RevokeOfARowWithoutAPlugin_AnswersInvalid()
    {
        ServerError refused = await Refused(() =>
            Devices(Mock.Of<IPluginLanDeviceWrites>()).Act(Request("device_nojoint", "revoke"))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Invalid);
    }

    private static PluginUserDataPageController UserData(IPluginUserDataWrites writes) =>
        new(NoPlugins(), writes) { ControllerContext = DashboardPages.As(Publisher().Object) };

    [Fact]
    public void Delete_ListsThePluginAndTheAccountAsFields()
    {
        FieldNames(UserData(Mock.Of<IPluginUserDataWrites>()).Delete())
            .Should()
            .Equal("pluginId", "userId");
    }

    [Fact]
    public async Task DeleteData_WithoutAnAccount_DeletesTheCallersOwn()
    {
        Mock<IPluginUserDataWrites> writes = new();
        writes
            .Setup(value =>
                value.Delete(It.IsAny<ClaimsPrincipal>(), Plugin, DashboardPages.Caller)
            )
            .Returns(PluginWrite.Done("Gone"));

        await UserData(writes.Object).DeleteData(new(Plugin.ToString(), null));

        writes.Verify(
            value => value.Delete(It.IsAny<ClaimsPrincipal>(), Plugin, DashboardPages.Caller),
            Times.Once
        );
    }

    [Fact]
    public async Task DeleteData_OfAnotherAccountWithoutTheRight_AnswersForbidden()
    {
        Guid other = Guid.Parse("00000000-0000-4000-8000-0000000000b2");
        Mock<IPluginUserDataWrites> writes = new();
        writes
            .Setup(value => value.Delete(It.IsAny<ClaimsPrincipal>(), Plugin, other))
            .Returns(PluginWrite.Forbidden("That is not your account"));

        ServerError refused = await Refused(() =>
            UserData(writes.Object).DeleteData(new(Plugin.ToString(), other.ToString()))
        );

        refused.Code.Should().Be(ProblemCatalogue.Auth.Forbidden);
    }

    [Fact]
    public async Task DeleteData_WithoutAPlugin_AnswersMalformed()
    {
        ServerError refused = await Refused(() =>
            UserData(Mock.Of<IPluginUserDataWrites>()).DeleteData(new(null, null))
        );

        refused.Code.Should().Be(ProblemCatalogue.Request.Malformed);
    }
}
