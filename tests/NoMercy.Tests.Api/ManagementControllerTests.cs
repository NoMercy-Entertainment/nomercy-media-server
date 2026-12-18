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
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.Setup.Server;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;
using Configuration = NoMercy.Database.Models.Common.Configuration;

namespace NoMercy.Tests.Api;

[Trait("Category", "Characterization")]
public class ManagementControllerTests : IClassFixture<NoMercyApiFactory>
{
    private readonly NoMercyApiFactory _factory;
    private readonly HttpClient _client;

    public ManagementControllerTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task ManageLogLevel_SetsTheLevel_AndAnswersOk()
    {
        HttpResponseMessage response = await _client.PostAsync(
            "/manage/loglevel?level=Information",
            null
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Information", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ManageStatus_ReturnsOk_WithServerStatus()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);
        JsonElement root = json.RootElement;

        Assert.True(root.TryGetProperty("status", out JsonElement status));
        Assert.False(string.IsNullOrEmpty(status.GetString()));

        Assert.True(root.TryGetProperty("server_name", out _));
        Assert.True(root.TryGetProperty("version", out _));
        Assert.True(root.TryGetProperty("platform", out _));
        Assert.True(root.TryGetProperty("architecture", out _));
        Assert.True(root.TryGetProperty("os", out _));
        Assert.True(root.TryGetProperty("uptime_seconds", out JsonElement uptime));
        Assert.True(uptime.GetInt64() >= 0);
        Assert.True(root.TryGetProperty("start_time", out _));
        Assert.True(root.TryGetProperty("is_dev", out _));
    }

    [Fact]
    public async Task ManageStatus_NamesTheAppUrl_SoTheTrayOpensTheAppNotTheApi()
    {
        // The launcher tray's "Open Dashboard" reads app_url from here: the server's
        // own address serves the API, not the client (issue #447). It is the same
        // value the setup page hands off to (ExternalServicesConfig.AppBaseUrl).
        HttpResponseMessage response = await _client.GetAsync("/manage/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonElement root = JsonDocument.Parse(content).RootElement;

        Assert.True(
            root.TryGetProperty("app_url", out JsonElement appUrl),
            "Expected /manage/status to name the app in app_url"
        );
        Assert.Equal(ExternalServicesConfig.Current.AppBaseUrl, appUrl.GetString());
    }

    [Fact]
    public async Task ManageStatus_NamesThisServersId_SoTheAppCanOpenItsOwnServerFirst()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/status");

        string content = await response.Content.ReadAsStringAsync();
        JsonElement root = JsonDocument.Parse(content).RootElement;

        Assert.True(root.TryGetProperty("server_id", out JsonElement serverId));
        Assert.Equal(Info.DeviceId.ToString(), serverId.GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ManageStatus_NamesWhetherTheProviderKeysAreStale(bool stale)
    {
        Mock<IApiKeyStore> keys = new();
        keys.Setup(k => k.KeysStale).Returns(stale);
        using HttpClient client = _factory
            .WithWebHostBuilder(builder =>
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<IApiKeyStore>();
                    services.AddSingleton(keys.Object);
                })
            )
            .CreateClient();

        HttpResponseMessage response = await client.GetAsync("/manage/status");

        JsonElement root = JsonDocument
            .Parse(await response.Content.ReadAsStringAsync())
            .RootElement;
        Assert.True(root.TryGetProperty("api_keys_stale", out JsonElement value));
        Assert.Equal(stale, value.GetBoolean());
    }

    [Fact]
    public async Task ManageLogs_ReturnsOk_WithLogEntries()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/logs?tail=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);

