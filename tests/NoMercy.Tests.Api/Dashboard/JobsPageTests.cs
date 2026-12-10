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

using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Dashboard;
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Queue.MediaServer.Jobs;
using NoMercy.Rune;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public class JobsPageTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<QueueContext> _options;
    private readonly IDbContextFactory<QueueContext> _factory;

    public JobsPageTests()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<QueueContext>().UseSqlite(_connection).Options;

        using (QueueContext ctx = new(_options))
            ctx.Database.EnsureCreated();

        Mock<IDbContextFactory<QueueContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        _factory = factory.Object;
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Running_Owner_SeesOnlyTheJobsAWorkerHolds_LongestRunningFirst()
    {
        int later = Seed("encoder", startedMinutesAgo: 5);
        int first = Seed("encoder", startedMinutesAgo: 30);
        Seed("library", startedMinutesAgo: null);

        List<NMJobItem> items = [.. await Page(owner: true).Running()];

        items.Select(item => item.JobId).Should().Equal(first, later);
        items[0].Queue.Should().Be("encoder");
        items[0].StartedAt.Should().Be(Now.AddMinutes(-30));
    }

    [Fact]
    public async Task Running_NotTheOwner_SeesNothing()
    {
        Seed("encoder", startedMinutesAgo: 5);

        IEnumerable<NMJobItem> items = await Page(owner: false).Running();

        items.Should().BeEmpty();
    }

    [Fact]
    public async Task Running_ListSizeSettingIsOne_ShowsTheLongestRunningJob()
    {
        Seed("encoder", startedMinutesAgo: 5);
        int first = Seed("encoder", startedMinutesAgo: 30);

        List<NMJobItem> items = [.. await Page(owner: true, listSize: "1").Running()];

        items.Select(item => item.JobId).Should().Equal(first);
    }

    [Fact]
    public async Task Running_AJob_IsNamedSoTheClientCanFollowItsRoom()
    {
        int id = Seed("encoder", startedMinutesAgo: 5);

        List<NMJobItem> items = [.. await Page(owner: true).Running()];

        items[0].Id.Should().Be($"job_{id}");
    }

    private JobsPageController Page(bool owner, string? listSize = null)
    {
        HashSet<Permission> permissions = [Permission.MediaAccess];
        if (owner)
            permissions.Add(Permission.Owner);

        ClientInfo client = new(
            new(Guid.NewGuid(), permissions),
            new(Screen.Desktop, Input.Pointer, new HashSet<string>()),
            "en",
            "US"
        );
        ServiceCollection services = new();
        services.AddSingleton(client);

        Mock<IConfigurationStore> config = new();
        config.Setup(c => c.GetValue(JobsPageSettings.ListSizeKey)).Returns(listSize);

        return new(new JobQueries(_factory), new JobsPageSettings(config.Object))
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    RequestServices = services.BuildServiceProvider(),
                },
            },
        };
    }

    private int Seed(string queue, int? startedMinutesAgo)
    {
        using QueueContext ctx = new(_options);
        QueueJob job = new()
        {
            Queue = queue,
            Payload = "{}",
            AvailableAt = Now.AddHours(-1),
            CreatedAt = Now.AddHours(-1),
        };
        if (startedMinutesAgo is { } minutes)
            job.ReservedAt = Now.AddMinutes(-minutes);

        ctx.QueueJobs.Add(job);
        ctx.SaveChanges();
        return job.Id;
    }
}
