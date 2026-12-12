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
using Microsoft.Extensions.Logging;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.MediaProcessing.Files;
using NoMercy.NmSystem.Dto;

namespace NoMercy.Api.Controllers.V1.Dashboard.Filesystem;

[ApiController]
[Tags("Dashboard Filesystem")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.StorageBrowse)]
[Route("api/v{version:apiVersion}/dashboard/filesystem")]
public class FilesystemController(
    FilesystemRepository filesystem,
    ILogger<FilesystemController> logger
) : BaseController
{
    [HttpPost]
    [Route("ls")]
    public IActionResult List([FromBody] DirectoryListRequest request)
    {
        try
        {
            (string? parent, List<DirectoryTree> entries) = filesystem.List(
                request.Folder,
                request.WithEmpty
            );

            return Ok(
                new DirectoryTreeListing
                {
                    Status = "ok",
                    Path = string.IsNullOrEmpty(request.Folder) switch
                    {
                        true => null,
                        false => request.Folder,
                    },
                    Parent = parent,
                    Data = entries,
                }
            );
        }
        catch (DirectoryNotFoundException e)
        {
            return NotFoundResponse(e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            return UnauthorizedResponse(e.Message);
        }
        catch (IOException e)
        {
            return BadRequestResponse(e.Message);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Filesystem request failed");
            return InternalServerErrorResponse(
                "Something went wrong retrieving the directory tree"
            );
        }
    }

    [HttpPost]
    [Route("home")]
    public IActionResult Home([FromBody] DirectoryListRequest? request)
    {
        bool withEmpty = request?.WithEmpty ?? false;

        try
        {
            (string path, string? parent, List<DirectoryTree> entries) = filesystem.Home(withEmpty);

            return Ok(
                new DirectoryTreeListing
                {
                    Status = "ok",
                    Path = path,
                    Parent = parent,
                    Data = entries,
                }
            );
        }
        catch (Exception e)
        {
            logger.LogError(e, "Filesystem request failed");
            return InternalServerErrorResponse(
                "Something went wrong retrieving the home directory"
            );
        }
    }

    [HttpPost]
    [Route("roots")]
    public IActionResult Roots([FromBody] DirectoryListRequest? request)
    {
        bool withEmpty = request?.WithEmpty ?? false;

        try
        {
            List<DirectoryTree> entries = filesystem.Roots(withEmpty);

            return Ok(
                new DirectoryTreeListing
                {
                    Status = "ok",
                    Path = "roots",
                    Parent = null,
                    Data = entries,
                }
            );
        }
        catch (Exception e)
        {
            logger.LogError(e, "Filesystem request failed");
            return InternalServerErrorResponse("Something went wrong retrieving the drive list");
        }
    }

    [HttpPost]
    [Route("mkdir")]
    public IActionResult Mkdir([FromBody] MkdirRequest request)
    {
        try
        {
            string path = filesystem.Mkdir(request.Parent, request.Name);
            return Ok(new MkdirResponse { Status = "ok", Path = path });
        }
        catch (ArgumentException e)
        {
            return BadRequestResponse(e.Message);
        }
        catch (DirectoryNotFoundException e)
        {
            return NotFoundResponse(e.Message);
        }
        catch (UnauthorizedAccessException e)
        {
            return UnauthorizedResponse(e.Message);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Filesystem request failed");
            return InternalServerErrorResponse("Something went wrong creating the folder");
        }
    }
}
