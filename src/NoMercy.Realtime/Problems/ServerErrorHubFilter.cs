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

using Microsoft.AspNetCore.SignalR;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Problems;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Problems;

/// <summary>Answers a <see cref="ServerError"/> from a realtime handler as a refused reply that carries the catalogue problem.</summary>
public sealed class ServerErrorHubFilter : IHubFilter
{
    public async ValueTask<object?> InvokeMethodAsync(
        HubInvocationContext invocationContext,
        Func<HubInvocationContext, ValueTask<object?>> next
    )
    {
        try
        {
            return await next(invocationContext);
        }
        catch (ServerError error)
        {
            JObject reply = JObject.Parse(
                RuneJson.Write(RealtimeReply.Refused(new() { Status = error.Code.Status }))
            );
            reply["problem"] = ProblemAnswer.Body(
                error,
                null,
                invocationContext.Context.ConnectionId
            );

            return reply.ToString(Formatting.None);
        }
    }
}
