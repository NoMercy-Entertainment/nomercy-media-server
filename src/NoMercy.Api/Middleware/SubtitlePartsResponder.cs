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

using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Newtonsoft.Json;
using NoMercy.Api.Services.Subtitles;
using NoMercy.Storage;

namespace NoMercy.Api.Middleware;

/// <summary>
/// Answers <c>&lt;script&gt;/parts</c>: the header of an ASS or SSA file, or with
/// <c>from</c> the events of one time window.
/// </summary>
internal sealed class SubtitlePartsResponder(SubtitleIndexStore indexes)
{
    private const string Suffix = "/parts";

    public static bool TryReadSource(string relativePath, out string source)
    {
        source = relativePath.EndsWith(Suffix, StringComparison.Ordinal)
            ? relativePath[..^Suffix.Length]
            : string.Empty;
        return source.EndsWith(".ass", StringComparison.OrdinalIgnoreCase)
            || source.EndsWith(".ssa", StringComparison.OrdinalIgnoreCase);
    }

    /// <param name="storage">The file's storage; null when the file is not there.</param>
    public async Task RespondAsync(
        HttpContext context,
        IStorage? storage,
        Ulid folderId,
        string source
    )
    {
        context.Response.Headers.CacheControl = "no-store";
        long? from = null;
        if (context.Request.Query.TryGetValue("from", out StringValues asked))
        {
            if (
                !int.TryParse(
                    asked.ToString(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int milliseconds
                )
            )
            {
                await ProblemAsync(
                    context,
                    HttpStatusCode.BadRequest,
                    "bad-position",
                    "from must be a whole number of milliseconds, 0 or more."
                );
                return;
            }

            from = milliseconds;
        }

        if (storage is null)
        {
            await NotFoundAsync(context);
            return;
        }

        try
        {
            await AnswerAsync(context, storage, folderId, source, from);
        }
        catch (Exception exception)
            when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            await NotFoundAsync(context);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException)
        {
            await ProblemAsync(
                context,
                HttpStatusCode.BadGateway,
                "subtitle-storage",
                "The storage of this subtitle cannot be read now."
            );
        }
    }

    private async Task AnswerAsync(
        HttpContext context,
        IStorage storage,
        Ulid folderId,
        string source,
        long? from
    )
    {
        CancellationToken ct = context.RequestAborted;
        SubtitleIndex? index = await indexes.GetAsync(storage, $"{folderId}/{source}", source, ct);
        if (index is null)
        {
            await ProblemAsync(
                context,
                HttpStatusCode.UnprocessableEntity,
                "subtitle-unreadable",
                "The file has no events section."
            );
            return;
        }

        object part = from is { } position
            ? await ReadWindowAsync(storage, source, index, position, ct)
            : new SubtitleHeaderPart
            {
                Version = index.Version,
                Header = index.Header,
                DurationMs = index.DurationMs,
                Events = index.Events.Count,
                SkippedLines = index.SkippedLines,
                Bytes = index.Size,
            };
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonConvert.SerializeObject(part), ct);
    }

    private async Task<SubtitleWindowPart> ReadWindowAsync(
        IStorage storage,
        string source,
        SubtitleIndex index,
        long from,
        CancellationToken ct
    )
    {
        SubtitleWindow window = SubtitleWindow.Select(index.Events, from, indexes.Settings);
        Encoding encoding = Encoding.GetEncoding(index.CodePage);
        AssEventFormat format = new(index.Format);
        List<SubtitleWindowEvent> events = new(window.Events.Count);
        await using Stream stream = storage.OpenRead(source);
        foreach (SubtitleIndexEntry entry in window.Events)
        {
            byte[] bytes = new byte[entry.Length];
            stream.Seek(entry.Offset, SeekOrigin.Begin);
            await stream.ReadExactlyAsync(bytes, ct);
            string line = encoding.GetString(bytes).TrimStart();
            int colon = line.IndexOf(':');
            if (!format.TryRead(line[(colon + 1)..].TrimStart(), entry.Number, out AssEvent read))
                throw new IOException("The subtitle changed while it was read.");

            events.Add(new(entry.Number, entry.StartMs, entry.EndMs - entry.StartMs, read.Data));
        }

        return new()
        {
            Version = index.Version,
            FromMs = from,
            ToMs = window.ToMs,
            More = window.More,
            OverCap = window.OverCap,
            Events = events,
        };
    }

    private static Task NotFoundAsync(HttpContext context) =>
        ProblemAsync(
            context,
            HttpStatusCode.NotFound,
            "subtitle-not-found",
            "There is no ASS or SSA subtitle at this address."
        );

    // Not ProblemResponse: its bodies always carry authError, and these are not about sign-in.
    private static Task ProblemAsync(
        HttpContext context,
        HttpStatusCode status,
        string code,
        string detail
    )
    {
        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/problem+json";
        return context.Response.WriteAsync(
            JsonConvert.SerializeObject(
                new
                {
                    type = $"https://nomercy.tv/problems/{code}",
                    title = "Subtitle parts unavailable",
                    status = (int)status,
                    detail,
                    instance = context.Request.Path.Value,
                }
            ),
            Encoding.UTF8
        );
    }
}
