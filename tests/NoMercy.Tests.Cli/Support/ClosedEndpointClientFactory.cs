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

using NoMercy.Cli;

namespace NoMercy.Tests.Cli.Support;

/// <summary>
/// Posts go to the real client; the status probe always fails to connect, as it does once the
/// server has closed its management endpoint.
/// </summary>
internal sealed class ClosedEndpointClientFactory : ICliClientFactory
{
    public ICliClient Create(string? pipeNameOrSocketPath) =>
        new Client(new CliClientFactory().Create(pipeNameOrSocketPath));

    private sealed class Client(ICliClient inner) : ICliClient
    {
        public Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken = default)
            where T : class => inner.GetAsync<T>(path, cancellationToken);

        public Task<string?> GetRawAsync(
            string path,
            CancellationToken cancellationToken = default
        ) => Task.FromException<string?>(new HttpRequestException("connection refused"));

        public Task<bool> PostAsync(
            string path,
            HttpContent? content = null,
            CancellationToken cancellationToken = default
        ) => inner.PostAsync(path, content, cancellationToken);

        public Task<T?> PostAsync<T>(
            string path,
            HttpContent? content = null,
            CancellationToken cancellationToken = default
        )
            where T : class => inner.PostAsync<T>(path, content, cancellationToken);

        public Task<bool> PutAsync(
            string path,
            HttpContent? content = null,
            CancellationToken cancellationToken = default
        ) => inner.PutAsync(path, content, cancellationToken);

        public void Dispose() => inner.Dispose();
    }
}
