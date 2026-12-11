using NoMercy.Realtime.Devices;

namespace NoMercy.Tests.Realtime.Fakes;

internal sealed class FakeDeviceStore : IDeviceStore
{
    public Dictionary<string, StoredDevice> Rows { get; } = [];

    public bool Fails { get; set; }

    public Task Save(Guid ownerId, string deviceId, DeviceHello hello, DateTimeOffset seen)
    {
        if (Fails)
            throw new InvalidOperationException("database is locked");

        Rows[deviceId] = new(
            deviceId,
            ownerId,
            hello.Name!,
            hello.Kind!,
            hello.Capabilities!.Kinds,
            true,
            seen
        );
        return Task.CompletedTask;
    }

    public Task Seen(string deviceId, DateTimeOffset at)
    {
        if (Rows.TryGetValue(deviceId, out StoredDevice? row))
            Rows[deviceId] = row with { LastSeen = at };
        return Task.CompletedTask;
    }

    public Task<StoredDevice?> Find(string deviceId) =>
        Task.FromResult(Rows.GetValueOrDefault(deviceId));

    public Task<IReadOnlyList<StoredDevice>> OwnedBy(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<StoredDevice>>(
            Rows.Values.Where(row => row.OwnerId == ownerId).ToList()
        );

    public Task<IReadOnlyList<StoredDevice>> All() =>
        Task.FromResult<IReadOnlyList<StoredDevice>>(Rows.Values.ToList());

    /// <summary>A row the old hubs wrote: no hello, kinds derived from its type.</summary>
    public void OldClient(string deviceId, Guid ownerId, string kind = "tv") =>
        Rows[deviceId] = new(deviceId, ownerId, "Old TV", kind, ["music", "video"], false, null);
}

internal sealed class RecordingOldHub : IOldDeviceHub
{
    public List<(string DeviceId, string Event)> Sent { get; } = [];

    public Task Send(string deviceId, string @event, object payload)
    {
        Sent.Add((deviceId, @event));
        return Task.CompletedTask;
    }
}
