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

using NoMercy.Authorization;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class ApiControllerRightsTests
{
    private static readonly (string Reason, string[] Actions)[] PlainAuthorizeGroups =
    [
        (
            "The old device socket checks each frame against its own device; it gets a right with the old hubs",
            ["NoMercy.Api.WebSockets.DeviceBusEndpoint.Connect"]
        ),
        (
            "Any signed-in account reads or changes its own data",
            [
                "Devices.ForgetDeviceController.Forget",
                "Devices.RenameDeviceController.Rename",
                "V1.Dashboard.Admin.UsersController.NotificationS",
                "V1.Dashboard.Admin.UsersController.UserNotification",
                "V1.Playlists.UserPlaylistsController.Show",
            ]
        ),
        (
            "The action checks a named Viewer right in its body",
            [
                "V1.Media.UserDataController.Index",
                "V1.Media.UserDataController.ContinueWatching",
                "V1.Media.UserDataController.RemoveContinue",
                "V1.Media.UserDataController.Watched",
                "V1.Media.UserDataController.Favorites",
                "V1.Media.UserDataController.GetWatchHistory",
                "V1.Media.UserDataController.MarkSeen",
                "V1.Media.UserDataController.ClearSeen",
                "V1.Playlists.UserPlaylistsController.Index",
                "V1.SetupController.Libraries",
                "V1.SetupController.Index",
                "V1.Media.CollectionsController.Collections",
                "V1.Media.CollectionsController.Collection",
                "V1.Media.CollectionsController.Available",
                "V1.Media.CollectionsController.Watch",
                "V1.Media.CollectionsController.Like",
                "V1.Media.CollectionsController.AddToWatchList",
                "V1.Media.MoviesController.Movie",
                "V1.Media.MoviesController.Available",
                "V1.Media.MoviesController.Watch",
                "V1.Media.MoviesController.Like",
                "V1.Media.MoviesController.AddToWatchList",
                "V1.Media.TvShowsController.Tv",
                "V1.Media.TvShowsController.Available",
                "V1.Media.TvShowsController.Watch",
                "V1.Media.TvShowsController.Like",
                "V1.Media.TvShowsController.AddToWatchList",
                "V1.Media.TvShowsController.Missing",
                "V1.Media.Subtitles.SubtitlesController.Search",
                "V1.Media.Subtitles.SubtitlesController.Download",
            ]
        ),
        (
            "Client start-up reads before the account has any role",
            ["V1.SetupController.Navigation", "V1.Dashboard.Admin.ServerController.CheckForUpdate"]
        ),
        (
            "Visualizer catalog and personal settings are open to any signed-in account",
            [
                "V1.Visualizers.VisualizersController.List",
                "V1.Visualizers.VisualizersController.GetBundleVersion",
                "V1.Visualizers.VisualizersController.Get",
                "V1.Visualizers.VisualizersController.AddFavorite",
                "V1.Visualizers.VisualizersController.RemoveFavorite",
                "V1.Visualizers.VisualizersController.GetCurrent",
                "V1.Visualizers.VisualizersController.SetCurrent",
                "V1.Visualizers.VisualizersController.ImportDeviceState",
                "V1.Visualizers.VisualizersController.GetTexture",
                "V1.Visualizers.VisualizersController.GetPreview",
            ]
        ),
        (
            "Plugin runtime surface: the plugin host applies the plugin's own grants",
            [
                "V1.Dashboard.Plugins.PluginUiController.Browse",
                "V1.Dashboard.Plugins.PluginUiController.Discover",
                "V1.Dashboard.Plugins.PluginUiController.Translations",
                "V1.Dashboard.Plugins.PluginUiController.View",
                "V1.Dashboard.Plugins.PluginUiController.Submit",
                "V1.Dashboard.Plugins.PluginUserDataController.Export",
                "V1.Dashboard.Plugins.PluginUserDataController.Destroy",
                "V1.Plugins.PluginBasePathController.Info",
                "V1.Plugins.PluginBasePathController.Docs",
                "V1.Plugins.PluginBasePathController.License",
                "V1.Plugins.PluginBasePathController.Permissions",
                "V1.Plugins.PluginBasePathController.Health",
                "V1.Plugins.PluginBasePathController.Update",
                "V1.Plugins.PluginBasePathController.Settings",
                "V1.Plugins.PluginLiveController.Channels",
                "V1.Plugins.PluginLiveController.Guide",
                "V1.Plugins.PluginMediaController.Media",
                "V1.Plugins.PluginSearchController.Search",
            ]
        ),
        (
            "Cast control: the action checks the target device itself",
            [
                "V1.CastProxyController.Proxy",
                "V1.CastTokenController.Mint",
                "V1.CastTokenController.ReceiverSession",
            ]
        ),
    ];

    private static readonly IReadOnlyDictionary<string, string> PlainAuthorize =
        PlainAuthorizeGroups
            .SelectMany(group => group.Actions.Select(action => (Action: action, group.Reason)))
            .ToDictionary(pair => pair.Action, pair => pair.Reason, StringComparer.Ordinal);

    private static bool NamesARight(ApiControllerAction action)
    {
        IReadOnlyList<string> policies = action.Policies;
        if (policies.Count > 0)
            return policies.All(MediaPermissionCatalog.Contains);

        return action.HasAuthorize && PlainAuthorize.ContainsKey(action.Name);
    }

    [Fact]
    public void ControllerScan_FindsTheRoutedActions()
    {
        ApiControllerActions
            .All.Should()
            .Contain(action => action.Name == "V1.Media.MoviesController.DeleteMovie");
        ApiControllerActions
            .All.Should()
            .Contain(action => action.Name == "HealthController.GetLiveness");
    }

    [Fact]
    public void EveryAction_NamesACatalogRight_IsAnonymous_OrIsOnThePlainAuthorizeList()
    {
        List<string> withoutARight = ApiControllerActions
            .All.Where(action => !action.IsAnonymous && !NamesARight(action))
            .Select(action => action.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        withoutARight.Should().BeEmpty();
    }

    [Fact]
    public void NoAction_UsesALegacyPolicy()
    {
        List<string> legacy = ApiControllerActions
            .All.Where(action => action.Policies.Any(LegacyPolicies.All.Contains))
            .Select(action => action.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        legacy.Should().BeEmpty();
    }

    [Fact]
    public void PlainAuthorizeList_NamesOnlyActionsThatAreStillPlain()
    {
        HashSet<string> plainNow = ApiControllerActions
            .All.Where(action =>
                !action.IsAnonymous && action.HasAuthorize && action.Policies.Count == 0
            )
            .Select(action => action.Name)
            .ToHashSet(StringComparer.Ordinal);

        PlainAuthorize.Keys.Where(name => !plainNow.Contains(name)).Should().BeEmpty();
    }
}
