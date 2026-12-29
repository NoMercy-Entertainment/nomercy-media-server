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

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Viewers;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Changes;
using NoMercy.Pages.Dashboard.Logs;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Pictures;
using NoMercy.Pages.Problems;
using NoMercy.Pages.Texts;
using NoMercy.Realtime.Jobs;
using NoMercy.Realtime.Setup;
using NoMercy.Rune;

namespace NoMercy.Pages.Setup;

/// <summary>The only wiring of the new code: NoMercy.Service calls AddPages and MapPages, nothing else.</summary>
public static class PagesSetup
{
    /// <remarks>The host registers <see cref="PictureOptions"/>: only it knows where the pictures live.</remarks>
    public static IServiceCollection AddPages(this IServiceCollection services)
    {
        services.Configure<MvcOptions>(options => options.Filters.Add(new ServerErrorFilter()));
        services.AddSingleton<IPageTexts, PageTexts>();
        services.AddSingleton<PageProblemReports>();
        services.AddSingleton<PictureRenditions>();
        services.AddSingleton<LibraryViewers>();
        services.AddSingleton<LibraryChange>();
        services.AddSingleton<UserDataChange>();
        services.AddSingleton<IJobListWatcher, JobsListChange>();
        services.AddSingleton<DashboardChanges>();
        services.AddSingleton<LogChange>();
        services.AddSingleton<ILogSource, LoggerLogSource>();
        services.AddScoped<Viewer>(ViewerOf);
        services.AddScoped<ViewerContexts>();
        services.AddScoped<DashboardTableSettings>();
        services.AddScoped<RecommendationsPageSettings>();
        services.AddScoped<EncodingQueries>();
        services.AddScoped<AdminQueries>();
        services.AddScoped<NoMercy.Database.Queries.Dashboard.EncoderQueries>();
        services.AddScoped<NoMercy.Database.Queries.Dashboard.SpecialQueries>();
        services.AddScoped<NoMercy.Database.Queries.Dashboard.VideoFileQueries>();
        services.AddScoped<ActivityFeedReader>();
        services.AddScoped<AdminDetailQueries>();
        services.AddHostedService<ChangeSenders>();

        return services.AddRealtime();
    }

    private static Viewer ViewerOf(IServiceProvider services)
    {
        ClientInfo client = services.GetRequiredService<ClientInfo>();

        return new Viewer(client.Account.UserId(), client.Language, client.Country);
    }

    public static IEndpointRouteBuilder MapPages(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapRealtime().MapPictures();
}
