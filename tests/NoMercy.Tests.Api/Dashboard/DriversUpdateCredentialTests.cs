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
using Microsoft.EntityFrameworkCore;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Admin;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Queries.Storage;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Information;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

public class DriversUpdateCredentialTests
{
    // The writes under test never read the driver list.
    private static readonly DriverQueries UnusedQueries = new(Mock.Of<IDbContextFactory<MediaContext>>());

    [Fact]
    public async Task Update_InvalidConfig_Returns400WithoutReplacingCredentials()
    {
        string? previousAppPath = Environment.GetEnvironmentVariable("NOMERCY_APP_PATH");
        string appPath = Path.Combine(AppContext.BaseDirectory, $"driver-test-{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", appPath);

        try
        {
            Directory.CreateDirectory(AppFiles.SecretsPath);
            Ulid id = Ulid.NewUlid();
            string credentialRef = $"driver:{id}";
            CredentialManager.SetCredentials(
                credentialRef,
                "old-access",
                "old-secret",
                string.Empty
            );

            Driver driver = new()
            {
                Id = id,
                Name = "test-driver",
                Type = "s3",
                Config = "{\"bucket\":\"old-bucket\",\"region\":\"old-region\"}",
            };
            Mock<IDriverRepository> repository = new();
            repository.Setup(r => r.GetDriverByIdAsync(id)).ReturnsAsync(driver);
            DriversController controller = new(
                new DriverWrites(repository.Object, UnusedQueries, Mock.Of<IStorageFactory>())
            )
            {
                ControllerContext = new() { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() },
            };

            IActionResult result = await controller.Update(
                id,
                new UpdateDriverRequestDto
                {
                    Config = JObject.Parse("{\"region\":\"new-region\"}"),
                    Credentials = new DriverCredentialsDto
                    {
                        AccessKey = "new-access",
                        SecretKey = "new-secret",
                    },
                }
            );

            result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(400);
            UserPass? stored = CredentialManager.Credential(credentialRef);
            stored.Should().NotBeNull();
            stored!.Username.Should().Be("old-access");
            stored.Password.Should().Be("old-secret");
            repository.Verify(r => r.UpdateDriverAsync(It.IsAny<Driver>()), Times.Never);
        }
        finally
        {
            Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", previousAppPath);
            Directory.Delete(appPath, recursive: true);
        }
    }

    [Fact]
    public async Task UpdateCredentials_SystemLocalDriver_Returns409WithoutTouchingTheDriver()
    {
        string? previousAppPath = Environment.GetEnvironmentVariable("NOMERCY_APP_PATH");
        string appPath = Path.Combine(AppContext.BaseDirectory, $"driver-test-{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", appPath);

        Ulid id = Driver.SystemLocalDriverId;
        string credentialRef = $"driver:{id}";

        try
        {
            Directory.CreateDirectory(AppFiles.SecretsPath);

            Driver driver = new()
            {
                Id = id,
                Name = "System Local",
                Type = "local",
                Config = null,
            };
            Mock<IDriverRepository> repository = new();
            repository.Setup(r => r.GetDriverByIdAsync(id)).ReturnsAsync(driver);
            DriversController controller = new(
                new DriverWrites(repository.Object, UnusedQueries, Mock.Of<IStorageFactory>())
            )
            {
                ControllerContext = new() { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() },
            };

            IActionResult result = await controller.UpdateCredentials(
                id,
                new DriverCredentialsDto { AccessKey = "new-access", SecretKey = "new-secret" }
            );

            result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(409);
            driver.Config.Should().BeNull("the built-in system local driver is immutable");
            CredentialManager.Credential(credentialRef).Should().BeNull();
            repository.Verify(r => r.UpdateDriverAsync(It.IsAny<Driver>()), Times.Never);
        }
        finally
        {
            CredentialManager.RemoveCredentials(credentialRef);
            Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", previousAppPath);
            Directory.Delete(appPath, recursive: true);
        }
    }
}
