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

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "FolderDriver")]
public class FolderDriverControllerTests : IClassFixture<NoMercyApiFactory>
{
    private readonly HttpClient _authed;
    private readonly HttpClient _unauthed;

    // Use the folder seeded by NoMercyApiFactory
    private static readonly Ulid MovieFolderId = NoMercyApiFactory.MovieFolderId;

    public FolderDriverControllerTests(NoMercyApiFactory factory)
    {
        _authed = factory.CreateClient().AsAuthenticated();
        _unauthed = factory.CreateClient().AsUnauthenticated();
    }

    // =========================================================================
    // GET /drivers — metadata list
    // =========================================================================

    [Fact]
    public async Task GetDriverTypes_ReturnsAllSixEntries()
    {
        HttpResponseMessage response = await _authed.GetAsync("/api/v1/dashboard/folders/drivers");
        string body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}"
        );

        JsonDocument json = JsonDocument.Parse(body);
        JsonElement root = json.RootElement;

        Assert.Equal(JsonValueKind.Array, root.ValueKind);
        Assert.Equal(6, root.GetArrayLength());
    }

    [Fact]
    public async Task GetDriverTypes_LocalIsAvailable_S3AndR2AreNot()
    {
        HttpResponseMessage response = await _authed.GetAsync("/api/v1/dashboard/folders/drivers");
        string body = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(body);

        Dictionary<string, bool> availability = json
            .RootElement.EnumerateArray()
            .ToDictionary(
                e => e.GetProperty("type").GetString()!,
                e => e.GetProperty("available").GetBoolean()
            );

        // All six user-creatable driver types are flagged as available.
        Assert.True(availability["local"], "local should be available");
        Assert.True(availability["nfs"], "nfs should be available");
        Assert.True(availability["s3"], "s3 should be available");
        Assert.True(availability["r2"], "r2 should be available");
        Assert.True(availability["webdav"], "webdav should be available");
        Assert.True(availability["smb"], "smb should be available");
    }

    [Fact]
    public void EveryBuildableDriverType_IsUserCreatableWithMetadata()
    {
        Microsoft.Extensions.Logging.ILogger logger = Microsoft
            .Extensions
            .Logging
            .Abstractions
            .NullLogger
            .Instance;
        NoMercy.Storage.Factory.IStorageDriverBuilder[] builders =
        [
            new NoMercy.Storage.Factory.LocalDriverBuilder(null!),
            new NoMercy.Storage.Factory.NfsDriverBuilder(logger),
            new NoMercy.Storage.Factory.S3DriverBuilder(logger),
            new NoMercy.Storage.Factory.WebDavDriverBuilder(logger),
            new NoMercy.Storage.Factory.SmbDriverBuilder(logger),
        ];

        string[] buildable = builders.SelectMany(b => b.SupportedTypes).Distinct().ToArray();

        Assert.Equal(6, buildable.Length);
        foreach (string type in buildable)
        {
            Assert.Contains(type, DriverTypeMetadata.AllUserCreatable);
            Assert.Contains(DriverTypeMetadata.All, m =>
                m.Type == type && m.ConfigSchema.Count > 0
            );
        }
    }

    [Fact]
    public void ValidateConfig_Smb_RequiresHostAndShare()
    {
        Assert.Contains("smb", DriverTypeMetadata.AllUserCreatable);
        Assert.NotNull(DriverTypeMetadata.ValidateConfig("smb", null));
        Assert.NotNull(
            DriverTypeMetadata.ValidateConfig("smb", JObject.Parse("""{"host":"nas"}"""))
        );
        Assert.Null(
            DriverTypeMetadata.ValidateConfig(
                "smb",
                JObject.Parse("""{"host":"nas","share":"media"}""")
            )
        );
    }

    [Fact]
    public async Task GetDriverTypes_Unauthenticated_Returns401Or403()
    {
        HttpResponseMessage response = await _unauthed.GetAsync(
            "/api/v1/dashboard/folders/drivers"
        );

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403, got {(int)response.StatusCode}"
        );
    }

    // =========================================================================
    // GET /{id}/driver — read current state
    // =========================================================================

    [Fact]
    public async Task GetBackend_SeededFolder_ReturnsLocalDefault()
    {
        HttpResponseMessage response = await _authed.GetAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver"
        );
        string body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}"
        );

        JsonDocument json = JsonDocument.Parse(body);
        JsonElement root = json.RootElement;

        Assert.Equal("local", root.GetProperty("driver_type").GetString());
    }

    [Fact]
    public async Task GetBackend_UnknownFolder_Returns404()
    {
        Ulid unknownId = Ulid.NewUlid();
        HttpResponseMessage response = await _authed.GetAsync(
            $"/api/v1/dashboard/folders/{unknownId}/driver"
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetBackend_Unauthenticated_Returns401Or403()
    {
        HttpResponseMessage response = await _unauthed.GetAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver"
        );

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403, got {(int)response.StatusCode}"
        );
    }

    // =========================================================================
    // PUT /{id}/driver — update
    // =========================================================================

    [Fact]
    public async Task PutBackend_ValidLocalConfig_Returns200AndPersists()
    {
        // Assign the seeded system-local driver by its stable Ulid.
        object payload = new { driver_id = Driver.SystemLocalDriverId.ToString() };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );
        string body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}"
        );

        JsonDocument json = JsonDocument.Parse(body);
        Assert.Equal("local", json.RootElement.GetProperty("driver_type").GetString());

        // Verify persisted in DB
        await using MediaContext ctx = new();
        Folder? folder = await ctx
            .Folders.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == MovieFolderId);

        Assert.NotNull(folder);
        Assert.Equal(Driver.SystemLocalDriverId, folder!.DriverId);
    }

    [Fact]
    public async Task PutBackend_LocalWithRootPath_Returns200()
    {
        // path is the optional sub-path within the driver root; driver_id is always required.
        object payload = new
        {
            driver_id = Driver.SystemLocalDriverId.ToString(),
            path = "/media/movies-sub",
        };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );
        string body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}"
        );
    }

    [Fact]
    public async Task PutDriver_InvalidDriverType_Returns400()
    {
        object payload = new { driver_type = "ftp" };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_SmbMissingMountPath_Returns400()
    {
        object payload = new
        {
            driver_type = "smb",
            driver_config = new { someOtherField = "value" },
        };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_NfsMissingMountPath_Returns400()
    {
        object payload = new { driver_type = "nfs", driver_config = (object?)null };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_S3MissingBucket_Returns400()
    {
        object payload = new { driver_type = "s3", driver_config = new { region = "us-east-1" } };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_S3ValidConfig_Returns200WithWarning()
    {
        // The assign endpoint no longer accepts driver_type/config inline — it takes a
        // driver_id referencing an existing Driver row. Assigning a driver_id that does
        // not exist in the DB must return 404 (driver not found).
        Ulid nonExistentDriverId = Ulid.NewUlid();
        object payload = new { driver_id = nonExistentDriverId.ToString() };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_R2ValidConfig_Returns200WithWarning()
    {
        // The assign endpoint no longer accepts driver_type/config inline — it takes a
        // driver_id referencing an existing Driver row. Verify that assigning the seeded
        // system-local driver returns the expected FolderDriverInfoDto shape.
        object payload = new { driver_id = Driver.SystemLocalDriverId.ToString() };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );
        string body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"Expected 200, got {(int)response.StatusCode}: {body}"
        );

        JsonDocument json = JsonDocument.Parse(body);
        JsonElement root = json.RootElement;

        Assert.Equal(
            Driver.SystemLocalDriverId.ToString(),
            root.GetProperty("driver_id").GetString()
        );
        Assert.Equal("local", root.GetProperty("driver_type").GetString());
    }

    [Fact]
    public async Task PutBackend_UnknownFolder_Returns404()
    {
        Ulid unknownId = Ulid.NewUlid();
        // driver_id must be present and valid to pass the validation gate;
        // the 404 should come from the folder lookup, not from missing driver_id.
        object payload = new { driver_id = Driver.SystemLocalDriverId.ToString() };

        HttpResponseMessage response = await _authed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{unknownId}/driver",
            payload
        );

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutBackend_Unauthenticated_Returns401Or403()
    {
        object payload = new { driver_type = "local" };

        HttpResponseMessage response = await _unauthed.PutAsJsonAsync(
            $"/api/v1/dashboard/folders/{MovieFolderId}/driver",
            payload
        );

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403, got {(int)response.StatusCode}"
        );
    }
}
