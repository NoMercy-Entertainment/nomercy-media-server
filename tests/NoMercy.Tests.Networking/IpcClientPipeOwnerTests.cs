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

using System.IO.Pipes;
using System.Net;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Integration")]
[SupportedOSPlatform("windows")]
public sealed class IpcClientPipeOwnerTests
{
    private const string OtherUserSid = "S-1-5-21-1000000001-1000000002-1000000003-1201";
    private const string ServiceSid = "S-1-5-21-1000000001-1000000002-1000000003-1202";

    private sealed class NoOwnerUser : IManagementUserSidSource
    {
        public string? ReadManagementUserSid() => null;
    }

    private static string UniquePipeName() => $"nomercy-test-{Guid.NewGuid():N}";

    [SkippableFact]
    public async Task GetAsync_ManagementServerAsCurrentUser_Connects()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        string pipeName = UniquePipeName();
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseNamedPipes(options =>
            ManagementPipeSecurity.ConfigureTransport(
                options,
                new NoOwnerUser(),
                new WindowsSidKindLookup(),
                _ => { }
            )
        );
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.ListenNamedPipe(pipeName, listen => listen.Protocols = HttpProtocols.Http1)
        );
        await using WebApplication app = builder.Build();
        app.MapGet("/ping", () => "pong");
        await app.StartAsync();

        using IpcClient client = new(pipeName);
        using HttpResponseMessage response = await client.GetAsync("/ping");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("pong");
        await app.StopAsync();
    }

    [SkippableFact]
    public async Task GetAsync_PipeOwnerOutsideTheAllowedSet_IsRefusedBeforeAnyRequest()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        string pipeName = UniquePipeName();
        await using NamedPipeServerStream server = new(
            pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous
        );
        Task waiting = server.WaitForConnectionAsync();

        using IpcClient client = new(pipeName, isTrustedPipeOwner: _ => false);
        Func<Task> act = () => client.GetAsync("/ping");

        (
            await act.Should().ThrowAsync<HttpRequestException>()
        ).WithInnerException<UnauthorizedAccessException>();
        await waiting;
        byte[] buffer = new byte[1];
        int read = await server.ReadAsync(buffer);
        read.Should().Be(0);
    }

    [SkippableFact]
    public void IsTrustedPipeOwner_AnotherUser_IsRefused()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        bool trusted = ManagementPipeOwners.IsTrusted(
            new SecurityIdentifier(OtherUserSid),
            [new SecurityIdentifier(ServiceSid)]
        );

        trusted.Should().BeFalse();
    }

    [SkippableTheory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData(ServiceSid)]
    public void IsTrustedPipeOwner_SystemAdministratorsOrServiceAccount_IsTrusted(string owner)
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        bool trusted = ManagementPipeOwners.IsTrusted(
            new SecurityIdentifier(owner),
            [new SecurityIdentifier(ServiceSid)]
        );

        trusted.Should().BeTrue();
    }

    [SkippableFact]
    public void IsTrustedPipeOwner_CurrentUser_IsTrusted()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        bool trusted = ManagementPipeOwners.IsTrusted(WindowsIdentity.GetCurrent().User, []);

        trusted.Should().BeTrue();
    }

    [SkippableFact]
    public void IsTrustedPipeOwner_NoOwner_IsRefused()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        bool trusted = ManagementPipeOwners.IsTrusted(null, []);

        trusted.Should().BeFalse();
    }
}
