using NoMercy.Realtime.Devices;

namespace NoMercy.Tests.Realtime.Fakes;

/// <summary>The nomercy-tv account: records each report, answers from a script, fails on demand.</summary>
internal sealed class FakeAccountDevices : IAccountDevices
{
    public DeviceServer ThisServer { get; } = new("server-here", "Here", true);

    public List<IReadOnlyList<UplinkDevice>> Reports { get; } = [];

    /// <summary>How many of the next reports throw, as an unreachable account does.</summary>
    public int FailNext { get; set; }

    public List<RefusedDevice> Refuse { get; } = [];

    public List<DeviceRegistry.ListedDevice> Remote { get; } = [];

    public bool ListFails { get; set; }

    /// <summary>When set, the list call waits on it: a slow account.</summary>
    public TaskCompletionSource<IReadOnlyList<DeviceRegistry.ListedDevice>>? SlowList { get; set; }

    public List<(string Token, string? Kind)> ListCalls { get; } = [];

    public Task<UplinkReply> Report(
        IReadOnlyList<UplinkDevice> devices,
        CancellationToken cancellationToken = default
    )
    {
        Reports.Add(devices);

        if (FailNext > 0)
        {
            FailNext--;
            throw new HttpRequestException("account unreachable");
        }

        List<RefusedDevice> refused = Refuse
            .Where(row => devices.Any(device => device.DeviceId == row.DeviceId))
            .ToList();
        return Task.FromResult(new UplinkReply(devices.Count - refused.Count, refused));
    }

    public Task<IReadOnlyList<DeviceRegistry.ListedDevice>> Of(
        string userToken,
        string? kind,
        CancellationToken cancellationToken = default
    )
    {
        ListCalls.Add((userToken, kind));

        if (ListFails)
            throw new HttpRequestException("account unreachable");

        return SlowList?.Task
            ?? Task.FromResult<IReadOnlyList<DeviceRegistry.ListedDevice>>(Remote);
    }
}
