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
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Forms;

/// <summary>
/// The fields of a dashboard form and the form itself. A field names its value by its action id;
/// Enter sends every field of the form to the one create route as a body of those names.
/// </summary>
public static class FormFields
{
    public static NMTextField Text(
        string name,
        [ConstantExpected] string label,
        string value = ""
    ) => new NMTextField().WithLabel(Label(label)).WithValue(value).WithAction(name);

    public static NMToggleField Toggle(
        string name,
        [ConstantExpected] string label,
        bool on = false
    ) => new NMToggleField().WithLabel(Label(label)).WithValue(on).WithAction(name);

    public static NMNumberField Number(
        string name,
        [ConstantExpected] string label,
        int value = 0
    ) => new NMNumberField().WithLabel(Label(label)).WithValue(value).WithAction(name);

    public static NMChoiceField Choice(
        string name,
        [ConstantExpected] string label,
        IEnumerable<(string Value, string Label)> options,
        string value = ""
    ) => Chooser(name, label, Options(options), value);

    public static NMChoiceField Choice(
        string name,
        [ConstantExpected] string label,
        IEnumerable<(string Value, Text Label)> options,
        string value = ""
    ) => Chooser(name, label, Options(options), value);

    private static NMChoiceField Chooser(
        string name,
        [ConstantExpected] string label,
        List<ChoiceOption> options,
        string value
    ) =>
        new NMChoiceField()
            .WithLabel(Label(label))
            .WithOptions(options)
            .WithValue(value)
            .WithAction(name);

    /// <summary>A field label: a translation key with an empty values object, as the field labels have always been sent.</summary>
    public static Text Label([ConstantExpected] string label) => new(label, new { });

    /// <summary>The choices of a choice field. Their labels are data and go out as plain strings.</summary>
    public static List<ChoiceOption> Options(IEnumerable<(string Value, string Label)> options) =>
        Options(options.Select(option => (option.Value, Words.Verbatim(option.Label))));

    /// <summary>The choices of a choice field with fixed words: each label is a translation key.</summary>
    public static List<ChoiceOption> Options(IEnumerable<(string Value, Text Label)> options) =>
        [
            .. options.Select(option => new ChoiceOption
            {
                Value = option.Value,
                Label = option.Label,
            }),
        ];

    /// <summary>The forms of one slot, side by side.</summary>
    public static NMContainer Group(params IComponent[] forms) =>
        new NMContainer().WithItems(forms);

    /// <summary>A form scope: the fields, a button named for the form, and the request the values go to on submit or press.</summary>
    public static NMContainer Form(Text title, UiAction submit, params IComponent[] fields) =>
        new NMContainer()
            .WithTitle(title)
            .WithItems([
                .. fields,
                SubmitButton(title, submit),
            ])
            .WithOn(Triggers.Submit, submit);

    /// <summary>The button that sends the form: Enter is not a control a TV remote or a phone has.</summary>
    public static NMButton SubmitButton(Text label, UiAction submit) =>
        new NMButton().WithLabel(label).WithOn(Triggers.Press, submit);

    /// <summary>The text of a required field, or the problem that names it when it is blank.</summary>
    public static string Required(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ServerError(ProblemCatalogue.Request.Malformed, $"{name} is required");

        return value.Trim();
    }

    public static T Required<T>(T? value, string name)
        where T : struct =>
        value ?? throw new ServerError(ProblemCatalogue.Request.Malformed, $"{name} is required");
}
