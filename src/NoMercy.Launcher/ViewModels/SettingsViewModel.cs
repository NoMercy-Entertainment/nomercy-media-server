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
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Launcher.ViewModels;

public class SettingsViewModel : INotifyPropertyChanged
{
    private readonly ServerConnection _serverConnection;

    public bool IsServerRunning
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
            OnLoadStateChanged();
        }
    }

    public bool ConfigLoaded
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
            OnLoadStateChanged();
        }
    }

    public bool IsLoading
    {
        get;
        set
        {
            field = value;
            OnLoadStateChanged();
        }
    }

    private bool LoadFailed
    {
        get;
        set
        {
            field = value;
            OnLoadStateChanged();
        }
    }

    /// <summary>Why the page shows no fields, or why they are disabled. Empty when neither.</summary>
    public string LoadStateText
    {
        get
        {
            if (ConfigLoaded)
                return IsServerRunning switch
                {
                    true => string.Empty,
                    false =>
                        "The server is not running, so these settings cannot be changed. Start the server to edit them.",
                };

            if (IsLoading)
                return "Loading settings...";

            if (!IsServerRunning)
                return "The server is not running. Start it to see its settings.";

            return LoadFailed switch
            {
                true => "Could not load settings.",
                false => "Loading settings...",
            };
        }
    }

    public bool HasLoadStateText => LoadStateText.Length > 0;

    public bool CanRetry => !ConfigLoaded && !IsLoading && IsServerRunning && LoadFailed;

    /// <summary>Saving before the load would send empty values over the server's settings.</summary>
    public bool CanSave => ConfigLoaded && IsServerRunning;

    private void OnLoadStateChanged()
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(LoadStateText));
        OnPropertyChanged(nameof(HasLoadStateText));
        OnPropertyChanged(nameof(CanRetry));
    }

    public string ConfigServerName
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = string.Empty;

    public int InternalPort
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int ExternalPort
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int LibraryWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int ImportWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int ExtrasWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int EncoderWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int CronWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int ImageWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int FileWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public int MusicWorkers
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    }

    public string ActionStatus
    {
        get;
        set
        {
            field = value;
            OnPropertyChanged();
        }
    } = string.Empty;

    public SettingsViewModel(ServerConnection serverConnection)
    {
        _serverConnection = serverConnection;
    }

    public async Task LoadConfigAsync(CancellationToken cancellationToken = default)
    {
        LoadFailed = false;
        IsLoading = true;
        ServerConfigResponse? config;

        try
        {
            if (!_serverConnection.IsConnected)
                await _serverConnection.ConnectAsync(cancellationToken);

            config = await _serverConnection.GetAsync<ServerConfigResponse>(
                "/manage/config",
                cancellationToken
            );
            LoadFailed = config is null;
        }
        finally
        {
            IsLoading = false;
        }

        if (config is null)
            return;

        ConfigServerName = config.ServerName.OrEmpty();
        InternalPort = config.InternalPort;
        ExternalPort = config.ExternalPort;
        LibraryWorkers = config.LibraryWorkers;
        ImportWorkers = config.ImportWorkers;
        ExtrasWorkers = config.ExtrasWorkers;
        EncoderWorkers = config.EncoderWorkers;
        CronWorkers = config.CronWorkers;
        ImageWorkers = config.ImageWorkers;
        FileWorkers = config.FileWorkers;
        MusicWorkers = config.MusicWorkers;
        ConfigLoaded = true;
    }

    public async Task SaveConfigAsync(CancellationToken cancellationToken = default)
    {
        ActionStatus = "Saving configuration...";

        try
        {
            bool success = await _serverConnection.PutAsync(
                "/manage/config",
                new
                {
                    server_name = ConfigServerName,
                    library_workers = LibraryWorkers,
                    import_workers = ImportWorkers,
                    extras_workers = ExtrasWorkers,
                    encoder_workers = EncoderWorkers,
                    cron_workers = CronWorkers,
                    image_workers = ImageWorkers,
                    file_workers = FileWorkers,
                    music_workers = MusicWorkers,
                },
                cancellationToken
            );

            ActionStatus = success switch
            {
                true => "Saved",
                false => StartupArgumentsViewModel.SaveFailedStatus,
            };
        }
        catch
        {
            ActionStatus = StartupArgumentsViewModel.SaveFailedStatus;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new(propertyName));
    }
}
