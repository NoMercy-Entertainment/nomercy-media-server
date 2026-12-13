# Encoder and playback quality: status of the open items (#146, #147, #148)

## ABR ladder rework (#146)
Done when: the ladder sizes every rung from the picture as the viewer sees it (after rotation), so portrait video is never mis-sized.

- `VideoStreamInfo.GetDisplayDimensions()` swaps width and height for 90 and 270 degrees.
- The ladder (`AbrLadderGenerator`), the auto ladder (`AutoLadderExpander`), the filter graph (`FilterGraphAssembler`), the plan stage (`PlanStage`) and the live selector (`LiveQualitySelector`) all read it.
- Proof: `PlanStageAutoLadderTests` with `rotation: -90` and `rotation: 90`, `BuildStageFilterGraphTests` with `rotation: -90`, commit 0474afac6 (portrait display rotation).
- Left for a real file: a visual check that a flipped sign shows in the picture; argument tests cannot see it. That check runs in the encoder fidelity oracle (`EncodeFidelityOracleTests`), which asserts output rotation 0 with width and height swapped.

## Encoder scenario campaign (#147)
Done when: each part of the campaign has tests on `dev`. All five parts landed in ebacccfb8 and are on `dev`.

| Campaign part | Tests (tests/NoMercy.Tests.Encoder/Scenarios) |
|---|---|
| Source to destination: copy, transcode, upscale, container | `SourceToDestinationMatrixTests` |
| Orchestrator joint and split optimality | `OrchestratorOptimalityScenarioTests` |
| Single and multi instance distribution | `DistributedComputeScenarioTests` |
| Command builder never builds a malformed command | `CommandBuilderInvariantScenarioTests`, `Pipeline/Stages/ProfileToArgvInvariantTests` |
| Profile validation bad-combination matrix with user feedback | `ProfileValidationMatrixTests` |

## HLS Apple-compliance muxer patches (#148)
The muxer patches live in nomercy-ffmpeg, not in this repo. They shipped in nomercy-ffmpeg 80707af (FFmpeg 9.0, "HLS master playlist compliance", #39); nomercy-ffmpeg#12 is closed.
The server keeps its own repair for playlists written before the patch: `HlsMasterAudioOnlyCodecsRepair` and `HlsMasterSubtitleGroupRepair` in `src/NoMercy.Encoder/Output`.
