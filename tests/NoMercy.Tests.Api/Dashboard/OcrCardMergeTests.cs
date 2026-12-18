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

using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Admin;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Jobs.SubtitleJobs;
using NoMercy.Queue.MediaServer.Repositories;
using NoMercyQueue;
using NoMercyQueue.Core.Models;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

[Trait("Category", "Unit")]
public class OcrCardMergeTests
{
    private const string Folder = "Libraries/Films/Example.Film.(2020)";

    private static QueueJobModel LegacyRow(
        int id,
        string language,
        string folder = Folder,
        DateTime? reservedAt = null
    )
    {
        SubtitleOcrBackfillJob job = new(
            Ulid.NewUlid().ToString(),
            Ulid.NewUlid().ToString(),
            folder,
            []
        )
        {
            SupFileName = $"Example.Film.{language}.full.sup",
            Language = language,
            MediaTitle = "Example Film",
            Variant = "full",
        };

        return new()
        {
            Id = id,
            Priority = 1,
            Queue = "encoder",
            Payload = SerializationHelper.Serialize(job),
            ReservedAt = reservedAt,
        };
    }

    private static List<MaintenanceJob> Read(params QueueJobModel[] rows) =>
        [.. rows.Select(row => TasksController.ReadMaintenanceJob(row)!)];

    [Fact]
    public void TwoLegacyRowsOfOneFolder_BecomeOneCardWithBothLanguages()
    {
        List<MaintenanceJob> cards = TasksController.MergeOcrCards(
            Read(LegacyRow(1, "eng"), LegacyRow(2, "nld"))
        );

        cards.Should().ContainSingle();
        cards[0].Dto.Languages.Should().Equal("eng", "nld");
        cards[0].Dto.InputFile.Should().BeEmpty();
        cards[0].Dto.Kind.Should().Be("subtitles");
    }

    [Fact]
    public void OcrRowsOfDifferentFolders_StayApart()
    {
        List<MaintenanceJob> cards = TasksController.MergeOcrCards(
            Read(LegacyRow(1, "eng"), LegacyRow(2, "eng", "Libraries/Films/Other.(2021)"))
        );

        cards.Should().HaveCount(2);
    }

    [Fact]
    public void AMergedCardWithAReservedRow_IsRunningAndActsOnThatRow()
    {
        List<MaintenanceJob> cards = TasksController.MergeOcrCards(
            Read(LegacyRow(1, "eng"), LegacyRow(2, "nld", reservedAt: DateTime.UtcNow))
        );

        cards[0].Dto.Status.Should().Be("running");
        cards[0].Dto.Id.Should().Be(2);
    }

    [Fact]
    public void OtherKindsOfCard_HaveNoLanguages()
    {
        MaintenanceJob preview = TasksController.ReadMaintenanceJob(
            new()
            {
                Id = 9,
                Queue = "encoder",
                Payload = SerializationHelper.Serialize(
                    new SpriteSheetUpgradeJob("a", "b", "Libraries/x", "x")
                ),
            }
        )!;

        TasksController.MergeOcrCards([preview])[0].Dto.Languages.Should().BeNull();
    }

    [Fact]
    public async Task CancelOfAMergedCard_RemovesEveryPendingRowOfTheFolderAndKeepsAReservedOne()
    {
        QueueJobModel[] rows =
        [
            LegacyRow(1, "eng"),
            LegacyRow(2, "nld"),
            LegacyRow(3, "fra", reservedAt: DateTime.UtcNow),
            LegacyRow(4, "eng", "Libraries/Films/Other.(2021)"),
        ];

        Mock<IQueueTaskRepository> repository = new();
        repository.Setup(r => r.DeleteJobAsync(1, default)).ReturnsAsync(rows[0]);
        repository.Setup(r => r.DeleteJobAsync(2, default)).ReturnsAsync(rows[1]);
        repository.Setup(r => r.GetEncoderQueueJobsAsync(default)).ReturnsAsync([.. rows[1..]]);

        TasksController controller = new(
            null!,
            repository.Object,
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
            null!,
            new NoMercy.Api.DashboardWrites.EncodingQueueWrites(
                repository.Object,
                Mock.Of<NoMercy.Encoder.Execution.IEncoderProcessRegistry>()
            )
        );

        await controller.DeleteTask(1);

        repository.Verify(r => r.DeleteJobAsync(2, default), Times.Once);
        repository.Verify(r => r.DeleteJobAsync(3, default), Times.Never);
        repository.Verify(r => r.DeleteJobAsync(4, default), Times.Never);
    }
}
