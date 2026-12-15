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

using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Rune;

namespace NoMercy.Pages.Frame;

/// <summary>GET /api/v1/frame: the frame and the routes for the user who asks.</summary>
[ApiController]
[Authorize]
[Route("api/v{version:apiVersion}/frame")]
public sealed class FrameController(IFrameFacts facts, IActionDescriptorCollectionProvider actions)
    : ControllerBase
{
    [HttpGet]
    public async Task<FrameAnswer> Get(CancellationToken ct)
    {
        FrameFacts read = await facts.ReadAsync(
            User.UserId(),
            LanguageOf(Request.Headers.AcceptLanguage),
            ct
        );
        Screen screen = HttpContext.RequestServices.GetRequiredService<ClientInfo>().Device.Screen;
        return AppFrame.Build(read, PageRoutes(), screen);
    }

    private List<string> PageRoutes() =>
        [
            .. actions
                .ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
                .Select(action => action.ControllerTypeInfo.GetCustomAttribute<PageAttribute>())
                .OfType<PageAttribute>()
                .SelectMany(page => AppFrame.AppRoutesOf(page.Route)),
        ];

    // "nl-NL,nl;q=0.9" -> "nl", the form a plugin names its word files.
    private static string LanguageOf(string? header)
    {
        string tag = (header ?? string.Empty)
            .Split(['-', '_', ',', ';'])[0]
            .Trim()
            .ToLowerInvariant();
        if (tag.Length == 0)
            return "en";

        return tag;
    }
}
