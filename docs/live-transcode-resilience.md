# Live transcode resilience (#112)

Done when: every way a live session can fail has a named test that proves the session recovers or reports a recoverable error, and no failure leaks a process, a lease or a file handle.

| Failure | What the server does | Proof (tests/NoMercy.Tests.Encoder/LiveTranscode) |
|---|---|---|
| Every GPU slot held by queue encodes | Live lease takes a reserved GPU slot at once; a second viewer waits for a real slot | `LiveFfmpegRunnerCapTests.AcquireAsync_InteractiveGpuFull_TakesReservedSlotAtOnce`, `AcquireAsync_InteractiveGpuReserveTaken_SecondViewerWaitsForARealSlot` |
| GPU never granted | Falls back to a CPU encode | `LiveFfmpegRunnerCapTests.RunAsync_GpuLeaseNeverGranted_FallsBackToCpuAndHoldsCpuLease` |
| Queue encode holds the CPU | Live CPU lease is interactive and does not wait for queue threads | `RunAsync_QueueHoldsCpuAndEveryGpuSlot_LiveViewerStillGetsCpuLease` |
| Nothing grantable | Recoverable `ResourceExhausted` error at once, no hang | `RunAsync_NothingGrantable_SendsRecoverableResourceExhausted`, `LiveStallFixTests.RunAsync_BudgetNeverGrants_FailsWithinBoundAndReportsError` |
| Lease wait canceled by the caller | Not reported as an error | `LiveStallFixTests.RunAsync_BudgetNeverGrants_CallerCancel_IsNotReportedAsError` |
| Setup throws before ffmpeg starts | Lease is still released | `LiveFfmpegRunnerTests.RunAsync_ThrowFromCreateDirectory_StillReleasesResourceLease` |
| ffmpeg makes no segment | Quality is not dropped on a stall | `LiveStallFixTests.BufferAdaptive_NoSegmentProduced_DoesNotDropQuality` |
| Buffer runs low or high | Quality steps down and up | `BufferAdaptiveServiceTests` |
| Seek while encoding | Superseded runner does not complete the new channel; seek reuse; authoritative playhead | `LiveFfmpegRunnerTests.RunAsync_SupersededBySeek_DoesNotCompleteSessionSegmentChannel`, `LiveSessionSeekTests`, `LiveSessionSeekReuseTests`, `LiveSessionAuthoritativePlayheadTests` |
| Missing segments (gap) | Gap planner refills only the hole | `LiveGapPlannerTests`, `LiveEncoderGapFillTests` |
| Client leaves or the network drops | Idle reaper disposes the session; active and audio-child sessions stay | `LiveSessionIdleReaperTests`, `LiveSessionPresenceTrackerTests` |
| Session killed mid-encode | Scratch folder deleted without a file-handle race | `LiveSessionKillFileHandleRaceTests` |
| Server restarts with live ffmpeg left behind | Orphan sweeper kills them | `LiveTranscodeOrphanSweeperTests` |
| Queue encode competes with live playback | Queue encode is suspended, then resumed | `LiveSessionSuspendResumeTests`, `FfmpegExecutorTests.LivePlayback_SuspendsRunningEncode_ThenResumesIt` |

Decision: no new behavior is needed. The matrix above is the done-when; a new live failure mode adds a row and a test.
