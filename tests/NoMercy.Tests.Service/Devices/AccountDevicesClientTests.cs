using System.Globalization;
using System.Net;
using System.Text;
using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.Realtime.Devices;
using NoMercy.Service.Devices;
using Xunit;

namespace NoMercy.Tests.Service.Devices;

[Trait("Category", "Unit")]
public sealed class AccountDevicesClientTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private const string ServerToken = "server-token";

    private readonly FakeHandler _handler = new();
    private readonly AuthTokenStore _tokens = new();
    private readonly AccountDevicesClient _client;

    public AccountDevicesClientTests()
    {
        _tokens.SetAccessToken(ServerToken);
        _client = new(new FakeFactory(_handler), _tokens);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string? Body)> Sent { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string Reply { get; set; } = "{}";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            string? body = request.Content switch
            {
                null => null,
                _ => await request.Content.ReadAsStringAsync(cancellationToken),
            };
            Sent.Add((request, body));
            return new(Status)
            {
                Content = new StringContent(Reply, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static UplinkDevice Tv(bool online = true) =>
        new(
            Owner,
            "tv-1",
            "Living room",
            "tv",
            ["music", "video"],
            new() { Ip = "192.0.2.10", Port = 7700 },
            online,
            new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero)
        );

    [Fact]
    public async Task A_report_posts_the_rows_to_the_server_group_with_the_server_token_and_the_contract_names()
    {
        _handler.Reply =
            """{"status":"ok","data":{"accepted":1,"refused":[{"deviceId":"phone-1","reason":"not a user of this server"}]}}""";

        UplinkReply reply = await _client.Report([
            Tv(),
            Tv(online: false) with
            {
                DeviceId = "phone-1",
                Kind = "phone",
                Lan = null,
                LastSeen = null,
            },
        ]);

        (HttpRequestMessage request, string? body) = _handler.Sent.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Post);
        request
            .RequestUri!.ToString()
            .Should()
            .Be($"{ExternalServicesConfig.Current.ApiServerBaseUrl}devices");
        request.Headers.Authorization!.ToString().Should().Be($"Bearer {ServerToken}");

        JObject sent = JObject.Load(
            new JsonTextReader(new StringReader(body!))
            {
                DateParseHandling = DateParseHandling.None,
            }
        );
        sent.Properties().Select(property => property.Name).Should().Equal("id", "devices");
        sent["id"]!.Value<string>().Should().Be(_client.ThisServer.Id);
        JObject row = (JObject)sent["devices"]![0]!;
        row.Properties()
            .Select(property => property.Name)
            .Should()
            .Equal("userId", "deviceId", "name", "kind", "kinds", "lan", "online", "lastSeen");
        row["userId"]!.Value<string>().Should().Be(Owner.ToString());
        row["kinds"]!.ToObject<string[]>().Should().Equal("music", "video");
        row["lan"]!["ip"]!.Value<string>().Should().Be("192.0.2.10");
        row["lan"]!["port"]!.Value<int>().Should().Be(7700);
        row["online"]!.Value<bool>().Should().BeTrue();
        DateTimeOffset
            .Parse(row["lastSeen"]!.Value<string>()!, CultureInfo.InvariantCulture)
            .Should()
            .Be(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        sent["devices"]![1]!["lan"]!.Type.Should().Be(JTokenType.Null);

        reply.Accepted.Should().Be(1);
        reply.Refused.Should().Equal(new RefusedDevice("phone-1", "not a user of this server"));
    }

    [Fact]
    public async Task A_report_without_a_server_token_fails_so_the_uplink_retries()
    {
        _tokens.SetAccessToken(null);

        Func<Task> report = () => _client.Report([Tv()]);

        await report.Should().ThrowAsync<InvalidOperationException>();
        _handler.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_report_the_account_answers_with_an_error_fails()
    {
        _handler.Status = HttpStatusCode.UnprocessableEntity;
        _handler.Reply = """{"message":"The devices.0.kind field is invalid."}""";

        Func<Task> report = () => _client.Report([Tv()]);

        await report.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task The_list_reads_the_users_devices_with_the_users_own_token_and_their_server()
    {
        _handler.Reply = """
            {"status":"ok","data":[
              {"deviceId":"tv-9","name":"Bedroom","kind":"tv","kinds":["video"],"lan":{"ip":"192.0.2.20","port":7700},
               "online":true,"lastSeen":"2026-12-10T12:00:00+00:00","server":{"id":"server-elsewhere","name":"Elsewhere","online":false}},
              {"deviceId":"phone-2","name":"Phone","kind":"phone","kinds":["music"],"lan":{"ip":null,"port":null},
               "online":false,"lastSeen":null,"server":{"id":"server-elsewhere","name":"Elsewhere","online":false}}
            ]}
            """;

        IReadOnlyList<DeviceRegistry.ListedDevice> devices = await _client.Of(
            "user-token",
            "video"
        );

        (HttpRequestMessage request, _) = _handler.Sent.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Get);
        request
            .RequestUri!.ToString()
            .Should()
            .Be($"{ExternalServicesConfig.Current.ApiBaseUrl}v1/devices?for=video");
        request.Headers.Authorization!.ToString().Should().Be("Bearer user-token");

        devices.Should().HaveCount(2);
        DeviceRegistry.ListedDevice tv = devices[0];
        tv.Id.Should().Be("tv-9");
        tv.Name.Should().Be("Bedroom");
        tv.Kind.Should().Be("tv");
        tv.Kinds.Should().Equal("video");
        tv.Online.Should().BeTrue();
        tv.LastSeen.Should().Be(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        tv.Lan.Should().Be(new DeviceLan { Ip = "192.0.2.20", Port = 7700 });
        tv.Server.Should().Be(new DeviceServer("server-elsewhere", "Elsewhere", false));
        devices[1].Lan.Should().BeNull();
        devices[1].LastSeen.Should().BeNull();
    }

    [Fact]
    public async Task The_list_without_a_kind_asks_for_every_device()
    {
        _handler.Reply = """{"status":"ok","data":[]}""";

        await _client.Of("user-token", null);

        _handler
            .Sent.Single()
            .Request.RequestUri!.ToString()
            .Should()
            .Be($"{ExternalServicesConfig.Current.ApiBaseUrl}v1/devices");
    }

    [Fact]
    public async Task An_account_that_refuses_the_list_fails()
    {
        _handler.Status = HttpStatusCode.Unauthorized;

        Func<Task> list = () => _client.Of("user-token", null);

        await list.Should().ThrowAsync<HttpRequestException>();
    }
}
