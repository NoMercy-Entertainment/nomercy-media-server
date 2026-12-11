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

using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Information;
using NoMercy.Providers.Helpers;
using NoMercy.Realtime.Devices;

namespace NoMercy.Service.Devices;

/// <summary>
/// The nomercy-tv account devices: POST server/devices with the server token, GET devices with the user's token.
/// Field names are the account's own (AccountDeviceController and AccountDeviceResource).
/// </summary>
internal sealed class AccountDevicesClient(IHttpClientFactory clients, IAuthTokenStore tokens)
    : IAccountDevices
{
    public DeviceServer ThisServer => new(Info.DeviceId.ToString(), Info.DeviceName, true);

    public async Task<UplinkReply> Report(
        IReadOnlyList<UplinkDevice> devices,
        CancellationToken cancellationToken = default
    )
    {
        // A second copy on this machine shares the server id; it never speaks for the first copy.
        if (ServerRegistrationSwitch.IsSet)
            return new(0, []);

        string token = tokens.AccessToken switch
        {
            { Length: > 0 } accessToken => accessToken,
            _ => throw new InvalidOperationException(
                "This server has no token for the account yet"
            ),
        };

        ReportBody body = new(ThisServer.Id, devices.Select(Row).ToList());
        using HttpRequestMessage request = Request(
            HttpMethod.Post,
            $"{ExternalServicesConfig.Current.ApiServerBaseUrl}devices",
            token
        );
        request.Content = new StringContent(
            JsonConvert.SerializeObject(body),
            Encoding.UTF8,
            "application/json"
        );

        ReportData data = await Send<ReportData>(request, cancellationToken);
        return new(
            data.Accepted,
            data.Refused.Select(row => new RefusedDevice(row.DeviceId, row.Reason)).ToList()
        );
    }

    public async Task<IReadOnlyList<DeviceRegistry.ListedDevice>> Of(
        string userToken,
        string? kind,
        CancellationToken cancellationToken = default
    )
    {
        string query = kind switch
        {
            null => string.Empty,
            _ => $"?for={Uri.EscapeDataString(kind)}",
        };
        using HttpRequestMessage request = Request(
            HttpMethod.Get,
            $"{ExternalServicesConfig.Current.ApiBaseUrl}v1/devices{query}",
            userToken
        );

        List<AccountDevice> rows = await Send<List<AccountDevice>>(request, cancellationToken);
        return rows.Select(Listed).ToList();
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string token)
    {
        HttpRequestMessage request = new(method, url);
        request.Headers.Authorization = new("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private async Task<T> Send<T>(HttpRequestMessage request, CancellationToken cancellationToken)
        where T : class
    {
        HttpClient client = clients.CreateClient(HttpClientNames.General);
        using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
        string body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(
                $"The account answered {(int)response.StatusCode} on {request.RequestUri}",
                null,
                response.StatusCode
            );

        return JsonConvert.DeserializeObject<Envelope<T>>(body)?.Data
            ?? throw new JsonException($"The account answer of {request.RequestUri} has no data");
    }

    private static ReportRow Row(UplinkDevice device) =>
        new(
            device.UserId.ToString(),
            device.DeviceId,
            device.Name,
            device.Kind,
            device.Kinds,
            device.Lan switch
            {
                { } lan => new(lan.Ip, lan.Port),
                _ => null,
            },
            device.Online,
            device.LastSeen
        );

    private static DeviceRegistry.ListedDevice Listed(AccountDevice row) =>
        new(row.DeviceId, row.Name, row.Kind, row.Kinds, row.Online, row.LastSeen)
        {
            Lan = row.Lan switch
            {
                { Ip: { } ip, Port: { } port } => new() { Ip = ip, Port = port },
                _ => null,
            },
            Server = new(row.Server.Id, row.Server.Name, row.Server.Online),
        };

    private sealed record Envelope<T>([property: JsonProperty("data")] T? Data)
        where T : class;

    private sealed record ReportBody(
        [property: JsonProperty("id")] string Id,
        [property: JsonProperty("devices")] IReadOnlyList<ReportRow> Devices
    );

    private sealed record ReportRow(
        [property: JsonProperty("userId")] string UserId,
        [property: JsonProperty("deviceId")] string DeviceId,
        [property: JsonProperty("name")] string Name,
        [property: JsonProperty("kind")] string Kind,
        [property: JsonProperty("kinds")] IReadOnlyList<string> Kinds,
        [property: JsonProperty("lan")] WireLan? Lan,
        [property: JsonProperty("online")] bool Online,
        [property: JsonProperty("lastSeen")] DateTimeOffset? LastSeen
    );

    private sealed record WireLan(
        [property: JsonProperty("ip")] string? Ip,
        [property: JsonProperty("port")] int? Port
    );

    private sealed record ReportData(
        [property: JsonProperty("accepted")] int Accepted,
        [property: JsonProperty("refused")] IReadOnlyList<WireRefusal> Refused
    );

    private sealed record WireRefusal(
        [property: JsonProperty("deviceId")] string DeviceId,
        [property: JsonProperty("reason")] string Reason
    );

    private sealed record AccountDevice(
        [property: JsonProperty("deviceId")] string DeviceId,
        [property: JsonProperty("name")] string Name,
        [property: JsonProperty("kind")] string Kind,
        [property: JsonProperty("kinds")] IReadOnlyList<string> Kinds,
        [property: JsonProperty("lan")] WireLan? Lan,
        [property: JsonProperty("online")] bool Online,
        [property: JsonProperty("lastSeen")] DateTimeOffset? LastSeen,
        [property: JsonProperty("server")] WireServer Server
    );

    private sealed record WireServer(
        [property: JsonProperty("id")] string Id,
        [property: JsonProperty("name")] string Name,
        [property: JsonProperty("online")] bool Online
    );
}
