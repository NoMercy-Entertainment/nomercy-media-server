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

using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Entitlements;
using NoMercy.PluginSdk.Verification;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using Xunit;

namespace NoMercy.Tests.Api.Plugins;

/// <summary>
/// The SaaS pushes the same signed bundle the server pulls. A push is stored
/// exactly as a pull is, and a bundle that does not verify stores nothing.
/// </summary>
[Trait("Category", "Unit")]
public class PluginEntitlementPushTests : IDisposable
{
    private const string ServerId = "01J9ZK5V8Y000000000000000Z";
    private const string IssuedAt = "2026-09-20T11:00:00+00:00";
    private const string RefreshBy = "2026-09-21T11:00:00+00:00";
    private const string Entitlements =
        """[{"user_id":"00000000-0000-4000-8000-000000000001","listing_id":"01J9ZK5V8Y0000000000000002","tier":"paid","status":"active","source":"purchase","valid_until":null,"shareable":true,"max_shared_seats":5}]""";

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        $"nm-entitlement-push-{Ulid.NewUlid():N}"
    );
    private readonly Ed25519PrivateKeyParameters _privateKey;
    private readonly string _publicKey;

    public PluginEntitlementPushTests()
    {
        Ed25519KeyPairGenerator generator = new();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        AsymmetricCipherKeyPair pair = generator.GenerateKeyPair();
        _privateKey = (Ed25519PrivateKeyParameters)pair.Private;
        _publicKey = Convert.ToBase64String(((Ed25519PublicKeyParameters)pair.Public).GetEncoded());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);

        GC.SuppressFinalize(this);
    }

    private string Body()
    {
        JsonElement sent = JsonDocument.Parse(Entitlements).RootElement;
        Ed25519Signer signer = new();
        signer.Init(true, _privateKey);
        byte[] bytes = Encoding.UTF8.GetBytes(
            $"{ServerId}{IssuedAt}{RefreshBy}{JsonSerializer.Serialize(sent)}"
        );
        signer.BlockUpdate(bytes, 0, bytes.Length);

        return JsonSerializer.Serialize(
            new
            {
                server_id = ServerId,
                issued_at = IssuedAt,
                refresh_by = RefreshBy,
                entitlements = sent,
                signature = new
                {
                    kid = "nomercy-1",
                    alg = "ed25519",
                    value = Convert.ToBase64String(signer.GenerateSignature()),
                },
            }
        );
    }

    private PluginEntitlementClient Client(PluginEntitlementStore store) =>
        new(
            new HttpClient(),
            store,
            new PluginTrustedKeys(new Dictionary<string, string> { ["nomercy-1"] = _publicKey }),
            NullLogger<PluginEntitlementClient>.Instance,
            Ulid.Parse(ServerId)
        );

    private static async Task<IActionResult> Push(PluginEntitlementClient client, string body)
    {
        DefaultHttpContext http = new();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        PluginEntitlementPushController controller = new(client)
        {
            ControllerContext = new() { HttpContext = http },
        };

        return await controller.Receive(CancellationToken.None);
    }

    [Fact]
    public async Task A_valid_pushed_bundle_is_stored_and_answers_204()
    {
        PluginEntitlementStore store = new(_folder);

        IActionResult result = await Push(Client(store), Body());

        Assert.IsType<NoContentResult>(result);
        Assert.Single(store.Current.Entitlements);
    }

    [Fact]
    public async Task A_pushed_bundle_with_a_bad_signature_is_refused_and_nothing_is_stored()
    {
        PluginEntitlementStore store = new(_folder);
        string tampered = Body().Replace("\"paid\"", "\"free\"");

        IActionResult result = await Push(Client(store), tampered);

        Assert.Equal(400, ((ObjectResult)result).StatusCode);
        Assert.Empty(store.Current.Entitlements);
        Assert.False(File.Exists(Path.Combine(_folder, "entitlements.json")));
    }

    [Fact]
    public async Task A_malformed_body_is_refused_and_nothing_is_stored()
    {
        PluginEntitlementStore store = new(_folder);

        IActionResult result = await Push(Client(store), "not json");

        Assert.Equal(400, ((ObjectResult)result).StatusCode);
        Assert.Empty(store.Current.Entitlements);
    }

    [Fact]
    public async Task A_push_stores_the_same_bundle_a_pull_stores()
    {
        string body = Body();
        PluginEntitlementStore pushed = new(Path.Combine(_folder, "push"));
        PluginEntitlementStore pulled = new(Path.Combine(_folder, "pull"));

        await Push(Client(pushed), body);
        Client(pulled).Accept(body);

        Assert.Equal(
            File.ReadAllText(Path.Combine(_folder, "pull", "entitlements.json")),
            File.ReadAllText(Path.Combine(_folder, "push", "entitlements.json"))
        );
    }
}
