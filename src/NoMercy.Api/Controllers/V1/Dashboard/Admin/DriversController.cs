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
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Database.Models.Storage;
using NoMercy.Api.Services;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Storage;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

[ApiController]
[Tags("Dashboard Drivers")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/drivers", Order = 11)]
public class DriversController(IDriverWrites writes) : BaseController
{
    [HttpGet]
    [Authorize(Policy = MediaPermissionKeys.DriversRead)]
    public async Task<IActionResult> Index() =>
        Ok((await writes.List(HttpContext.RequestAborted)).Select(MapToDto).ToList());

    /// <summary>Driver type metadata (same data as /folders/drivers).</summary>
    [HttpGet]
    [Route("types")]
    [Authorize(Policy = MediaPermissionKeys.DriversRead)]
    public IActionResult GetTypes() => Ok(DriverTypeMetadata.All);

    [HttpGet]
    [Route("{id:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.DriversRead)]
    public async Task<IActionResult> Show(Ulid id) =>
        await writes.Find(id, HttpContext.RequestAborted) switch
        {
            { } driver => Ok(MapToDto(driver)),
            _ => NotFoundResponse("Driver not found"),
        };

    /// <summary>The stable id of the built-in system local driver.</summary>
    [HttpGet]
    [Route("system-local")]
    [Authorize(Policy = MediaPermissionKeys.DriversRead)]
    public IActionResult GetSystemLocalId() => Ok(new { id = Driver.SystemLocalDriverId.ToString() });

    [HttpPost]
    [Authorize(Policy = MediaPermissionKeys.DriversManage)]
    public async Task<IActionResult> Create([FromBody] CreateDriverRequestDto request)
    {
        WriteResult<DriverView> result = await writes.Create(
            new(request.Name, request.Type, request.Config, SecretOf(request.Credentials)),
            HttpContext.RequestAborted
        );

        return result.IsDone switch
        {
            true => StatusCode(StatusCodes.Status201Created, MapToDto(result.Data!)),
            false => RefusedResponse(result),
        };
    }

    /// <summary>Update a driver. Credentials omitted or blank leave the stored ones unchanged.</summary>
    [HttpPut]
    [Route("{id:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.DriversManage)]
    public async Task<IActionResult> Update(Ulid id, [FromBody] UpdateDriverRequestDto request)
    {
        WriteResult<DriverView> result = await writes.Update(
            id,
            new(request.Name, request.Type, request.Config, SecretOf(request.Credentials)),
            HttpContext.RequestAborted
        );

        return Answer(result);
    }

    /// <summary>Direct credential write: a stuck form or a script lands creds without the full Update payload.</summary>
    [HttpPut]
    [Route("{id:ulid}/credentials")]
    [Authorize(Policy = MediaPermissionKeys.DriversManage)]
    public async Task<IActionResult> UpdateCredentials(Ulid id, [FromBody] DriverCredentialsDto request) =>
        Answer(
            await writes.UpdateCredentials(
                id,
                new(request.AccessKey, request.SecretKey),
                HttpContext.RequestAborted
            )
        );

    /// <summary>Refuses with 409 if any folder references this driver or it is the system driver.</summary>
    [HttpDelete]
    [Route("{id:ulid}")]
    [Authorize(Policy = MediaPermissionKeys.DriversManage)]
    public async Task<IActionResult> Delete(Ulid id)
    {
        WriteResult<bool> result = await writes.Delete(id, HttpContext.RequestAborted);

        return result.IsDone switch
        {
            true => NoContent(),
            false => RefusedResponse(result),
        };
    }

    private IActionResult Answer(WriteResult<DriverView> result) =>
        result.IsDone switch
        {
            true => Ok(MapToDto(result.Data!)),
            false => RefusedResponse(result),
        };

    private static DriverSecret? SecretOf(DriverCredentialsDto? credentials) =>
        credentials switch
        {
            null => null,
            _ => new(credentials.AccessKey, credentials.SecretKey),
        };

    private static DriverDto MapToDto(DriverView driver) =>
        new()
        {
            Id = driver.Id.ToString(),
            Name = driver.Name,
            Type = driver.Type,
            Config = driver.Config,
            CredentialsConfigured = driver.CredentialsConfigured,
            IsSystem = driver.IsSystem,
            FolderCount = driver.FolderCount,
            CreatedAt = driver.CreatedAt,
            UpdatedAt = driver.UpdatedAt,
        };
}
