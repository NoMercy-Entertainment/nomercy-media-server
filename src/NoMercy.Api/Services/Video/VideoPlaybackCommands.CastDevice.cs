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

using Newtonsoft.Json.Linq;
using NoMercy.Api.Hubs;

namespace NoMercy.Api.Services.Video;

public sealed partial class VideoPlaybackCommands
{
    // A control press for a casting device (the web receiver): relayed to that one device of the
    // caller's own user. It changes no player state or saved preference on the server.
    public async Task<HubCommandResult> CastDeviceCommand(CastDeviceCommandRequest request)
    {
        HubCommandResult? refusal = RefuseCastDeviceCommand(request);
        if (refusal is not null)
            return refusal;

        int delivered = await _parts.ClientMessenger.SendToDevice(
            "CastDeviceCommand",
            VideoPlaybackService.HubName,
            _caller.UserId,
            request.DeviceId,
            new CastDeviceCommandRequest
            {
                DeviceId = request.DeviceId,
                Command = request.Command,
                Data = request.Data,
            }
        );

        return (delivered > 0) switch
        {
            true => HubCommandResult.Success(),
            false => HubCommandResult.NotFound("Device is not connected."),
        };
    }

    private HubCommandResult? RefuseCastDeviceCommand(CastDeviceCommandRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DeviceId))
            return HubCommandResult.Invalid("Device id is required.");
        if (!CastDeviceCommandRequest.Known.Contains(request.Command, StringComparer.Ordinal))
            return HubCommandResult.Invalid("Unknown cast device command.");
        if (!IsValidCastDeviceData(request.Command, request.Data))
            return HubCommandResult.Invalid("Cast device command data is out of range.");
        if (_users.GetUser(_caller.UserId) is null)
            return HubCommandResult.Forbidden("Caller is not available.");

        return null;
    }

    // The hub protocol delivers a loose value as a JValue; a direct call passes the plain value.
    private static bool IsValidCastDeviceData(string command, object? data)
    {
        object? value = data switch
        {
            JValue json => json.Value,
            _ => data,
        };

        return command switch
        {
            "seek" => value is int or long or float or double
                && Convert.ToDouble(value) is >= 0 and <= int.MaxValue / 1000,
            "audio" or "subtitle" => value is string { Length: <= 16 },
            "item" => value is int or long && Convert.ToInt64(value) is >= 0 and <= 100_000,
            _ => true,
        };
    }
}
