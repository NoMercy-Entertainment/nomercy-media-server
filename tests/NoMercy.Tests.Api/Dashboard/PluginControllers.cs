using Microsoft.AspNetCore.Http;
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

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>Builds the repository controller and the writes behind it the way the service does, with test doubles at the edges.</summary>
internal static class PluginControllers
{
    public static PluginRepositoryController Repository(
        IPluginRepository repository,
        IPluginManager? manager = null,
        IStorageDriver? storage = null,
        IHttpClientFactory? http = null,
        IPluginRepositoryOrigin? origin = null,
        IPluginRepositoryInstaller? installer = null,
        IAuthTokenStore? tokens = null,
        ILogger<PluginInstallWrites>? logger = null
    ) =>
        new(
            repository,
            manager ?? Mock.Of<IPluginManager>(),
            new PluginRepositoryWrites(repository),
            Installs(repository, storage, http, origin, installer, tokens, logger)
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };

    public static PluginInstallWrites Installs(
        IPluginRepository repository,
        IStorageDriver? storage = null,
        IHttpClientFactory? http = null,
        IPluginRepositoryOrigin? origin = null,
        IPluginRepositoryInstaller? installer = null,
        IAuthTokenStore? tokens = null,
        ILogger<PluginInstallWrites>? logger = null
    ) =>
        new(
            repository,
            storage ?? Mock.Of<IStorageDriver>(),
            http ?? Mock.Of<IHttpClientFactory>(),
            new(new PluginRepositoryCatalogue(repository), Mock.Of<IPluginManifestSource>()),
            origin ?? Mock.Of<IPluginRepositoryOrigin>(),
            installer ?? Mock.Of<IPluginRepositoryInstaller>(),
            tokens,
            logger
        );
}
