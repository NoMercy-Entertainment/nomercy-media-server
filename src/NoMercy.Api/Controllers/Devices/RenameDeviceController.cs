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
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Devices;

namespace NoMercy.Api.Controllers.Devices;

[ApiController]
[Authorize]
[ApiVersion(1.0)]
[ServiceFilter(typeof(NoMercy.Api.Filters.SessionRequestHttpLogFilter))]
[Route("api/v{version:apiVersion}/devices/{deviceId}/rename")]
public sealed class RenameDeviceController(
    DeviceQueries deviceQueries,
    DeviceEdits deviceEdits,
    IUserCache userCache,
    DeviceBusRegistry registry
) : BaseController
{
    // Same limit as the device name a device registers with.
    public const int MaxNameLength = 255;

    // The device's own user and the server owner may rename it.
    [HttpPost]
    public async Task<IActionResult> Rename(string deviceId, [FromBody] RenameDeviceRequest request)
    {
        User? user = userCache.GetUser(HttpContext.User.UserId());
        if (user is null)
            return UnauthenticatedResponse("Authentication required.");

        Device? device = await deviceQueries.GetByClientOrRowIdAsync(deviceId);
        if (device is null || !MayRename(user, device))
            return NotFoundResponse("Device not found.");

        string name = (request.Name ?? string.Empty).Trim();
        if (name.Length > MaxNameLength)
            return BadRequestResponse("The device name is too long.");

        await deviceEdits.RenameDeviceAsync(device.Id, CustomNameOf(name));

        if (device.OwnerUserId is { } ownerId)
            await registry.BroadcastChange(ownerId);

        return NoContent();
    }

    private static string? CustomNameOf(string name) =>
        name.Length switch
        {
            0 => null,
            _ => name,
        };

    private static bool MayRename(User user, Device device) =>
        user.Owner || device.OwnerUserId == user.Id;
}
