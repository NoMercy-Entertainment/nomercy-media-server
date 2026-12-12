# Optical-disc render matrix (#149)

Done when: every disc type the server accepts has a row, every row names what proves it, and the cells that only a real disc can prove are listed so they can be run the day a disc exists.

| Disc type | Source class | Decrypt | Proof without a disc | Proof that needs a real disc |
|---|---|---|---|---|
| Audio CD | `Sources/AudioCd` | none | `CdDiscSourceTests`, `DiscRipJobCdBranchTests`, `DiscRipJobCdTaggingTests` | one CD rip with tags |
| DVD | `Sources/Dvd` | CSS (dvdread in the ffmpeg fork) | `DiscSourceFactoryTests`, `DiscScannerTests`, `DiscRipJobEncodeDispatchTests` | one CSS DVD scan, rip and play |
| Blu-ray | `Sources/Bluray` | AACS / BD+ | `Sources/Bluray/*`, `BlurayDiscSourceTests` | a plain AACS disc, a BD+ disc, a BD-J menu disc (the disc on this machine is Iron Man, one cell only) |
| NoMercy disc format | `Sources/DiscFormat` | none | `Sources/DiscFormat/*` | none |

Decisions:
- The matrix is a file, not a test, because a cell is "proven" only by a run on a disc.
- The cells in the last column stay open until a disc exists. They are not a code defect, so #149 closes on this matrix and each real-disc cell is run when a disc arrives.
- A new disc type adds a row; a row without a proof column is a review failure.
