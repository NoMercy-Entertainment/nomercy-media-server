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

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Information;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Setup.Server;
using Serilog.Events;

namespace NoMercy.Setup.Boot;

/// <summary>
/// A local listener that lives as long as the process, so a launcher sees every
/// boot step and log line before the main web host exists and across its rebuilds.
/// It answers on the management pipe's security and no TCP port at all.
/// </summary>
public sealed class BootChannel : IAsyncDisposable
{
    /// <summary>Frames a viewer that stops reading may hold before the oldest are dropped.</summary>
    internal const int FrameCapacity = 500;

    public static BootChannel? Current { get; private set; }

    private readonly WebApplication _app;
    private readonly BootProgress _progress;
    private readonly SignInPromptStore _prompts;
    private readonly BootLogRing _ring;
    private readonly object _setupLock = new();
    private SetupState? _setup;
    private CancellationTokenSource _setupWatch = new();

    private BootChannel(
        WebApplication app,
        BootProgress progress,
        SignInPromptStore prompts,
        BootLogRing ring
    )
    {
        _app = app;
        _progress = progress;
        _prompts = prompts;
        _ring = ring;
    }

    private event Action? SetupChanged;

    /// <summary>The pipe name on Windows, the socket path elsewhere.</summary>
    public static string DefaultEndpoint() =>
        OperatingSystem.IsWindows() switch
        {
            true => $"{Config.ManagementPipeName}-boot",
            false => $"{Config.ManagementSocketPath}-boot",
        };

    /// <summary>Opens the process-wide channel. Returns null, with one warning, when it cannot open.</summary>
    public static async Task<BootChannel?> StartProcessChannelAsync()
    {
        Current = await StartAsync(
            DefaultEndpoint(),
            BootProgress.Shared,
            SignInPromptStore.Shared,
            BootLogRing.Shared
        );
        return Current;
    }

    public static async Task<BootChannel?> StartAsync(
        string endpoint,
        BootProgress progress,
        SignInPromptStore prompts,
        BootLogRing ring
    )
    {
        WebApplication? app = null;
        try
        {
            if (!OperatingSystem.IsWindows() && IsSocketInUse(endpoint))
                throw new IOException($"The socket {endpoint} is already in use.");

            app = Build(endpoint);
            BootChannel channel = new(app, progress, prompts, ring);
            channel.MapRoutes();
            await app.StartAsync();
            return channel;
        }
        catch (Exception ex)
        {
            Logger.App(
                $"The boot channel could not open ({ex.GetType().Name}: {ex.Message}); the boot goes on without it",
                LogEventLevel.Warning
            );
            if (app is not null)
                await app.DisposeAsync();
            return null;
        }
    }

