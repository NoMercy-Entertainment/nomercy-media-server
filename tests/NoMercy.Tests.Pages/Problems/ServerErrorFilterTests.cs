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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Newtonsoft.Json.Linq;
using NoMercy.Pages.Problems;
using NoMercy.Problems;
using Xunit;

namespace NoMercy.Tests.Pages.Problems;

[Trait("Category", "Unit")]
public sealed class ServerErrorFilterTests
{
    private static ExceptionContext Failed(Exception exception)
    {
        DefaultHttpContext http = new() { TraceIdentifier = "trace-7" };
        http.Request.Path = "/pages/library/1";
        ActionContext action = new(http, new RouteData(), new ActionDescriptor());
        return new(action, []) { Exception = exception };
    }

    [Fact]
    public void A_server_error_from_a_page_becomes_the_problem_of_its_catalogue_code()
    {
        ExceptionContext context = Failed(
            new ServerError(ProblemCatalogue.Content.NotFound, "No library 1")
        );

        new ServerErrorFilter().OnException(context);

        context.ExceptionHandled.Should().BeTrue();
        ContentResult result = context.Result.Should().BeOfType<ContentResult>().Subject;
        result.StatusCode.Should().Be(404);
        result.ContentType.Should().Be("application/problem+json");
        JObject body = JObject.Parse(result.Content!);
        body.Value<string>("code").Should().Be("server:content/not-found");
        body.Value<string>("detail").Should().Be("No library 1");
        body.Value<string>("instance").Should().Be("/pages/library/1");
        body.Value<string>("traceId").Should().Be("trace-7");
    }

    [Fact]
    public void Any_other_exception_is_left_to_the_host()
    {
        ExceptionContext context = Failed(new InvalidOperationException("boom"));

        new ServerErrorFilter().OnException(context);

        context.ExceptionHandled.Should().BeFalse();
        context.Result.Should().BeNull();
    }
}
