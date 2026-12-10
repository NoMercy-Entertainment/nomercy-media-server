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

using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Newtonsoft.Json.Linq;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Dto;
using NoMercy.Setup.Boot;
using NoMercy.Setup.Server;

namespace NoMercy.Tests.Setup.Boot;

// Runs alone: one test sets Kestrel__Endpoints__Http__Url for the whole process, so a web host another test
// starts at the same time binds a random 127.0.0.1 port, and the "no TCP port" checks then see that port.
[CollectionDefinition("Boot channel process environment", DisableParallelization = true)]
public sealed class BootChannelProcessEnvironmentCollection;

[Collection("Boot channel process environment")]
public class BootChannelTests : IAsyncLifetime
{
    private readonly BootProgress _progress = new();
    private readonly SignInPromptStore _prompts = new();
    private readonly BootLogRing _ring = new(100);
    private readonly string _endpoint = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) switch
    {
        true => $"nm-test-boot-{Guid.NewGuid():N}",
        false => Path.Combine(Path.GetTempPath(), $"nm-test-boot-{Guid.NewGuid():N}.sock"),
    };

    private BootChannel? _channel;
    private IpcClient? _client;

    public async Task InitializeAsync()
    {
        _channel = await BootChannel.StartAsync(_endpoint, _progress, _prompts, _ring);
        _client = new IpcClient(_endpoint);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_channel is not null)
            await _channel.DisposeAsync();
    }

    private static LogEntry Line(string message) =>
        new()
        {
            Type = "App",
            Message = message,
            Time = DateTime.UtcNow,
        };

    private async Task<JObject> GetStatus()
    {
        using HttpResponseMessage response = await _client!.GetAsync("/boot/status");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return JObject.Parse(await response.Content.ReadAsStringAsync());
    }

    private static async Task<List<(string Event, string? Id, string Data)>> ReadEvents(
        StreamReader reader,
        int count
    )
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(15));
        List<(string, string?, string)> events = [];
        string eventName = "message";
        string? id = null;
        string data = "";
        while (events.Count < count)
        {
            string line =
                await reader.ReadLineAsync(timeout.Token)
                ?? throw new EndOfStreamException("The event stream ended early.");
            if (line.Length == 0)
            {
                if (data.Length > 0)
                    events.Add((eventName, id, data));
                eventName = "message";
                id = null;
                data = "";
            }
            else if (line.StartsWith("event: "))
                eventName = line[7..];
            else if (line.StartsWith("id: "))
                id = line[4..];
            else if (line.StartsWith("data: "))
                data = line[6..];
        }
        return events;
    }

    [Fact]
    public async Task Status_BeforeAnyHostExists_ReportsProcessStepsAndNoSetup()
    {
        _progress.Begin(BootStep.UpdatingDatabase);

        JObject status = await GetStatus();

        status["process_id"]!.Value<int>().Should().Be(Environment.ProcessId);
        status["steps"]!.Count().Should().Be(13);
        status["steps"]!.Single(s => s["id"]!.Value<string>() == "updating_database")["state"]!
            .Value<string>()
            .Should()
            .Be("running");
        status["setup"]!.Type.Should().Be(JTokenType.Null);
        status["sign_in"]!["state"]!.Value<string>().Should().Be("none");
    }

    [Fact]
    public async Task Status_SignInIsReadyOnlyOnceTheSetupHostCanStartAFlow()
    {
        bool before = (await GetStatus())["sign_in"]!["ready"]!.Value<bool>();
        _prompts.Starter = _ => Task.CompletedTask;
        bool after = (await GetStatus())["sign_in"]!["ready"]!.Value<bool>();

        (before, after).Should().Be((false, true));
    }

    [Fact]
    public async Task Status_AfterASetupStateIsAttached_ReportsItsPhaseAndLabel()
    {
        SetupState setup = new();
        setup.DetermineInitialPhase(hasValidToken: false);
        _channel!.AttachSetupState(setup);

        JObject status = await GetStatus();

        status["setup"]!["phase"]!.Value<string>().Should().Be("Unauthenticated");
        status["setup"]!["label"]!.Value<string>().Should().Be("Waiting for you to sign in");
    }

    [Fact]
    public async Task Status_AnOpenSignInPrompt_ShowsTheCodeAndNoTokenFields()
    {
        _prompts.Publish(
            "ABCD-1234",
            "https://auth.example.invalid/device",
            "https://auth.example.invalid/device?user_code=ABCD-1234",
            600
        );

        JObject status = await GetStatus();

        status["sign_in"]!["state"]!.Value<string>().Should().Be("open");
        status["sign_in"]!["user_code"]!.Value<string>().Should().Be("ABCD-1234");
        status.ToString().Should().NotContain("token");
    }

    [Fact]
    public async Task Events_BackfillThenLive_DeliversEveryLineOnceInOrder()
    {
        _ring.Append(Line("one"));
        _ring.Append(Line("two"));

        using HttpResponseMessage response = await _client!.GetStreamAsync("/boot/events");
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());
        List<(string Event, string? Id, string Data)> opening = await ReadEvents(reader, 3);
        opening[0].Event.Should().Be("hello");
        List<(string Event, string? Id, string Data)> backfill = opening.Skip(1).ToList();
        _ring.Append(Line("three"));
        List<(string Event, string? Id, string Data)> live = await ReadEvents(reader, 1);

        backfill.Select(e => e.Event).Should().OnlyContain(e => e == "log");
        List<string?> ids = backfill.Concat(live).Select(e => e.Id).ToList();
        ids.Should().Equal("1", "2", "3");
        JObject.Parse(live[0].Data)["message"]!.Value<string>().Should().Be("three");
    }

    [Fact]
    public async Task Events_AStepChangeAfterConnecting_IsPushedAsAStepEvent()
    {
        using HttpResponseMessage response = await _client!.GetStreamAsync("/boot/events");
        using StreamReader reader = new(await response.Content.ReadAsStreamAsync());
        _ = await ReadEvents(reader, 1);

        _progress.Begin(BootStep.LoadingMetadata);
        List<(string Event, string? Id, string Data)> events = await ReadEvents(reader, 1);

        events[0].Event.Should().Be("step");
        JObject.Parse(events[0].Data)["id"]!.Value<string>().Should().Be("loading_metadata");
    }

    [Fact]
    public async Task SignIn_AStarterIsSet_ReturnsTheOpenedPrompt()
    {
        _prompts.Starter = _ =>
        {
            _prompts.Publish(
                "WXYZ-9876",
                "https://auth.example.invalid/device",
                "https://auth.example.invalid/device?user_code=WXYZ-9876",
                600
            );
            return Task.CompletedTask;
        };

        using HttpResponseMessage response = await _client!.PostAsync(
            "/boot/sign-in",
            new StringContent("")
        );

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JObject body = JObject.Parse(await response.Content.ReadAsStringAsync());
        body["state"]!.Value<string>().Should().Be("open");
        body["user_code"]!.Value<string>().Should().Be("WXYZ-9876");
    }

    [Fact]
    public async Task SignIn_NoStarterYet_AnswersNotReadyInsteadOfOpeningNothing()
    {
        using HttpResponseMessage response = await _client!.PostAsync(
            "/boot/sign-in",
            new StringContent("")
        );

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Start_OnTheSameEndpointTwice_FailsSoftWithoutThrowing()
    {
        BootChannel? second = await BootChannel.StartAsync(_endpoint, _progress, _prompts, _ring);

        second.Should().BeNull();
    }

    [Fact]
    public async Task Start_BindsNoTcpPort()
    {
        HashSet<string> before = TcpListeners();
        string endpoint = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) switch
        {
            true => $"nm-test-boot-{Guid.NewGuid():N}",
            false => Path.Combine(Path.GetTempPath(), $"nm-test-boot-{Guid.NewGuid():N}.sock"),
        };

        BootChannel? channel = await BootChannel.StartAsync(endpoint, _progress, _prompts, _ring);
        try
        {
            using IpcClient client = new(endpoint);
            using HttpResponseMessage response = await client.GetAsync("/boot/status");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            TcpListeners().Except(before).Should().BeEmpty();
        }
        finally
        {
            if (channel is not null)
                await channel.DisposeAsync();
        }
    }

    [Fact]
    public async Task Start_WithAKestrelEndpointInTheEnvironment_StillBindsNoTcpPort()
    {
        const string variable = "Kestrel__Endpoints__Http__Url";
        string? original = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "http://127.0.0.1:0");
        string endpoint = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) switch
        {
            true => $"nm-test-boot-{Guid.NewGuid():N}",
            false => Path.Combine(Path.GetTempPath(), $"nm-test-boot-{Guid.NewGuid():N}.sock"),
        };
        HashSet<string> before = TcpListeners();

        BootChannel? channel = await BootChannel.StartAsync(endpoint, _progress, _prompts, _ring);
        try
        {
            channel.Should().NotBeNull();
            TcpListeners().Except(before).Should().BeEmpty();
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, original);
            if (channel is not null)
                await channel.DisposeAsync();
        }
    }

    [Fact]
    public async Task Start_AfterTheHolderOfTheEndpointIsDisposed_Succeeds()
    {
        await _channel!.DisposeAsync();
        _channel = null;

        BootChannel? second = await BootChannel.StartAsync(_endpoint, _progress, _prompts, _ring);
        try
        {
            second.Should().NotBeNull();
        }
        finally
        {
            if (second is not null)
                await second.DisposeAsync();
        }
    }

    [Fact]
    public void FrameQueue_AReaderThatNeverReads_KeepsOnlyTheNewestFrames()
    {
        Channel<string> frames = BootChannel.CreateFrameQueue();

        for (int i = 0; i < BootChannel.FrameCapacity + 50; i++)
            frames.Writer.TryWrite($"frame {i}");

        List<string> queued = [];
        while (frames.Reader.TryRead(out string? frame))
            queued.Add(frame);
        queued.Should().HaveCount(BootChannel.FrameCapacity);
        queued[^1].Should().Be($"frame {BootChannel.FrameCapacity + 49}");
    }

    private static HashSet<string> TcpListeners() =>
        IPGlobalProperties
            .GetIPGlobalProperties()
            .GetActiveTcpListeners()
            .Select(e => e.ToString())
            .ToHashSet();
}
