# Library file integrity check (#114)

Decision: "integrity" means three questions, asked in this order, each cheaper than the next.

1. Present: the file or folder the database names still exists (the library scan does this today; it stats files and does not read them, see the note in `FileManager.Discovery`).
2. Complete: an HLS output has its master playlist, every variant playlist, and every segment a playlist names, each with a size above zero.
3. Readable: ffprobe opens the source and reads its streams; a full decode pass is a separate, slow, opt-in step.

A scan must never read file bytes over the network (`FileManager.Discovery` records why), so 2 and 3 run as a background job, not inside a scan.

Slices (each its own issue, not scheduled):
- Complete: an `IStorage` based check of one HLS output folder.
- Readable: an ffprobe check of one source file.
- Job and report: run both over a library on demand and list the findings with a retry.
