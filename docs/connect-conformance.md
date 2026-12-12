# NoMercy Connect conformance audit

Connect (device switch, active and passive, stop and pause) is one protocol
across the server, web, Android and iOS. The server hub is the reference. This
page is the audit: each rule, where the server enforces it, the test that
fails when it breaks, and the check a client must pass.

## Server half

Run `dotnet test tests/NoMercy.Tests.Api --filter "FullyQualifiedName~MusicActiveDevice|FullyQualifiedName~MusicHubDeviceCommands|FullyQualifiedName~MusicHubActiveDeviceDisconnect|FullyQualifiedName~MusicPlaybackServiceLiveness|FullyQualifiedName~HubContractSnapshot"`.

| Rule | Server owner | Test that fails when it breaks |
|------|--------------|--------------------------------|
| One active device per user; a switch replaces it | `MusicActiveDeviceRegistry` | `Set_Overwrites_PreviousActiveDeviceForSameUser` |
| A late disconnect never clobbers a switch that raced in | `MusicActiveDeviceRegistry.RemoveIfMatches` | `RemoveIfMatches_DoesNotClobberADeviceSwitchThatRacedIn` |
| A handoff moves the device id and resolves its volume | `MusicHub.Devices.cs` | `ChangeDeviceCommand_NonTvTarget_TransfersDeviceIdAndResolvesVolume` |
| A handoff never points at another user's device | `MusicHub.Devices.cs` | `ChangeDeviceCommand_SpoofedDeviceId_NeverPointsRegistryAtAnotherUsersClient` |
| A TV that is live in the foreground is never woken by a panel launch | `MusicHub.Devices.cs` | `ChangeDeviceCommand_TvMusicHubLiveAndForeground_NeverFiresCastPanelWake` |
| The last connection of the active device releases it, and the session survives while another device is connected | `MusicHub` disconnect | `LastConnectionOfActiveDevice_Disconnects_WhilePlaying_ReleasesActive_ButSessionSurvives` |
| A session with nobody left ends cleanly | `MusicHub` disconnect | `LastConnectionOfActiveDevice_Disconnects_WhilePaused_NoOtherDevicesConnected_EndsSessionCleanly` |
| Volume goes to the device it names, or the active one when none is named | `MusicVolumeResolver` | `SetDeviceVolumeCommand_NonActiveDeviceTarget_UpdatesDeviceVolumesOnly`, `ChangeVolumeCommand_NullDeviceId_TargetsCurrentActiveDevice` |
| An active device silent for 15 seconds loses the session | `MusicPlaybackService.ActiveDeviceStaleTimeoutMs` | `IsActiveDeviceStale_True_AtTheShortTimeout_OnceTheDeviceHasReportedOnce` |
| The hub method names and shapes clients call do not change | `signalr-contracts.json` | `HubContractSnapshotTests` |

## Client half

Every client (web, Android phone and TV, iOS, cast receiver) passes these
checks against a server that runs the tests above. The client repositories own
the runs.

1. It compares the frame's `device_id` to its own registered id. Match: it
   plays the file. Other id: it mirrors what the frame says.
2. The frame governs session state, position and volume. The client keeps no
   local override.
3. `stop()` ends the whole session for every sender.
4. Going passive pauses the local stream and keeps the session and the player
   bar visible.
5. The client treats the broadcast queue as a window: the server sends at most
   100 upcoming tracks (`BroadcastPlaylistWindow`), a capped backlog, and the
   current item in full. A client that replaces its whole queue with the frame
   loses later tracks of a long playlist.
6. It sends `ChangeDeviceCommand`, `SetDeviceVolumeCommand` and
   `ChangeVolumeCommand` with the names and shapes in `signalr-contracts.json`.

A client that fails one check files the issue in its own repository and links
this page.
