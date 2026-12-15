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
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Libraries;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

[ApiController]
[Tags("Dashboard Configuration")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/configuration", Order = 10)]
public class ConfigurationController(
    IConfigurationWrites writes,
    ILanguageRepository languageRepository
) : BaseController
{
    [HttpGet]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> Index() =>
        Ok(new ConfigDto { Data = ToData(await writes.Read(HttpContext.RequestAborted)) });

    [HttpPost]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public IActionResult Store()
    {
        return NotImplementedResponse(
            "Creating configuration is not supported. Use PATCH to change existing keys."
        );
    }

    [HttpPatch]
    [Authorize(Policy = MediaPermissionKeys.ServerConfigure)]
    public async Task<IActionResult> Update([FromBody] ConfigDtoData request)
    {
        WriteResult<bool> result = await writes.Save(
            User.UserId(),
            ToSettings(request),
            HttpContext.RequestAborted
        );

        return result.IsDone switch
        {
            true => Ok(
                new StatusResponseDto<string>
                {
                    Message = result.Message,
                    Status = "success",
                    Args = [],
                }
            ),
            false => RefusedResponse(result),
        };
    }

    private static ServerSettings ToSettings(ConfigDtoData data) =>
        new()
        {
            Name = data.ServerName,
            InternalPort = data.InternalServerPort,
            ExternalPort = data.ExternalServerPort,
            LibraryWorkers = data.LibraryWorkers,
            ImportWorkers = data.ImportWorkers,
            ExtrasWorkers = data.ExtrasWorkers,
            EncoderWorkers = data.EncoderWorkers,
            CronWorkers = data.CronWorkers,
            ImageWorkers = data.ImageWorkers,
            FileWorkers = data.FileWorkers,
            MusicWorkers = data.MusicWorkers,
            Swagger = data.Swagger,
            AllowAdultContent = data.AllowAdultContent,
            UseSynthesizedDns = data.UseSynthesizedDns,
            UpdateChannel = data.UpdateChannel,
        };

    private static ConfigDtoData ToData(ServerSettings settings) =>
        new()
        {
            ServerName = settings.Name,
            InternalServerPort = settings.InternalPort ?? 0,
            ExternalServerPort = settings.ExternalPort ?? 0,
            LibraryWorkers = settings.LibraryWorkers,
            ImportWorkers = settings.ImportWorkers,
            ExtrasWorkers = settings.ExtrasWorkers,
            EncoderWorkers = settings.EncoderWorkers,
            CronWorkers = settings.CronWorkers,
            ImageWorkers = settings.ImageWorkers,
            FileWorkers = settings.FileWorkers,
            MusicWorkers = settings.MusicWorkers,
            Swagger = settings.Swagger,
            AllowAdultContent = settings.AllowAdultContent,
            UseSynthesizedDns = settings.UseSynthesizedDns,
            UpdateChannel = settings.UpdateChannel,
        };

    [HttpGet]
    [Route("languages")]
    [ResponseCache(Duration = 3600)]
    [Authorize(Policy = MediaPermissionKeys.ReferenceRead)]
    public async Task<IActionResult> Languages()
    {
        List<Language> languages = await languageRepository.GetLanguagesAsync();

        return Ok(
            languages
                .Select(language => new LanguageDto
                {
                    Id = language.Id,
                    Iso6391 = language.Iso6391,
                    EnglishName = language.EnglishName,
                    Name = language.Name,
                })
                .ToList()
        );
    }

    [HttpGet]
    [Route("countries")]
    [ResponseCache(Duration = 3600)]
    [Authorize(Policy = MediaPermissionKeys.ReferenceRead)]
    public async Task<IActionResult> Countries()
    {
        List<Country> countries = await languageRepository.GetCountriesAsync();

        return Ok(
            countries
                .Select(country => new CountryDto
                {
                    Name = country.EnglishName,
                    Code = country.Iso31661,
                })
                .ToList()
        );
    }
}