    /// <summary>Follows this setup state until the next one is attached.</summary>
    public void AttachSetupState(SetupState setup)
    {
        CancellationTokenSource watch;
        lock (_setupLock)
        {
            _setupWatch.Cancel();
            _setupWatch = watch = new();
            _setup = setup;
        }

        SetupChanged?.Invoke();
        _ = Task.Run(async () =>
        {
            try
            {
                while (!watch.IsCancellationRequested)
                {
                    await setup.WaitForChangeAsync(watch.Token);
                    SetupChanged?.Invoke();
                    await Task.Delay(TimeSpan.FromMilliseconds(50), watch.Token);
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    public async ValueTask DisposeAsync()
    {
        lock (_setupLock)
            _setupWatch.Cancel();

        if (ReferenceEquals(Current, this))
            Current = null;

        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    internal static Channel<string> CreateFrameQueue() =>
        Channel.CreateBounded<string>(
            new BoundedChannelOptions(FrameCapacity)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
            }
        );

    private static WebApplication Build(string endpoint)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        // Configuration must not add a TCP endpoint: only the pipe or socket below listens.
        builder.Configuration.Sources.Clear();
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            if (OperatingSystem.IsWindows())
                kestrel.ListenManagementPipe(endpoint);
            else
            {
                if (File.Exists(endpoint))
                    File.Delete(endpoint);
                kestrel.ListenManagementSocket(endpoint);
            }
        });

        if (OperatingSystem.IsWindows())
            builder.WebHost.UseNamedPipes(ConfigureManagementPipe);
        else
            builder.WebHost.UseOwnerOnlyManagementSocket(endpoint);

        return builder.Build();
    }

    [SupportedOSPlatform("windows")]
    private static void ConfigureManagementPipe(NamedPipeTransportOptions pipeOptions) =>
        ManagementPipeSecurity.ConfigureTransport(
            pipeOptions,
            new RegistryManagementUserSidSource(),
            new WindowsSidKindLookup(),
            message => Logger.App(message, LogEventLevel.Warning)
        );

    private static bool IsSocketInUse(string socketPath)
    {
        if (!File.Exists(socketPath))
            return false;

        try
        {
            using Socket probe = new(
                AddressFamily.Unix,
                SocketType.Stream,
                ProtocolType.Unspecified
            );
            probe.Connect(new UnixDomainSocketEndPoint(socketPath));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private void MapRoutes()
    {
        _app.Use(
            async (context, next) =>
            {
                if (context.Features.Get<LocalManagementTransportFeature>() is null)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                await next(context);
            }
        );

        _app.MapGet("/boot/status", () => Results.Content(Json(StatusBody()), "application/json"));
        _app.MapGet("/boot/events", WriteEvents);
        _app.MapPost("/boot/sign-in", SignIn);
    }

    private async Task<IResult> SignIn(CancellationToken requestAborted)
    {
        SignInPromptSnapshot current = _prompts.Current;
        bool needsFlow = current.State is SignInPromptState.None or SignInPromptState.Expired;
        if (needsFlow && _prompts.Starter is null)
            return Results.Content(
                Json(new { error = true, message = "Sign-in is not ready yet" }),
                "application/json",
                Encoding.UTF8,
                StatusCodes.Status503ServiceUnavailable
            );

        try
        {
            SignInPromptSnapshot prompt = await _prompts.EnsureOpenAsync(requestAborted);
            return Results.Content(Json(PromptBody(prompt)), "application/json");
        }
        catch (OperationCanceledException)
        {
            return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            Logger.App(
                $"Starting sign-in from the boot channel failed: {ex.GetType().Name}",
                LogEventLevel.Warning
            );
            return Results.Content(
                Json(new { error = true, message = "Could not start sign-in" }),
                "application/json",
                Encoding.UTF8,
                StatusCodes.Status500InternalServerError
            );
        }
    }

    private async Task WriteEvents(HttpContext context)
    {
        CancellationToken ct = context.RequestAborted;
        context.Response.ContentType = "text/event-stream";
        context.Response.Headers.CacheControl = "no-cache";
        await context.Response.StartAsync(ct);

        Channel<string> frames = CreateFrameQueue();
        void OnStep(BootStepSnapshot step) =>
            frames.Writer.TryWrite(Frame("step", null, StepBody(step)));
        void OnPrompt(SignInPromptSnapshot prompt) =>
            frames.Writer.TryWrite(Frame("prompt", null, PromptBody(prompt)));
        void OnSetup() => frames.Writer.TryWrite(Frame("setup", null, SetupBody()));

        _progress.Changed += OnStep;
        _prompts.Changed += OnPrompt;
        SetupChanged += OnSetup;
        using BootLogSubscription logs = _ring.Subscribe();
        try
        {
            await context.Response.WriteAsync(Frame("hello", null, StatusBody()), ct);
            foreach (BootLogLine line in logs.Backfill)
                await context.Response.WriteAsync(LogFrame(line), ct);
            await context.Response.Body.FlushAsync(ct);

            Task pump = PumpLogs(logs, frames, ct);
            await foreach (string frame in frames.Reader.ReadAllAsync(ct))
            {
                await context.Response.WriteAsync(frame, ct);
                await context.Response.Body.FlushAsync(ct);
            }

            await pump;
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally
        {
            _progress.Changed -= OnStep;
            _prompts.Changed -= OnPrompt;
            SetupChanged -= OnSetup;
            frames.Writer.TryComplete();
        }
    }

    private static async Task PumpLogs(
        BootLogSubscription logs,
        Channel<string> frames,
        CancellationToken ct
    )
    {
        try
        {
            await foreach (BootLogLine line in logs.Live.ReadAllAsync(ct))
                frames.Writer.TryWrite(LogFrame(line));
        }
        catch (OperationCanceledException) { }
    }

    private static string LogFrame(BootLogLine line) =>
        Frame(
            "log",
            line.Seq.ToString(),
            new
            {
                seq = line.Seq,
                time = line.Entry.Time,
                level = line.Entry.Level,
                type = line.Entry.Type,
                message = line.Entry.Message,
            }
        );

    private static string Frame(string name, string? id, object? body) =>
        $"event: {name}\n{(id switch { null => "", _ => $"id: {id}\n" })}data: {Json(body)}\n\n";

    private static string Json(object? body) => JsonConvert.SerializeObject(body, Formatting.None);

    private object StatusBody() =>
        new
        {
            process_id = Environment.ProcessId,
            version = Software.Version?.ToString(),
            steps = _progress.Steps.Select(StepBody).ToList(),
            setup = SetupBody(),
            sign_in = PromptBody(_prompts.Current),
            last_error = _progress.LastError,
        };

    /// <summary>The stages for /boot/status and /setup/boot: one builder, so they never drift.</summary>
    public static IReadOnlyList<BootStepBody> StepsBody(BootProgress progress) =>
        progress.Steps.Select(StepBody).ToList();

    private static BootStepBody StepBody(BootStepSnapshot step) =>
        new(
            SnakeCase(step.Step.ToString()),
            step.Label,
            BootStepWords.DoneLabel(step.Step),
            step.State.ToString().ToLowerInvariant(),
            step.StartedAt,
            step.FinishedAt,
            step.Detail
        );

    public sealed record BootStepBody(
        [property: JsonProperty("id")] string Id,
        [property: JsonProperty("label")] string Label,
        [property: JsonProperty("done_label")] string DoneLabel,
        [property: JsonProperty("state")] string State,
        [property: JsonProperty("started_at")] DateTimeOffset? StartedAt,
        [property: JsonProperty("finished_at")] DateTimeOffset? FinishedAt,
        [property: JsonProperty("detail")] string? Detail
    );

    private object? SetupBody()
    {
        SetupState? setup;
        lock (_setupLock)
            setup = _setup;

        return setup switch
        {
            null => null,
            _ => new
            {
                phase = setup.CurrentPhase.ToString(),
                label = setup.CurrentLabel,
                detail = setup.PhaseDetail,
                error = setup.ErrorMessage,
            },
        };
    }

    // ready: POST /boot/sign-in can start a flow (the setup host set the starter), or one is live.
    private object PromptBody(SignInPromptSnapshot prompt) =>
        new
        {
            ready = _prompts.Starter is not null
                || prompt.State is not (SignInPromptState.None or SignInPromptState.Expired),
            state = SnakeCase(prompt.State.ToString()),
            user_code = prompt.UserCode,
            verification_uri = prompt.VerificationUri,
            verification_uri_complete = prompt.VerificationUriComplete,
            expires_at = prompt.ExpiresAt,
        };

    private static string SnakeCase(string pascal)
    {
        StringBuilder builder = new();
        foreach (char c in pascal)
        {
            if (char.IsUpper(c) && builder.Length > 0)
                builder.Append('_');
            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
