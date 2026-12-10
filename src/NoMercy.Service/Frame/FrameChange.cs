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
        Track(eventBus.Subscribe<DriveStateChangedEvent>((_, _) => Changed(AppFrame.OpticalDriveData)));
        Track(eventBus.Subscribe<PluginLoadedEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<PluginDisabledEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<PluginAccessChangedEvent>((_, _) => Changed(AppFrame.PluginData)));
        Track(eventBus.Subscribe<LibraryRefreshedEvent>((_, _) => Changed(AppFrame.LibraryData)));
        Track(eventBus.Subscribe<LibraryDeletedEvent>((_, _) => Changed(AppFrame.LibraryData)));
    }

    private Task Changed(string data) => _publisher.ToEveryone(new() { Changed = [data] });
}
