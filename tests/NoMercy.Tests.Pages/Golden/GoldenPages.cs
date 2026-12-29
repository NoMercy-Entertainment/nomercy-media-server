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

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Viewers;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Tests.Database.Queries.Budget;
using NoMercy.Tests.Pages.Media;

namespace NoMercy.Tests.Pages.Golden;

/// <summary>One real page, built over a seeded database, and the golden file its whole answer is kept in.</summary>
internal sealed record GoldenCase(
    string Area,
    string Route,
    string Name,
    Screen Screen,
    Func<PageController> Page,
    IReadOnlyDictionary<string, object?> Arguments,
    IReadOnlyList<Type> SeedTypes
)
{
    public string File => $"pages/{Area}/{Name}.json";
}

/// <summary>Builds the real pages of the server over a seeded database, and compares their whole answer with a golden file.</summary>
internal static class GoldenPages
{
    private const string UpdateVariable = "NOMERCY_UPDATE_GOLDEN";
    private static readonly Regex RouteParameter = new(
        @"\{(\w+)[^}]*\}",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1)
    );

    public static readonly string[] OwnerRights =
    [
        .. typeof(MediaPermissionKeys)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!),
    ];

    private static readonly DateTimeOffset FixedNow = new(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => FixedNow;
    }

    /// <summary>The page of <typeparamref name="TPage"/> over <paramref name="database"/>, asked as the owner on <paramref name="screen"/>.</summary>
    public static GoldenCase Of<TPage>(
        string area,
        BudgetDatabase database,
        Screen screen = Screen.Desktop,
        string? variant = null,
        Guid? user = null,
        Type[]? seedTypes = null,
        IReadOnlyDictionary<Type, object>? services = null,
        params (string Name, object? Value)[] arguments
    )
        where TPage : PageController
    {
        string route = typeof(TPage).GetCustomAttribute<PageAttribute>()!.Route;

        return new(
            area,
            route,
            NameOf(route, screen, variant),
            screen,
            () => Build<TPage>(database, screen, user ?? BudgetDatabase.Caller, services),
            arguments.ToDictionary(argument => argument.Name, argument => argument.Value),
            seedTypes ?? []
        );
    }

    /// <summary>The page of <typeparamref name="TPage"/> opened with one route value.</summary>
    public static GoldenCase Of<TPage>(
        string area,
        BudgetDatabase database,
        (string Name, object? Value) arguments,
        Screen screen = Screen.Desktop,
        string? variant = null,
        Type[]? seedTypes = null,
        IReadOnlyDictionary<Type, object>? services = null
    )
        where TPage : PageController =>
        Of<TPage>(area, database, screen, variant, null, seedTypes, services, [arguments]);

    private static string NameOf(string route, Screen screen, string? variant)
    {
        string words = RouteParameter
            .Replace(route, match => match.Groups[1].Value)
            .Replace('/', '.');
        string screenName = screen.ToString().ToLowerInvariant();

        return variant switch
        {
            null => $"{words}.{screenName}",
            _ => $"{words}.{variant}.{screenName}",
        };
    }

    private static TPage Build<TPage>(
        BudgetDatabase database,
        Screen screen,
        Guid user,
        IReadOnlyDictionary<Type, object>? services
    )
        where TPage : PageController
    {
        TPage page = (TPage)Make(typeof(TPage), database, user, services);
        page.ControllerContext = PageDatabases.ContextFor(
            screen,
            "en",
            user,
            manager: true,
            OwnerRights
        );

        return page;
    }

    // A real class is built from its constructor; what the page only reads through an interface is a mock that answers nothing.
    private static object Make(
        Type type,
        BudgetDatabase database,
        Guid user,
        IReadOnlyDictionary<Type, object>? services
    )
    {
        if (services?.TryGetValue(type, out object? supplied) == true)
            return supplied;
        if (type == typeof(ViewerContexts))
            return database.Viewing(user, "en");
        if (type == typeof(Viewer))
            return database.Viewing(user, "en").Viewer;
        if (type.IsInstanceOfType(database))
            return database;
        if (type == typeof(IDbContextFactory<QueueContext>))
            return SeededFactories.Queue;
        if (type == typeof(IDbContextFactory<AppDbContext>))
            return SeededFactories.App;
        if (type == typeof(TimeProvider))
            return new FixedTime();
        // Whether a cover file is in the artwork store: every seeded one is.
        if (type == typeof(Func<string, Task<bool>>))
            return (string _) => Task.FromResult(true);
        if (type.IsInterface || type.IsAbstract)
            return Silent(type);

        ConstructorInfo constructor = type.GetConstructors()
            .OrderByDescending(candidate => candidate.GetParameters().Length)
            .First();

        return constructor.Invoke([
            .. constructor
                .GetParameters()
                .Select(parameter =>
                    parameter.HasDefaultValue switch
                    {
                        true => parameter.DefaultValue,
                        false => Make(parameter.ParameterType, database, user, services),
                    }
                ),
        ]);
    }

    private static object Silent(Type type) => BlankAnswers.Silent(type);

    public static async Task<string> Render(GoldenCase golden)
    {
        PageController page = golden.Page();
        page.HttpContext.Request.Path = PathOf(golden);
        page.ControllerContext.RouteData = new(new RouteValueDictionary());

        Dictionary<string, object?> arguments = [];
        foreach ((string name, object? value) in golden.Arguments)
        {
            page.ControllerContext.RouteData.Values[name] = value?.ToString();
            arguments[name] = value;
        }

        PageRenderer renderer = (PageRenderer)
            page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;
        PageAnswer answer = await renderer.WholePage(page, arguments);
        // The words have their own test; a changed text is no change of the page.
        JObject shown = JObject.Parse(RuneJson.Write(answer with { Words = null }));
        ShownWords.AssertInTheTable(page.GetType(), shown);

        return Anonymised(shown.ToString(Formatting.Indented), golden.SeedTypes);
    }

    private static string PathOf(GoldenCase golden) =>
        "/api/v1/"
        + RouteParameter.Replace(golden.Route, match =>
            golden.Arguments.GetValueOrDefault(match.Groups[1].Value)?.ToString() ?? ""
        );

    // Seed ids made with Guid.NewGuid change every run; the golden names them by the seed field instead.
    private static string Anonymised(string json, IReadOnlyList<Type> seedTypes)
    {
        foreach (Type seed in seedTypes)
        {
            foreach (FieldInfo field in seed.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetValue(null) is not Guid id)
                    continue;

                json = json.Replace(
                    id.ToString(),
                    $"<{field.Name}>",
                    StringComparison.OrdinalIgnoreCase
                );
            }
        }

        return NumberedRandomIds(ClockReadingsMasked(json));
    }

    // A seed that stamps DateTime.UtcNow reads the real clock; the fixed clock is days earlier than any such reading.
    private static string ClockReadingsMasked(string json) =>
        UtcTime.Replace(json, match =>
            (
                DateTimeOffset.Parse(match.Value, CultureInfo.InvariantCulture)
                > FixedNow.AddDays(1)
            ) switch
            {
                true => "<now>",
                false => match.Value,
            }
        );

    private static readonly Regex UtcTime = new(
        @"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1)
    );

    // A seed id nobody named (a fresh Guid or Ulid per run) becomes <id-N> by order of first appearance.
    private static string NumberedRandomIds(string json)
    {
        Dictionary<string, string> numbered = new(StringComparer.OrdinalIgnoreCase);

        return RandomId.Replace(json, match =>
        {
            if (!numbered.TryGetValue(match.Value, out string? name))
            {
                name = $"<id-{numbered.Count + 1}>";
                numbered[match.Value] = name;
            }

            return name;
        });
    }

    // The target of a card holds its id after an escaped slash: "%2F".
    private static readonly Regex RandomId = new(
        @"(?:(?<=%2F)|(?<![0-9A-Za-z]))(?:[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}|[0-9][0-9A-HJKMNP-TV-Za-hjkmnp-tv-z]{25})(?![0-9A-Za-z])",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1)
    );

    public static string GoldenPath(string file, [CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, file);

    public static bool Updating => Environment.GetEnvironmentVariable(UpdateVariable) == "1";

    /// <summary>Writes the golden when NOMERCY_UPDATE_GOLDEN=1, then returns what is on disk.</summary>
    public static async Task<string> Golden(GoldenCase golden, string rendered)
    {
        string path = GoldenPath(golden.File);
        if (Updating)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, rendered + "\n");
        }

        return (await File.ReadAllTextAsync(path)).TrimEnd('\n');
    }
}
