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

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DashboardWrites;
using NoMercy.NmSystem.Auth;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Dependencies;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>
/// AUD-1046: the catalog entry name becomes the staged file name, so it must
/// be a plain file name. Anything else is refused before a byte is written.
/// </summary>
public class PluginInstallStagedNameTests
{
    private static readonly Ulid EntryId = Ulid.Parse("01JCCCCCCCCCCCCCCCCCCCCCCC");

    private sealed class OneEntryCatalog(string name, string downloadUrl) : IPluginRepository
    {
        private readonly PluginRepositoryEntry _entry = new()
        {
            Id = EntryId,
            Name = name,
            Description = "A made-up entry",
            Versions = [new() { Version = "1.0.0", DownloadUrl = downloadUrl }],
        };

        public IReadOnlyList<PluginRepositoryInfo> GetRepositories() => [];

        public Task AddRepositoryAsync(string name, string url, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task RemoveRepositoryAsync(string name, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task SetRepositoryTrustAsync(
            string name,
            bool trusted,
            CancellationToken ct = default
        ) => Task.CompletedTask;

        public Task RefreshAsync(CancellationToken ct = default) => Task.CompletedTask;

        public IReadOnlyList<PluginRepositoryEntry> GetAvailablePlugins() => [_entry];

        public PluginRepositoryEntry? FindPlugin(Ulid pluginId) =>
            (_entry.Id == pluginId) switch
            {
                true => _entry,
                false => null,
            };

        public PluginVersionEntry? FindVersion(Ulid pluginId, string version) =>
            FindPlugin(pluginId)?.Versions.FirstOrDefault(entry => entry.Version == version);
    }

    private static readonly byte[] ZipPackage = [0x50, 0x4B, 0x03, 0x04, 1, 2, 3];

    private const string SignInPage = "<!DOCTYPE html><html><body>Sign in</body></html>";

    /// <summary>Answers every request with one body, as the URL the client ended on.</summary>
    private sealed class CannedDownload(
        byte[] body,
        string contentType = "application/zip",
        string? endedOn = null
    ) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            ByteArrayContent content = new(body);
            content.Headers.ContentType = new(contentType);

            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = content,
                    RequestMessage = endedOn switch
                    {
                        null => request,
                        _ => new(HttpMethod.Get, endedOn),
                    },
                }
            );
        }
    }

    private sealed class Harness
    {
        public List<string> OpenedForWrite { get; } = [];
        public List<MemoryStream> Staged { get; } = [];
        public Mock<IPluginManager> Manager { get; } = new();
        public Mock<IPluginRepositoryInstaller> Installer { get; } = new();

        // CallBase keeps the interface's own CombinePath, the join under test.
        public Mock<IStorageDriver> Storage { get; } = new() { CallBase = true };
        public PluginRepositoryController Controller { get; }

        public Harness(
            string entryName,
            string downloadUrl = "https://example.com/a.zip",
            bool listedByTheOfficialMarketplace = false,
            HttpMessageHandler? download = null,
            PluginRepositoryInfo? listedBy = null,
            string? ownerToken = null,
            ILogger<PluginInstallWrites>? logger = null,
            PluginRefusal? officialIdRefusal = null,
            PluginHostOptions? limits = null
        )
        {
            Mock<IAuthTokenStore> tokens = new();
            tokens.SetupGet(store => store.AccessToken).Returns(ownerToken);

            Mock<IPluginRepositoryOrigin> origin = new();
            origin
                .Setup(source =>
                    source.IsFromOfficialMarketplace(It.IsAny<PluginRepositoryEntry>())
                )
                .Returns(listedByTheOfficialMarketplace);
            origin
                .Setup(source => source.ListedBy(It.IsAny<PluginRepositoryEntry>()))
                .Returns(listedBy);
            origin
                .Setup(source =>
                    source.RefuseOfficialIdFromOtherRepository(It.IsAny<PluginRepositoryEntry>())
                )
                .Returns(officialIdRefusal);

            Mock<IStorageDriver> storage = Storage;
            storage
                .Setup(driver => driver.OpenWrite(It.IsAny<string>(), It.IsAny<bool>()))
                .Returns(
                    (string path, bool _) =>
                    {
                        OpenedForWrite.Add(path);
                        MemoryStream staged = new();
                        Staged.Add(staged);
                        return staged;
                    }
                );

            Mock<IHttpClientFactory> http = new();
            http.Setup(factory => factory.CreateClient(It.IsAny<string>()))
                .Returns(() => new(download ?? new CannedDownload(ZipPackage)));

            OneEntryCatalog repository = new(entryName, downloadUrl);

            Controller = PluginControllers.Repository(
                repository,
                Manager.Object,
                storage.Object,
                http.Object,
                origin.Object,
                Installer.Object,
                tokens.Object,
                logger,
                limits: limits
            );
        }
    }

    [Theory]
    [InlineData("../../probe")]
    [InlineData("..\\..\\probe")]
    [InlineData("sub/probe")]
    [InlineData("..")]
    public async Task Installing_an_entry_whose_name_leaves_the_staging_folder_is_refused_Aud1046(
        string entryName
    )
    {
        Harness harness = new(entryName);

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        harness.OpenedForWrite.Should().BeEmpty();
        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!).Detail.Should().Contain("not a plain file name");
        harness.Installer.Invocations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://example.com/a.zip")]
    [InlineData("https://example.com/a.zip?expires=1&sig=abc")]
    public async Task Installing_an_entry_with_a_plain_name_still_installs_Aud1046(
        string downloadUrl
    )
    {
        Harness harness = new("Example.Plugin", downloadUrl);

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        string staged = harness.OpenedForWrite.Should().ContainSingle().Subject;
        staged.Should().EndWith("/Example.Plugin.zip");
        harness.Staged.Should().ContainSingle().Which.ToArray().Should().Equal(ZipPackage);
        harness.Installer.Verify(
            installer =>
                installer.InstallFromRepositoryAsync(
                    staged,
                    null,
                    It.IsAny<PluginIndexSignature?>(),
                    false,
                    It.IsAny<PluginRepositoryInfo?>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_install_carries_whether_the_official_marketplace_listed_the_entry(
        bool listedByTheOfficialMarketplace
    )
    {
        Harness harness = new(
            "Example.Plugin",
            listedByTheOfficialMarketplace: listedByTheOfficialMarketplace
        );

        await harness.Controller.Install(EntryId, version: null, CancellationToken.None);

        harness.Installer.Verify(
            installer =>
                installer.InstallFromRepositoryAsync(
                    It.IsAny<string>(),
                    null,
                    It.IsAny<PluginIndexSignature?>(),
                    listedByTheOfficialMarketplace,
                    It.IsAny<PluginRepositoryInfo?>(),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    /// <summary>
    /// The repository that listed the entry travels with the install, so the
    /// plugin's info can say afterwards which index it came from.
    /// </summary>
    [Fact]
    public async Task The_install_carries_the_repository_that_listed_the_entry()
    {
        PluginRepositoryInfo index = new()
        {
            Name = "Example Index",
            Url = "https://example.com/index.json",
        };
        Harness harness = new("Example.Plugin", listedBy: index);

        await harness.Controller.Install(EntryId, version: null, CancellationToken.None);

        harness.Installer.Verify(
            installer =>
                installer.InstallFromRepositoryAsync(
                    It.IsAny<string>(),
                    null,
                    It.IsAny<PluginIndexSignature?>(),
                    false,
                    index,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Theory]
    [InlineData("https://example.com/a.dll")]
    [InlineData("https://example.com/download?id=1")]
    public async Task A_repository_download_that_is_not_a_zip_package_is_refused(string downloadUrl)
    {
        Harness harness = new("Example.Plugin", downloadUrl);

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        harness.OpenedForWrite.Should().BeEmpty();
        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!).Detail.Should().Contain(".zip");
        harness.Installer.Invocations.Should().BeEmpty();
    }

    /// <summary>Sends its body without saying how long it is, as a chunked answer does.</summary>
    private sealed class UnannouncedDownload(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            StreamContent content = new(new MemoryStream(body));
            content.Headers.ContentType = new("application/zip");
            content.Headers.ContentLength = null;

            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = content,
                    RequestMessage = request,
                }
            );
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_package_over_the_download_limit_is_refused_and_not_installed(
        bool announcesItsLength
    )
    {
        Harness harness = new(
            "Example.Plugin",
            download: announcesItsLength switch
            {
                true => new CannedDownload(ZipPackage),
                false => new UnannouncedDownload(ZipPackage),
            },
            limits: new() { MaximumPackageBytes = ZipPackage.Length - 1 }
        );

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!).Detail.Should().Contain("larger than");
        harness.Installer.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_package_of_exactly_the_download_limit_installs()
    {
        Harness harness = new(
            "Example.Plugin",
            download: new UnannouncedDownload(ZipPackage),
            limits: new() { MaximumPackageBytes = ZipPackage.Length }
        );

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        harness.Staged.Should().ContainSingle().Which.ToArray().Should().Equal(ZipPackage);
    }

    private const string MarketplaceRoute =
        "https://api.example.test/api/v1/server/plugins/download";

    /// <summary>Answers the marketplace download route with JSON and the artifact link with the zip.</summary>
    private sealed class MarketplaceTwoStep(HttpStatusCode routeStatus = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(request);

            if (request.RequestUri!.AbsolutePath.EndsWith("/server/plugins/download"))
                return Task.FromResult(
                    new HttpResponseMessage(routeStatus)
                    {
                        Content = new StringContent(
                            "{\"url\":\"https://files.example.test/artifact/abc\"}",
                            System.Text.Encoding.UTF8,
                            "application/json"
                        ),
                        RequestMessage = request,
                    }
                );

            ByteArrayContent content = new(ZipPackage);
            content.Headers.ContentType = new("application/zip");
            return Task.FromResult(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = content,
                    RequestMessage = request,
                }
            );
        }
    }

    [Fact]
    public async Task A_marketplace_download_route_is_called_with_the_owner_token_and_the_artifact_link_is_installed()
    {
        MarketplaceTwoStep handler = new();
        Harness harness = new(
            "Example.Plugin",
            MarketplaceRoute,
            listedByTheOfficialMarketplace: true,
            download: handler,
            ownerToken: "owner-token"
        );

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        handler.Requests.Should().HaveCount(2);
        handler.Requests[0].Headers.Authorization!.ToString().Should().Be("Bearer owner-token");
        handler.Requests[0].RequestUri!.Query.Should().Contain($"plugin={EntryId}");
        handler.Requests[0].RequestUri!.Query.Should().Contain("version=1.0.0");
        handler.Requests[1].RequestUri!.Host.Should().Be("files.example.test");
        handler.Requests[1].Headers.Authorization.Should().BeNull();
        harness.Staged.Should().ContainSingle().Which.ToArray().Should().Equal(ZipPackage);
    }

    [Fact]
    public async Task A_marketplace_download_route_without_an_owner_token_is_not_called()
    {
        MarketplaceTwoStep handler = new();
        Harness harness = new(
            "Example.Plugin",
            MarketplaceRoute,
            listedByTheOfficialMarketplace: true,
            download: handler
        );

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        handler.Requests.Should().BeEmpty();
        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(503);
        harness.Installer.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_refused_marketplace_download_route_installs_nothing()
    {
        MarketplaceTwoStep handler = new(HttpStatusCode.PaymentRequired);
        Harness harness = new(
            "Example.Plugin",
            MarketplaceRoute,
            listedByTheOfficialMarketplace: true,
            download: handler,
            ownerToken: "owner-token"
        );

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(422);
        harness.OpenedForWrite.Should().BeEmpty();
        harness.Installer.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_download_redirected_to_a_sign_in_page_is_refused_before_the_checksum()
    {
        Harness harness = new(
            "Example.Plugin",
            download: new CannedDownload(
                System.Text.Encoding.UTF8.GetBytes(SignInPage),
                "text/html",
                endedOn: "https://example.com/login"
            )
        );

        await ShouldRefuseAsNotAPluginFile(harness);
    }

    [Fact]
    public async Task A_download_that_ends_on_another_host_is_refused()
    {
        Harness harness = new(
            "Example.Plugin",
            download: new CannedDownload(ZipPackage, endedOn: "https://elsewhere.example/a.zip")
        );

        await ShouldRefuseAsNotAPluginFile(harness);
    }

    [Fact]
    public async Task A_web_page_carrying_zip_bytes_is_refused()
    {
        Harness harness = new(
            "Example.Plugin",
            download: new CannedDownload(ZipPackage, "text/html")
        );

        await ShouldRefuseAsNotAPluginFile(harness);
    }

    [Theory]
    [InlineData("<!DOCTYPE html><html></html>")]
    [InlineData("MZ\u0090\u0000\u0003")]
    [InlineData("PK")]
    [InlineData("")]
    public async Task A_download_whose_bytes_are_not_a_zip_archive_is_refused(string body)
    {
        Harness harness = new(
            "Example.Plugin",
            download: new CannedDownload(
                System.Text.Encoding.Latin1.GetBytes(body),
                "application/octet-stream"
            )
        );

        await ShouldRefuseAsNotAPluginFile(harness);
    }

    private sealed class RecordingLogger : ILogger<PluginInstallWrites>
    {
        public List<(LogLevel Level, Exception? Error, string Text)> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Add((logLevel, exception, formatter(state, exception)));
    }

    public static TheoryData<Exception> RefusedInstalls =>
        new()
        {
            new IOException(""),
            new InvalidOperationException(""),
            new HttpRequestException(""),
        };

    [Theory]
    [MemberData(nameof(RefusedInstalls))]
    public async Task A_refused_install_with_an_empty_message_names_the_exception_type(
        Exception failure
    )
    {
        Harness harness = new("Example.Plugin");
        harness
            .Installer.Setup(installer =>
                installer.InstallFromRepositoryAsync(
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<PluginIndexSignature?>(),
                    It.IsAny<bool>(),
                    It.IsAny<PluginRepositoryInfo?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(failure);

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        string detail = ((ProblemDetails)problem.Value!).Detail!;
        detail.Should().Contain(failure.GetType().Name);
        detail.TrimEnd().Should().NotEndWith(":");
    }

    [Fact]
    public async Task A_refused_install_is_logged_as_a_warning_with_the_plugin_and_version()
    {
        RecordingLogger logger = new();
        Harness harness = new("Example.Plugin", logger: logger);
        harness
            .Installer.Setup(installer =>
                installer.InstallFromRepositoryAsync(
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<PluginIndexSignature?>(),
                    It.IsAny<bool>(),
                    It.IsAny<PluginRepositoryInfo?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new IOException("disk full"));

        await harness.Controller.Install(EntryId, version: null, CancellationToken.None);

        (LogLevel Level, Exception? Error, string Text) line = logger
            .Lines.Should()
            .ContainSingle()
            .Subject;
        line.Level.Should().Be(LogLevel.Warning);
        line.Error.Should().BeOfType<IOException>();
        line.Text.Should().Contain(EntryId.ToString()).And.Contain("1.0.0");
    }

    // Before the move to PluginInstallWrites, a staging folder that could not be
    // made was a 422 like every other write failure; it must not become a 500.
    [Fact]
    public async Task A_staging_folder_that_cannot_be_made_is_refused_as_unwritable()
    {
        Harness harness = new("plugin");
        harness
            .Storage.Setup(driver => driver.CreateDirectory(It.IsAny<string>()))
            .Throws(new IOException("disk full"));

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!)
            .Detail.Should()
            .StartWith("The install could not be written:");
        harness.Installer.Invocations.Should().BeEmpty();
    }

    private static async Task ShouldRefuseAsNotAPluginFile(Harness harness)
    {
        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!).Detail.Should().Be("The download was not a plugin file");
        harness.OpenedForWrite.Should().BeEmpty();
        harness.Installer.Invocations.Should().BeEmpty();
        harness.Manager.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Install_OtherRepositoryEntryOfAnOfficialId_IsRefusedBeforeTheDownload()
    {
        PluginRefusal refusal = new(
            PluginRefusalCodes.OfficialIdFromOtherRepository,
            "Example.Plugin",
            "Not installed.",
            "Shadowed.",
            "Remove the other repository.",
            PluginRefusalSeverity.Blocked
        );
        Harness harness = new("Example.Plugin", officialIdRefusal: refusal);

        IActionResult result = await harness.Controller.Install(
            EntryId,
            version: null,
            CancellationToken.None
        );

        ObjectResult problem = result.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(422);
        ((ProblemDetails)problem.Value!)
            .Detail.Should()
            .Contain(PluginRefusalCodes.OfficialIdFromOtherRepository);
        harness.OpenedForWrite.Should().BeEmpty();
        harness.Installer.Invocations.Should().BeEmpty();
    }
}
