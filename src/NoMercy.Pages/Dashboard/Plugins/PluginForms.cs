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

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

/// <summary>The forms of the plugin pages: fields a client reads from the page, sent to the page's own write routes.</summary>
public static class PluginForms
{
    public const string PluginField = "pluginId";

    /// <summary>A form: Enter in any field sends every field, by name, to <paramref name="address"/>.</summary>
    public static NMContainer Form(string id, string address, params IComponent[] fields) =>
        new NMContainer().WithItems(fields).WithOn(Triggers.Submit, Post(id, address));

    public static UiAction Post(string id, string address) =>
        UiActions.Request(id, HttpMethod.Post, new Uri(address, UriKind.Relative));

    public static NMButton Button(Text label, string id, string address) =>
        new NMButton().WithLabel(label).WithOn(Triggers.Press, Post(id, address));

    public static NMTextField TextField(
        string name,
        [ConstantExpected] string label,
        bool required,
        string? type = null
    ) =>
        new NMTextField()
            .WithLabel(FormFields.Label(label))
            .AsField(name, string.Empty, rule => rule with { Required = required, Type = type });

    public static NMChoiceField PluginChoice(IEnumerable<(Ulid Id, string Name)> plugins) =>
        new NMChoiceField()
            .WithLabel(FormFields.Label("common.plugin"))
            .WithOptions(
                FormFields.Options(plugins.Select(plugin => (plugin.Id.ToString(), plugin.Name)))
            )
            .AsField(PluginField, null, rule => rule with { Required = true });

    /// <summary>A field the form needs is missing: 400, as a row action with no value.</summary>
    public static string Needed(string? value) => RowKeys.ValueOf(value);

    public static Ulid PluginOf(string? value) => RowKeys.UlidOf(Needed(value));

    /// <summary>A number a text field sent: missing is 400, not a number is 422.</summary>
    public static TNumber NumberOf<TNumber>(string? value)
        where TNumber : IParsable<TNumber> =>
        TNumber.TryParse(Needed(value), CultureInfo.InvariantCulture, out TNumber? number) switch
        {
            true => number,
            false => throw Invalid("That is not a number"),
        };

    public static ServerError Invalid(string detail) =>
        new(ProblemCatalogue.Request.Invalid, detail);
}
