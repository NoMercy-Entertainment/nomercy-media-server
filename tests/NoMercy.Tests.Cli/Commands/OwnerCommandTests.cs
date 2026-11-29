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

using System.CommandLine;
using Moq;
using NoMercy.Cli;
using NoMercy.Cli.Commands;
using NoMercy.Cli.Models;
using NoMercy.Tests.Cli.Support;
using Xunit;

namespace NoMercy.Tests.Cli.Commands;

[Trait("Category", "Unit")]
public sealed class OwnerCommandTests
{
    private static async Task<int> RunAsync(
        ICliClientFactory factory,
        string input,
        params string[] args
    )
    {
        Option<string?> pipeOption = new("--pipe", "-p");
        RootCommand root = new("test");
        root.Options.Add(pipeOption);
        root.Subcommands.Add(OwnerCommand.Create(pipeOption, factory));

        TextReader originalIn = Console.In;
        Console.SetIn(new StringReader(input));
        try
        {
            return await root.Parse(["owner", "reset", .. args]).InvokeAsync();
        }
        finally
        {
            Console.SetIn(originalIn);
        }
    }

    private static (Mock<ICliClient> Client, Mock<ICliClientFactory> Factory) Server()
    {
        Mock<ICliClient> client = new();
        client
            .Setup(c =>
                c.PostAsync<OwnerResetResponse>(
                    ApiRoutes.OwnerReset,
                    null,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new OwnerResetResponse
                {
                    Status = "ok",
                    ExpiresAt = new DateTime(2030, 1, 1, 12, 10, 0, DateTimeKind.Utc),
                }
            );

        Mock<ICliClientFactory> factory = new();
        factory.Setup(f => f.Create(It.IsAny<string?>())).Returns(client.Object);
        return (client, factory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no\n")]
    [InlineData("y\n")]
    public async Task OwnerReset_WithoutConfirmation_SendsNothing(string input)
    {
        (Mock<ICliClient> client, Mock<ICliClientFactory> factory) = Server();

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(factory.Object, input);

        exitCode.Should().NotBe((int)ExitCode.Success);
        console.Out.Should().Contain("Nothing changed");
        factory.Verify(f => f.Create(It.IsAny<string?>()), Times.Never);
        client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task OwnerReset_Prompt_SaysWhatWillHappen()
    {
        (_, Mock<ICliClientFactory> factory) = Server();

        using ConsoleCapture console = new();
        await RunAsync(factory.Object, "no\n");

        console.Out.Should().Contain("only owner");
        console.Out.Should().Contain("10 minutes");
    }

    [Fact]
    public async Task OwnerReset_Confirmed_OpensTheResetAndSaysUntilWhen()
    {
        (Mock<ICliClient> client, Mock<ICliClientFactory> factory) = Server();

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(factory.Object, "yes\n");

        exitCode.Should().Be((int)ExitCode.Success);
        client.Verify(
            c =>
                c.PostAsync<OwnerResetResponse>(
                    ApiRoutes.OwnerReset,
                    null,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        console.Out.Should().Contain("2030-01-01 12:10:00 UTC");
    }

    [Fact]
    public async Task OwnerReset_YesOption_OpensTheResetWithoutAsking()
    {
        (Mock<ICliClient> client, Mock<ICliClientFactory> factory) = Server();

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(factory.Object, "", "--yes");

        exitCode.Should().Be((int)ExitCode.Success);
        client.Verify(
            c =>
                c.PostAsync<OwnerResetResponse>(
                    ApiRoutes.OwnerReset,
                    null,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task OwnerReset_ServerRefuses_ReturnsServerError()
    {
        Mock<ICliClient> client = new();
        Mock<ICliClientFactory> factory = new();
        factory.Setup(f => f.Create(It.IsAny<string?>())).Returns(client.Object);

        using ConsoleCapture console = new();
        int exitCode = await RunAsync(factory.Object, "yes\n");

        exitCode.Should().Be((int)ExitCode.ServerError);
        console.Out.Should().NotContain("Sign in now");
    }
}
