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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.Controllers.V1.Streaming.Dtos;
using NoMercy.Api.Services;
using NoMercy.Authorization;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Api.Controllers.V1.Streaming;

[ApiController]
[Tags("Streaming")]
[ApiVersion(1.0)]
[Authorize(Policy = "MediaAccess")]
[Route("api/v{version:apiVersion}/streaming/live")]
public class LiveTranscodeController(ILiveTranscodeService service) : BaseController
{
    [HttpGet("sessions")]
    public IActionResult ListSessions()
    {
        Guid userId = User.UserId();
        bool isOwner = AuthPolicy.IsOwner(User);
        bool isModerator = AuthPolicy.IsModerator(User);
        IReadOnlyList<LiveSessionDto> sessions = service.ListSessions(
            userId,
            includeAll: isOwner || isModerator
        );
        if (isModerator && !isOwner)
            return Ok(
                sessions.Where(session => CallerOwnsSession(userId, session.SessionId)).ToList()
            );

        return Ok(sessions);
    }

    [HttpPost("sessions")]
    public async Task<IActionResult> StartSession(
        [FromBody] StartLiveSessionRequest request,
        [FromQuery] string? deviceId = null,
        CancellationToken ct = default
    )
    {
        return MapResult(await service.StartSessionAsync(User.UserId(), request, deviceId, ct));
    }

    [HttpGet("sessions/{sessionId}/master.m3u8")]
    public IActionResult GetMasterPlaylist(string sessionId)
    {
        LiveResult result = service.GetMasterPlaylist(User.UserId(), sessionId);
        if (result.Kind != LiveResultKind.Ok)
            return MapResult(result);

        return Content((string)result.Payload!, "application/vnd.apple.mpegurl");
    }

    [HttpGet("sessions/{sessionId}/playlist.m3u8")]
    public IActionResult GetPlaylist(string sessionId)
    {
        LiveResult result = service.GetPlaylist(User.UserId(), sessionId);
        if (result.Kind != LiveResultKind.Ok)
            return MapResult(result);

        return Content((string)result.Payload!, "application/vnd.apple.mpegurl");
    }

    [HttpGet("sessions/{sessionId}/segment/{epoch}/{index:int}.ts")]
    [HttpGet("sessions/{sessionId}/segment/{epoch}/{index:int}.m4s")]
    public async Task<IActionResult> GetSegment(
        string sessionId,
        string epoch,
        int index,
        CancellationToken ct = default
    )
    {
        LiveResult result = await service.GetSegmentAsync(
            User.UserId(),
            sessionId,
            epoch,
            index,
            ct
        );
        return MapPiece(result);
    }

    // The player asks again after a quality change: the epoch in the address is another one then.
    [HttpGet("sessions/{sessionId}/segment/{epoch}/init.mp4")]
    public async Task<IActionResult> GetInitPiece(
        string sessionId,
        string epoch,
        CancellationToken ct = default
    ) => MapPiece(await service.GetInitPieceAsync(User.UserId(), sessionId, ct));

    private IActionResult MapPiece(LiveResult result)
    {
        if (result is not { Payload: Stream piece, MediaType: { } mediaType })
            return MapResult(result);

        Response.Headers["Accept-Ranges"] = "bytes";
        return File(piece, mediaType, enableRangeProcessing: true);
    }

    [HttpPost("sessions/{sessionId}/position")]
    public IActionResult ReportPosition(string sessionId, [FromBody] ReportPositionRequest request)
    {
        IActionResult? denied = AuthorizeControl(sessionId, out Guid userId);
        return denied ?? MapResult(service.ReportPosition(userId, sessionId, request));
    }

    /// <summary>
    /// REST fallback for clients that don't use the SignalR
    /// <c>LiveTranscodeHub.ReportBufferHealth</c> method to report their
    /// download-buffer depth and observed downlink.
    /// </summary>
    [HttpPost("sessions/{sessionId}/buffer-health")]
    public IActionResult ReportBufferHealth(
        string sessionId,
        [FromBody] ReportBufferHealthRequest request
    )
    {
        IActionResult? denied = AuthorizeControl(sessionId, out Guid userId);
        return denied ?? MapResult(service.ReportBufferHealth(userId, sessionId, request));
    }

