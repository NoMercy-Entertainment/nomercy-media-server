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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Events.Library;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags("Media Libraries")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.LibraryRead)]
[Route("api/v{version:apiVersion}/libraries/scan-status")]
public class LibraryScanStatusController(LibraryScanProgressTracker tracker) : BaseController
{
    /// <summary>Which libraries are being scanned right now, for "Scanning N of M" on every client.</summary>
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public IActionResult Status()
    {
        LibraryScanSnapshot snapshot = tracker.Snapshot();

        return Ok(
            new LibraryScanStatusDto
            {
                Scanning = snapshot.Scanning,
                Total = snapshot.Total,
                Completed = snapshot.Completed,
                Libraries = snapshot
                    .Libraries.Select(entry => new LibraryScanStatusEntryDto
                    {
                        Id = entry.LibraryId.ToString(),
                        Name = entry.Name,
                        State = entry.State.ToString().ToLowerInvariant(),
                    })
                    .ToList(),
            }
        );
    }
}

public class LibraryScanStatusDto
{
    [JsonProperty("scanning")]
    public bool Scanning { get; set; }

    [JsonProperty("total")]
    public int Total { get; set; }

    [JsonProperty("completed")]
    public int Completed { get; set; }

    [JsonProperty("libraries")]
    public List<LibraryScanStatusEntryDto> Libraries { get; set; } = [];
}

public class LibraryScanStatusEntryDto
{
    [JsonProperty("id")]
    public string Id { get; set; } = string.Empty;

    [JsonProperty("name")]
    public string? Name { get; set; }

    [JsonProperty("state")]
    public string State { get; set; } = string.Empty;
}
