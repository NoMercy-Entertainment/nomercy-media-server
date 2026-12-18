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

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json;
using NoMercy.Api.Controllers;
using NoMercy.NmSystem.Status;
using NoMercy.Setup.Server;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Controllers;

/// <summary>
/// The Launcher and the CLI read the answer of POST manage/update by its words and its
/// snake_case fields. Every expected string below was captured from the controller before
/// the staging sequence moved into a service.
/// </summary>
[Trait("Category", "Unit")]
public class ManagementUpdateResponseTests
{
    private const string StagedPath = "/data/bin/NoMercyMediaServer_temp";

    private const string ContainerAnswer =
        """200 {"status":"ok","message":"This server runs in a container. Pull the new image to update it — a binary swap here cannot take effect.","use_container_image":true,"latest_version":"1.2.4"}""";

    private const string PackageAnswer =
        """200 {"status":"ok","message":"This is a package installation. Use your package manager to update.","use_installer":true,"latest_version":"1.2.4"}""";

    private const string ServerError =
        "500 Internal Server Error. | {0} | /docs/errors/internal-server-error";

    private static string Describe(IActionResult? result)
    {
        return result switch
        {
            null => "null",
            OkObjectResult ok => $"200 {JsonConvert.SerializeObject(ok.Value)}",
            ObjectResult { Value: ProblemDetails problem } =>
                $"{problem.Status} {problem.Title} | {problem.Detail} | {problem.Type}",
            _ => result.GetType().Name,
        };
    }

    private static ServerUpdateService NewService(IStorageDriver driver) =>
        new(driver, Mock.Of<IStorage>(), NullLogger<ServerUpdateService>.Instance);

    private static ManagementController NewController(ServerUpdateService service)
    {
        UpdateStatus status = new() { LatestVersion = "1.2.4" };
        return new(
            NullLogger<ManagementController>.Instance,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            service,
            null!,
            null!,
            status,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!,
            null!
        );
    }

    private static string ViaStaging(StagingState state)
    {
        ServerUpdateService service = NewService(Mock.Of<IStorageDriver>());
        ServerUpdateOutcome? outcome = service.FromStaging(new(state, "1.2.4"), StagedPath);
        return outcome switch
        {
            null => "null",
            _ => Describe(NewController(service).ToResponse(outcome)),
        };
    }

    private static string ViaDownload(ServerUpdateResult result, bool stagedFileThere)
    {
        Mock<IStorageDriver> driver = new();
        driver.Setup(d => d.FileExists(StagedPath)).Returns(stagedFileThere);
        driver.Setup(d => d.GetFileSize(StagedPath)).Returns(4096);
        ServerUpdateService service = NewService(driver.Object);
        return Describe(
            NewController(service).ToResponse(service.FromDownload(result, StagedPath))
        );
    }

    [Fact]
    public void StagingState_ContainerImage_AnswersUseContainerImage()
    {
        ViaStaging(StagingState.ContainerImage).Should().Be(ContainerAnswer);
    }

    [Fact]
    public void StagingState_PackageManager_AnswersUseInstaller()
    {
        ViaStaging(StagingState.PackageManager).Should().Be(PackageAnswer);
    }

    [Fact]
    public void StagingState_AlreadyStaged_NamesTheVersionAndThePath()
    {
        ViaStaging(StagingState.AlreadyStaged)
            .Should()
            .Be(
                """200 {"status":"ok","message":"Update to 1.2.4 already staged.","path":"/data/bin/NoMercyMediaServer_temp"}"""
            );
    }

    [Fact]
    public void StagingState_BinaryOnDiskIsNewer_SaysRestartNeeded()
    {
        ViaStaging(StagingState.BinaryOnDiskIsNewer)
            .Should()
            .Be(
                """200 {"status":"ok","message":"Binary on disk is already 1.2.4, restart needed."}"""
            );
    }

    [Fact]
    public void StagingState_NeedsDownload_AnswersNothingYet()
    {
        ViaStaging(StagingState.NeedsDownload).Should().Be("null");
    }

    [Fact]
    public void ServerUpdateResult_AlreadyUpToDate_SaysAlreadyUpToDate()
    {
        ViaDownload(ServerUpdateResult.AlreadyUpToDate, true)
            .Should()
            .Be("""200 {"status":"ok","message":"Server is already up to date."}""");
    }

    [Fact]
    public void ServerUpdateResult_UseContainerImage_AnswersUseContainerImage()
    {
        ViaDownload(ServerUpdateResult.UseContainerImage, true).Should().Be(ContainerAnswer);
    }

    [Fact]
    public void ServerUpdateResult_UsePackageManager_AnswersUseInstaller()
    {
        ViaDownload(ServerUpdateResult.UsePackageManager, true).Should().Be(PackageAnswer);
    }

    [Fact]
    public void ServerUpdateResult_UseInstaller_AnswersUseInstallerWithTheLatestVersion()
    {
        ViaDownload(ServerUpdateResult.UseInstaller, true)
            .Should()
            .Be(
                """200 {"status":"ok","message":"This is an installer deployment. Use the installer to update.","use_installer":true,"latest_version":"1.2.4"}"""
            );
    }

    [Fact]
    public void ServerUpdateResult_RestartNeeded_SaysRestartNeeded()
    {
        ViaDownload(ServerUpdateResult.RestartNeeded, true)
            .Should()
            .Be(
                """200 {"status":"ok","message":"Binary on disk is already the latest version, restart needed to apply."}"""
            );
    }

    [Fact]
    public void ServerUpdateResult_NoAssetFound_AnswersServerError()
    {
        ViaDownload(ServerUpdateResult.NoAssetFound, true)
            .Should()
            .Be(
                string.Format(
                    ServerError,
                    "No suitable update asset found for the current platform."
                )
            );
    }

    [Fact]
    public void ServerUpdateResult_Downloaded_NamesThePathAndTheSize()
    {
        ViaDownload(ServerUpdateResult.Downloaded, true)
            .Should()
            .Be(
                """200 {"status":"ok","message":"Update downloaded and staged.","path":"/data/bin/NoMercyMediaServer_temp","size":4096}"""
            );
    }

    [Fact]
    public void ServerUpdateResult_DownloadedButTheFileIsGone_AnswersServerError()
    {
        ViaDownload(ServerUpdateResult.Downloaded, false)
            .Should()
            .Be(
                string.Format(
                    ServerError,
                    "Download completed but staged file not found. This may be caused by antivirus software quarantining the file."
                )
            );
    }

    [Fact]
    public void ServerUpdateResult_UnknownValue_AnswersServerError()
    {
        ViaDownload((ServerUpdateResult)99, true)
            .Should()
            .Be(string.Format(ServerError, "Unexpected update result."));
    }

    [Fact]
    public void Tests_CoverEveryStagingStateAndEveryServerUpdateResult()
    {
        Enum.GetValues<StagingState>().Should().HaveCount(5);
        Enum.GetValues<ServerUpdateResult>().Should().HaveCount(7);
    }
}