    [HttpPost("sessions/{sessionId}/quality")]
    public async Task<IActionResult> ChangeQuality(
        string sessionId,
        [FromBody] ChangeQualityRequest request,
        CancellationToken ct = default
    )
    {
        IActionResult? denied = AuthorizeControl(sessionId, out Guid userId);
        return denied
            ?? MapResult(await service.ChangeQualityAsync(userId, sessionId, request, ct));
    }

    [HttpPost("sessions/{sessionId}/seek")]
    public async Task<IActionResult> Seek(
        string sessionId,
        [FromBody] SeekRequest request,
        CancellationToken ct = default
    )
    {
        IActionResult? denied = AuthorizeControl(sessionId, out Guid userId);
        return denied ?? MapResult(await service.SeekAsync(userId, sessionId, request, ct));
    }

    [HttpDelete("sessions/{sessionId}")]
    public async Task<IActionResult> EndSession(string sessionId)
    {
        IActionResult? denied = AuthorizeControl(sessionId, out Guid userId);
        if (denied is not null)
            return denied;

        LiveResult result = await service.EndSessionAsync(
            userId,
            sessionId,
            HttpContext.RequestAborted
        );
        if (result.Kind != LiveResultKind.Ok)
            return MapResult(result);

        return NoContent();
    }

    private ISessionManager SessionManager =>
        HttpContext.RequestServices.GetRequiredService<ISessionManager>();

    private bool CallerOwnsSession(Guid userId, string sessionId) =>
        string.Equals(
            SessionManager.GetOwnerUserId(sessionId),
            userId.ToString(),
            StringComparison.OrdinalIgnoreCase
        );

    private IActionResult? AuthorizeControl(string sessionId, out Guid serviceUserId)
    {
        serviceUserId = User.UserId();
        string? sessionOwner = SessionManager.GetOwnerUserId(sessionId);
        if (!Guid.TryParse(sessionOwner, out Guid ownerId) || ownerId == serviceUserId)
            return null;

        if (AuthPolicy.IsOwner(User))
        {
            serviceUserId = ownerId;
            return null;
        }

        return AuthPolicy.IsModerator(User)
            ? UnauthorizedResponse("Session does not belong to the caller.")
            : null;
    }

    private IActionResult MapResult(LiveResult result) =>
        result.Kind switch
        {
            LiveResultKind.Ok => Ok(result.Payload),
            LiveResultKind.BadRequest => BadRequestResponse(result.Message!),
            LiveResultKind.NotFound => NotFoundResponse(result.Message!),
            LiveResultKind.Gone => GoneResponse(result.Message!),
            LiveResultKind.ServiceUnavailable => ServiceUnavailableResponse(result.Message!),
            LiveResultKind.InternalError => InternalServerErrorResponse(result.Message!),
            LiveResultKind.EncoderError => StatusCode(
                result.EncoderStatusCode,
                result.EncoderShape
            ),
            LiveResultKind.ChoiceRefused => ChoiceRefusedResponse(result),
            _ => InternalServerErrorResponse("Unexpected result"),
        };

    private IActionResult ChoiceRefusedResponse(LiveResult result)
    {
        IActionResult response = result.RefusalCode switch
        {
            HandshakeCodes.OfferStale => ConflictResponse("The file changed. Choose again."),
            HandshakeCodes.ServerBusy => ServiceUnavailableResponse(
                "The server is busy with other viewers."
            ),
            _ => ServiceUnavailableResponse("This server cannot make another version."),
        };
        if (response is ObjectResult { Value: ProblemDetails problem })
        {
            problem.Extensions["code"] = result.RefusalCode;
            problem.Extensions["offer"] = result.Offer;
        }
        return response;
    }
}