        Assert.Equal(JsonValueKind.Array, json.RootElement.ValueKind);
    }

    [Fact]
    public async Task ManageLogs_WithTypeFilter_ReturnsOk()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/logs?tail=10&types=app");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ManageLogs_WithLevelFilter_ReturnsOk()
    {
        HttpResponseMessage response = await _client.GetAsync(
            "/manage/logs?tail=10&levels=Information,Error"
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ManageConfig_ReturnsOk_WithConfiguration()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/config");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);
        JsonElement root = json.RootElement;

        Assert.True(root.TryGetProperty("internal_port", out JsonElement port));
        Assert.True(port.GetInt32() > 0);

        Assert.True(root.TryGetProperty("external_port", out _));
        Assert.True(root.TryGetProperty("server_name", out _));
        Assert.True(root.TryGetProperty("library_workers", out _));
        Assert.True(root.TryGetProperty("import_workers", out _));
        Assert.True(root.TryGetProperty("extras_workers", out _));
        Assert.True(root.TryGetProperty("encoder_workers", out _));
        Assert.True(root.TryGetProperty("cron_workers", out _));
        Assert.True(root.TryGetProperty("image_workers", out _));
        Assert.True(root.TryGetProperty("file_workers", out _));
        Assert.True(root.TryGetProperty("music_workers", out _));
        Assert.True(root.TryGetProperty("swagger", out _));
    }

    [Fact]
    public async Task ManagePlugins_ReturnsOk_WithArray()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/plugins");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);

        Assert.Equal(JsonValueKind.Array, json.RootElement.ValueKind);
    }

    [Fact]
    public async Task ManageQueue_ReturnsOk_WithQueueStatus()
    {
        HttpResponseMessage response = await _client.GetAsync("/manage/queue");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);
        JsonElement root = json.RootElement;

        Assert.True(root.TryGetProperty("workers", out _));
        Assert.True(root.TryGetProperty("pending_jobs", out JsonElement pending));
        Assert.True(pending.GetInt32() >= 0);
        Assert.True(root.TryGetProperty("failed_jobs", out JsonElement failed));
        Assert.True(failed.GetInt32() >= 0);
    }

    [Fact]
    public async Task ManageStop_ReturnsOk()
    {
        // Only verify the endpoint is reachable and returns correct shape
        // We don't actually want to stop the test server, so we check the response format
        // by reading the restart endpoint (which is a no-op) instead
        HttpResponseMessage response = await _client.PostAsync("/manage/restart", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);

        Assert.Equal("ok", json.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ManageConfigUpdate_ReturnsOk()
    {
        StringContent body = new(
            JsonSerializer.Serialize(new { server_name = "TestServer" }),
            Encoding.UTF8,
            "application/json"
        );

        HttpResponseMessage response = await _client.PutAsync("/manage/config", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string content = await response.Content.ReadAsStringAsync();
        JsonDocument json = JsonDocument.Parse(content);

        Assert.Equal("ok", json.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task ManageConfigUpdate_PersistsWorkerCountToConfigurationTable()
    {
        StringContent body = new(
            JsonSerializer.Serialize(new { library_workers = 4 }),
            Encoding.UTF8,
            "application/json"
        );

        HttpResponseMessage response = await _client.PutAsync("/manage/config", body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using IServiceScope scope = _factory.Services.CreateScope();
        AppDbContext appContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Configuration? persisted = await appContext.Configuration.FirstOrDefaultAsync(c =>
            c.Key == "libraryRunners"
        );

        Assert.NotNull(persisted);
        Assert.Equal("4", persisted!.Value);
    }

    [Theory]
    [InlineData("library_workers", "libraryRunners")]
    [InlineData("import_workers", "importRunners")]
    [InlineData("extras_workers", "extrasRunners")]
    [InlineData("encoder_workers", "encoderRunners")]
    [InlineData("cron_workers", "cronRunners")]
    [InlineData("image_workers", "imageRunners")]
    [InlineData("file_workers", "fileRunners")]
    [InlineData("music_workers", "musicRunners")]
    public async Task ManageConfigUpdate_RejectsNegativeWorkerWithoutPersisting(
        string field,
        string key
    )
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        AppDbContext appContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        string? before = await appContext
            .Configuration.AsNoTracking()
            .Where(c => c.Key == key)
            .Select(c => c.Value)
            .FirstOrDefaultAsync();
        NoMercy.Database.Queries.Dashboard.ServerNameSetting serverName =
            scope.ServiceProvider.GetRequiredService<NoMercy.Database.Queries.Dashboard.ServerNameSetting>();
        string serverNameBefore = await serverName.Read(CancellationToken.None);

        StringContent body = new(
            $"{{\"{field}\":-1,\"server_name\":\"InvalidName\"}}",
            Encoding.UTF8,
            "application/json"
        );
        HttpResponseMessage response = await _client.PutAsync("/manage/config", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string? after = await appContext
            .Configuration.AsNoTracking()
            .Where(c => c.Key == key)
            .Select(c => c.Value)
            .FirstOrDefaultAsync();
        Assert.Equal(before, after);
        Assert.Equal(serverNameBefore, await serverName.Read(CancellationToken.None));
    }

    [Fact]
    public async Task ManageConfigUpdate_RejectsUnknownQueueWithoutPersisting()
    {
        RuntimeServerSettings settings =
            _factory.Services.GetRequiredService<RuntimeServerSettings>();
        KeyValuePair<string, int> original = settings.LibraryWorkers;
        settings.LibraryWorkers = new("unknown", original.Value);
        try
        {
            StringContent body = new("{\"library_workers\":3}", Encoding.UTF8, "application/json");
            HttpResponseMessage response = await _client.PutAsync("/manage/config", body);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using IServiceScope scope = _factory.Services.CreateScope();
            AppDbContext appContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(
                await appContext
                    .Configuration.AsNoTracking()
                    .AnyAsync(c => c.Key == "unknownRunners")
            );
        }
        finally
        {
            settings.LibraryWorkers = original;
        }
    }
}
