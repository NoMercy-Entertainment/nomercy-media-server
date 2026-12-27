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
using Microsoft.Extensions.Logging;
using Moq;
using NoMercy.Api.Controllers.V1.Music;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;
using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using Xunit;

namespace NoMercy.Tests.Api.Music;

[Trait("Category", "Unit")]
public class AlbumEditTests
{
    [Fact]
    public async Task An_edited_album_tells_that_it_changed()
    {
        Album album = new() { Id = Guid.NewGuid(), LibraryId = Ulid.NewUlid() };
        Mock<IMusicRepository> repository = new();
        repository
            .Setup(data => data.GetAlbumForEditAsync(album.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(album);
        Mock<IEventBus> events = new();
        AlbumsController controller = new(
            Mock.Of<ILogger<AlbumsController>>(),
            repository.Object,
            events.Object,
            Mock.Of<IJobDispatcher>(),
            Mock.Of<IMusicCoverStore>()
        );

        IActionResult result = await controller.Edit(album.Id, new() { Name = "New name" });

        result.Should().BeOfType<OkObjectResult>();
        events.Verify(
            bus =>
                bus.PublishAsync(
                    It.Is<MusicAlbumEditedEvent>(edit =>
                        edit.AlbumId == album.Id && edit.LibraryId == album.LibraryId
                    ),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }
}
