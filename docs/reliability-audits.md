# Reliability audits: queue, database and storage (#110, #111)

## Queue and database audit (#110)
Method: ask SQLite for the plan of the SQL that EF really sends (`EXPLAIN QUERY PLAN`), and fail on a full scan or a sort.
Check: `tests/NoMercy.Tests.Queue/QueueQueryPlanTests`. It covers the two queries that run on every worker poll:

| Query | Index | Result |
|---|---|---|
| Reserve the next job (`EfQueueContextAdapter.ReserveJobQuery`) | `IX_QueueJobs_Queue_ReservedAt_Priority_Interruptions_Id` | SEARCH, no sort |
| Enqueue dedup (`ExistsQuery`) | `IX_QueueJobs_PayloadHash` | SEARCH |

Finding fixed: the reserve index ended in `CreatedAt`, but the query orders by `Priority desc, Interruptions desc, Id` since 21844ca5e. SQLite sorted every waiting row of the queue on every poll (`USE TEMP B-TREE FOR LAST 2 TERMS OF ORDER BY`). Migration `QueueJobReserveIndexInterruptions` swaps the index; the dispatch order is unchanged.
A new hot query adds a case to that test class.

## Storage driver correctness (#111)
Each driver must pass the one shared contract suite (`IStorageContractTests`): Local, NFS, SMB, S3 and WebDAV each have a `XxxStorageContractTests` class.
Check: `tests/NoMercy.Tests.Storage/Contract/EveryDriverHasAContractSuiteTests` lists every concrete `IStorageDriver` and fails when one has no suite. A planted driver without a suite shows the check can fail.
Decision: the suites for S3 and WebDAV need the Docker backend and skip without it; NFS uses the in-memory fault fake. Live NAS runs stay in `NfsLiveNasTests`.
