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
public sealed class FrameController(
    IFrameFacts facts,
    IActionDescriptorCollectionProvider actions,
    IPageTexts texts
) : ControllerBase
{
    [HttpGet]
    public async Task<FrameAnswer> Get(CancellationToken ct)
    {
        ClientInfo client = HttpContext.RequestServices.GetRequiredService<ClientInfo>();
        FrameFacts read = await facts.ReadAsync(User.UserId(), client.Language, ct);

        return AppFrame
            .Build(read, PageRoutes(), client.Device.Screen)
            .WithWords(texts, client.Language);
    }

    private List<string> PageRoutes() =>
        [
            .. actions
                .ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
                .Select(action => action.ControllerTypeInfo.GetCustomAttribute<PageAttribute>())
                .OfType<PageAttribute>()
                .SelectMany(page => AppFrame.AppRoutesOf(page.Route)),
        ];
}
