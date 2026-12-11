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

using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media.Imaging;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Launcher.ViewModels;

/// <summary>The sign-in panel: shows the server's device code and link, and ends in "Signed in".</summary>
public sealed class SignInViewModel(
    BootSignInClient client,
    Action<string> openUrl,
    TimeSpan? retryDelay = null
) : INotifyPropertyChanged
{
    private const string DidNotAnswer = "The server did not answer. Trying again…";

    /// <summary>How often the boot status is read when no sign-in code is on screen.</summary>
    public static readonly TimeSpan IdlePollInterval = TimeSpan.FromSeconds(2);

    /// <summary>How often it is read while a code is open, so the QR leaves soon after the sign-in.</summary>
    public static readonly TimeSpan OpenCodePollInterval = TimeSpan.FromMilliseconds(500);

    private SignInPrompt _prompt = new();
    private bool _busy;
    private string _signInError = string.Empty;
    private CancellationTokenSource? _pollCts;
    private bool _dismissed;
    private bool _channelLost;
    private bool _autoStarted;
    private CancellationTokenSource? _autoStart;
    private string? _qrUrl;
    private Bitmap? _qr;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsVisible { get; private set; }

    public bool ShowCode => _prompt.IsOpen;

    public bool ShowStartButton => IsVisible && _prompt.NeedsSignIn;

    public bool IsSignedIn => _prompt.State == "signed_in";

    /// <summary>The stage list says the rest once signed in, so no bare "Signed in" line.</summary>
    public bool ShowMessage => !IsSignedIn;

    public bool HasFailure => Steps.Any(s => s.IsFailed);

    /// <summary>Right column: the sign-in, or else the current step.</summary>
    public bool ShowProgress => !ShowSignInButton;

    public bool ShowSignInMessage => !_prompt.IsOpen;

    public string ProgressTitle =>
        (
            Steps.FirstOrDefault(s => s.IsFailed)
            ?? Steps.FirstOrDefault(s => s.IsRunning)
            ?? Steps.FirstOrDefault(s => !s.IsDone)
            ?? Steps.LastOrDefault()
        )?.Label
        ?? Message;

    public string ProgressError => Steps.FirstOrDefault(s => s.IsFailed)?.Error ?? string.Empty;

    /// <summary>One action at a time: Retry replaces Sign in while a stage has failed.</summary>
    public bool ShowSignInButton =>
        IsVisible && (_prompt.NeedsSignIn || _prompt.IsOpen) && !HasFailure;

    /// <summary>Open until the boot is over; a start on a stored sign-in never reports "signed_in".</summary>
    public bool ShowDialog => IsVisible && !_dismissed && !IsBootOver;

    private bool IsBootOver =>
        Steps.Count switch
        {
            0 => IsSignedIn,
            _ => Steps.All(s => s.IsDone),
        };

    public string? QrUrl =>
        _prompt.IsOpen switch
        {
            true => _prompt.VerificationUriComplete ?? _prompt.VerificationUri,
            false => null,
        };

    public Bitmap? QrCode
    {
        get
        {
            if (QrUrl is not { } url)
                return null;

            if (_qrUrl != url)
            {
                using MemoryStream png = new(QrPng.Create(url));
                _qr = new Bitmap(png);
                _qrUrl = url;
            }

            return _qr;
        }
    }

    public void Dismiss()
    {
        _dismissed = true;
        Notify();
    }

    public void Reopen()
    {
        _dismissed = false;
        Notify();
    }

    /// <summary>The server can take a sign-in now, or one is already live.</summary>
    public bool CanSignIn => _prompt.IsOpen || _prompt.Ready;

    public bool IsBusy => _busy;

    public bool SignInButtonEnabled => CanSignIn && (!_busy || _prompt.IsOpen);

    public string SignInButtonText =>
        true switch
        {
            _ when _prompt.IsOpen => LauncherText.OpenInBrowser(),
            _ when _busy => "Signing in…",
            _ when !CanSignIn => "Preparing sign-in…",
            _ => "Sign in with NoMercy",
        };

    public string SignInError => _signInError;

    public bool ShowSignInError => _signInError.Length > 0;

    /// <summary>The sign-in column shows once the server reaches its sign-in step (or has no stage list).</summary>
    public bool ShowSignInColumn =>
        ShowSignInButton
        && (
            Steps.Count == 0
            || _prompt.IsOpen
            || Steps.Any(s => s.Id == "waiting_for_sign_in" && s.IsRunning)
        );

    /// <summary>The dialog is one column of stages; a second column opens for sign-in or a failed stage.</summary>
    public bool ShowRightColumn => HasFailure || ShowSignInColumn;

    public int ColumnCount =>
        ShowRightColumn switch
        {
            true => 2,
            false => 1,
        };

    /// <summary>Alone, the stage list spans the whole card.</summary>
    public int StepsColumnSpan =>
        ShowRightColumn switch
        {
            true => 1,
            false => 3,
        };

    /// <summary>The one sign-in button: opens the browser once a code is live, else asks for one.</summary>
    public async Task SignInAsync(CancellationToken ct = default)
    {
        if (_prompt.IsOpen)
            OpenBrowser();
        else if (CanSignIn && !_busy)
            await StartAsync(ct);
    }

    public string UserCode => _prompt.UserCode ?? string.Empty;

    public string Link => _prompt.VerificationUri ?? string.Empty;

    public string Message =>
        _prompt.State switch
        {
            "signed_in" => "Signed in",
            "open" => "Enter this code to sign in.",
            "expired" => "The code expired. Get a new one.",
            _ => "Sign in to start using this server.",
        };

    public static SignInViewModel Create(Action<string>? openUrl = null) =>
        new(new(new(BootSignInClient.DefaultEndpoint())), openUrl ?? OpenInBrowser);

    public IReadOnlyList<BootStepItem> Steps { get; private set; } = [];

    public bool HasSteps => Steps.Count > 0;

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        BootStatus? status = await TryAsync(() => client.GetStatusAsync(ct));
        if (status is null)
        {
            // The HTTPS swap restarts the host and its boot channel; keep the last stages until it answers.
            if (IsBootPending)
            {
                _channelLost = true;
                // A code on screen belongs to a channel that is gone: the sign-in ended or the host restarts.
                if (_prompt.IsOpen)
                    Set(new() { State = "none", Ready = false }, visible: true);
                return;
            }

            Steps = [];
            Set(new(), visible: false);
            return;
        }

        _channelLost = false;
        ApplyStatus(status);
    }

    private bool IsBootPending => IsVisible && Steps.Any(s => !s.IsDone && !s.IsFailed);

    /// <summary>The server reports running while its boot channel is gone: the boot finished.</summary>
    public void ServerRunning()
    {
        if (!_channelLost || !IsBootPending)
            return;

        Steps = [.. Steps.Select(s => s.AsDone())];
        _channelLost = false;
        Notify();
    }

    public void ApplyStatus(BootStatus status)
    {
        Steps = [.. status.Steps.Select(s => new BootStepItem(s, status.LastError))];
        Apply(status.SignIn);

        if (_prompt.State != "none")
        {
            _autoStarted = false;
            if (_autoStart is { } running)
            {
                running.Cancel();
                _autoStart = null;
                _busy = false;
                Notify();
            }
        }
        else if (!_autoStarted && !_busy && _prompt.Ready && ShowSignInColumn)
        {
            _autoStarted = true;
            _autoStart = new();
            _ = StartAsync(_autoStart.Token);
        }
    }

    /// <summary>Busy at once; a call the server does not answer is shown and tried again until it does.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        _busy = true;
        Notify();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                SignInPrompt? prompt = await TryAsync(() => client.StartAsync(ct));
                if (prompt is not null)
                {
                    _signInError = string.Empty;
                    Apply(prompt);
                    return;
                }

                LauncherLog.Info(
                    "Starting sign-in failed: the server did not answer; trying again"
                );
                _signInError = DidNotAnswer;
                Notify();
                await Task.Delay(retryDelay ?? TimeSpan.FromSeconds(2), ct);
                if (_prompt.IsOpen || IsSignedIn)
                {
                    _signInError = string.Empty;
                    return;
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _busy = false;
            Notify();
        }
    }

    public void Apply(SignInPrompt prompt) => Set(prompt, visible: true);

    public void OpenBrowser()
    {
        string? url = _prompt.VerificationUriComplete ?? _prompt.VerificationUri;
        if (!string.IsNullOrEmpty(url))
            openUrl(url);
    }

    public TimeSpan PollInterval =>
        _prompt.IsOpen switch
        {
            true => OpenCodePollInterval,
            false => IdlePollInterval,
        };

    public void StartPolling()
    {
        StopPolling();
        _pollCts = new();
        CancellationToken token = _pollCts.Token;

        _ = Task.Run(
            async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    await RefreshAsync(token);
                    await Task.Delay(PollInterval, token);
                }
            },
            token
        );
    }

    public void StopPolling()
    {
        _pollCts?.Cancel();
        _pollCts?.Dispose();
        _pollCts = null;
    }

    private void Set(SignInPrompt prompt, bool visible)
    {
        _prompt = prompt;
        IsVisible = visible;
        if (!visible)
            _dismissed = false;
        Notify();
    }

    private void Notify()
    {
        foreach (string name in Properties)
            OnPropertyChanged(name);
    }

    private static readonly string[] Properties =
    [
        nameof(IsVisible),
        nameof(ShowCode),
        nameof(ShowStartButton),
        nameof(ShowSignInButton),
        nameof(ShowDialog),
        nameof(IsSignedIn),
        nameof(ShowMessage),
        nameof(HasFailure),
        nameof(ShowProgress),
        nameof(ShowSignInMessage),
        nameof(ProgressTitle),
        nameof(ProgressError),
        nameof(QrUrl),
        nameof(QrCode),
        nameof(UserCode),
        nameof(Link),
        nameof(Message),
        nameof(Steps),
        nameof(HasSteps),
        nameof(CanSignIn),
        nameof(IsBusy),
        nameof(SignInButtonEnabled),
        nameof(SignInButtonText),
        nameof(SignInError),
        nameof(ShowSignInError),
        nameof(ShowSignInColumn),
        nameof(ShowRightColumn),
        nameof(ColumnCount),
        nameof(StepsColumnSpan),
    ];

    private static async Task<T?> TryAsync<T>(Func<Task<T?>> call)
        where T : class
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LauncherLog.Info($"Boot sign-in call failed: {ex.Message}");
            return null;
        }
    }

    private static void OpenInBrowser(string url)
    {
        if (
            !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || uri.Scheme is not ("https" or "http")
        )
            return;

        BrowserLauncher.Open(uri.AbsoluteUri);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new(name));
}

/// <summary>One boot stage as the window lists it.</summary>
public sealed class BootStepItem(BootStepInfo step, string? lastError)
{
    public string Label =>
        (IsDone && !string.IsNullOrEmpty(step.DoneLabel)) switch
        {
            true => step.DoneLabel,
            false => step.Label,
        };

    public string Id => step.Id;

    public bool IsFailed => step.State == "failed";

    public bool IsRunning => step.State == "running";

    public bool IsDone => step.State == "done";

    public bool IsWaiting => !IsDone && !IsRunning && !IsFailed;

    public string StateText =>
        step.State switch
        {
            "running" => "Running",
            "done" => "Done",
            "failed" => "Failed",
            _ => "Waiting",
        };

    public string Error =>
        IsFailed switch
        {
            true => step.Detail ?? lastError ?? string.Empty,
            false => string.Empty,
        };

    public BootStepItem AsDone() =>
        new(
            new BootStepInfo
            {
                Id = step.Id,
                Label = step.Label,
                DoneLabel = step.DoneLabel,
                State = "done",
            },
            null
        );
}
