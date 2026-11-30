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
using System.Diagnostics;
using System.Runtime.CompilerServices;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;

namespace NoMercy.Launcher.ViewModels;

/// <summary>The sign-in panel: shows the server's device code and link, and ends in "Signed in".</summary>
public sealed class SignInViewModel(BootSignInClient client, Action<string> openUrl)
    : INotifyPropertyChanged
{
    private SignInPrompt _prompt = new();
    private CancellationTokenSource? _pollCts;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsVisible { get; private set; }

    public bool ShowCode => _prompt.IsOpen;

    public bool ShowStartButton => IsVisible && _prompt.NeedsSignIn;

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

    public static SignInViewModel Create() =>
        new(new(new(BootSignInClient.DefaultEndpoint())), OpenInBrowser);

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        SignInPrompt? prompt = await TryAsync(() => client.GetCurrentAsync(ct));
        if (prompt is null)
        {
            // No boot channel (the server is past boot): there is nothing to show.
            Set(new(), visible: false);
            return;
        }

        Apply(prompt);
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        SignInPrompt? prompt = await TryAsync(() => client.StartAsync(ct));
        if (prompt is not null)
            Apply(prompt);
    }

    public void Apply(SignInPrompt prompt) => Set(prompt, visible: true);

    public void OpenBrowser()
    {
        string? url = _prompt.VerificationUriComplete ?? _prompt.VerificationUri;
        if (!string.IsNullOrEmpty(url))
            openUrl(url);
    }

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
                    await Task.Delay(TimeSpan.FromSeconds(2), token);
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
        foreach (string name in Properties)
            OnPropertyChanged(name);
    }

    private static readonly string[] Properties =
    [
        nameof(IsVisible),
        nameof(ShowCode),
        nameof(ShowStartButton),
        nameof(UserCode),
        nameof(Link),
        nameof(Message),
    ];

    private static async Task<SignInPrompt?> TryAsync(Func<Task<SignInPrompt?>> call)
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
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("https" or "http"))
            return;

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new(name));
}
