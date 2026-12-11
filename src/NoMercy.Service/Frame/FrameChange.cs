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

using NoMercy.Events;
using NoMercy.Events.DriveMonitor;
using NoMercy.Events.Library;
using NoMercy.Events.Plugins;
using NoMercy.Events.Users;
using NoMercy.Pages.Frame;
using NoMercy.Rune;

namespace NoMercy.Service.Frame;

/// <summary>Tells every app to fetch the frame again when a drive, a plugin or a library changes.</summary>
public sealed class FrameChange : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public FrameChange(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;
        Track(
            eventBus.Subscribe<DriveStateChangedEvent>((_, _) => Changed(AppFrame.OpticalDriveData))
        );
        Track(eventBus.Subscribe<PluginLoadedEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<PluginDisabledEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<PluginAccessChangedEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<LibraryRefreshedEvent>((refreshed, _) => OnRefreshed(refreshed)));
        Track(eventBus.Subscribe<LibraryDeletedEvent>((_, _) => Changed(AppFrame.LibraryData)));
        Track(eventBus.Subscribe<LibraryChangedEvent>((_, _) => Changed(AppFrame.LibraryData)));

        // A grant, a manager or an optical-access change alters one user's frame only.
        Track(
            eventBus.Subscribe<UserPermissionsChangedEvent>(
                (changed, _) =>
                    _publisher.ToUser(
                        changed.UserId.ToString(),
                        new() { Changed = [AppFrame.LibraryData] }
                    )
            )
        );
    }

    private Task Changed(string data) => _publisher.ToEveryone(new() { Changed = [data] });

    // The key the old clients refresh their library lists on. A refresh of one title, of "continue watching"
    // or of a dashboard list leaves the frame as it is, and must not make every app load its library slots again.
    private const string LibrariesKey = "libraries";

    private Task OnRefreshed(LibraryRefreshedEvent refreshed) =>
        refreshed.QueryKey.Any(part => part is LibrariesKey) switch
        {
            true => Changed(AppFrame.LibraryData),
            false => Task.CompletedTask,
        };
}
