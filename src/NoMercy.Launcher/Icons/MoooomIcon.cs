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

using Avalonia;
using Avalonia.Media;

namespace NoMercy.Launcher.Icons;

/// <summary>
/// A Moooom icon by its Moooom name, the same name <c>MoooomIcon</c> takes on web and Android.
/// An unknown name draws nothing, so the word beside it still carries the meaning.
/// </summary>
public sealed class MoooomIcon : Avalonia.Controls.Shapes.Path
{
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<
        MoooomIcon,
        string
    >(nameof(Kind), "");

    /// <summary>The side of the square view box the icon paths are drawn in.</summary>
    private const double ViewBox = 24;

    static MoooomIcon() =>
        KindProperty.Changed.AddClassHandler<MoooomIcon>((icon, _) => icon.Data = Shape(icon.Kind));

    public MoooomIcon()
    {
        // Stretch.Uniform would scale every path to its own bounds, so the path keeps its
        // 24-unit coordinates and the whole box is scaled by size / 24.
        Stretch = Stretch.None;
        RenderTransformOrigin = RelativePoint.TopLeft;
        StrokeThickness = 1.5;
        StrokeLineCap = PenLineCap.Round;
        StrokeJoin = PenLineJoin.Round;
    }

    /// <summary>The Moooom name of the icon.</summary>
    public string Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty && Bounds.Width > 0)
        {
            double scale = Bounds.Width / ViewBox;
            RenderTransform = new ScaleTransform(scale, scale);
        }
    }

    // The Moooom set has no single-line minus; this one follows the cross's 24-unit, 1.5 stroke style.
    private static readonly Dictionary<string, string> LauncherOnly = new()
    {
        ["minimize"] = "M6 12h12",
    };

    private static Geometry? Shape(string kind) =>
        (
            MoooomIconData.Paths.TryGetValue(kind, out string? data)
            || LauncherOnly.TryGetValue(kind, out data)
        ) switch
        {
            true => Geometry.Parse(data),
            false => null,
        };
}
