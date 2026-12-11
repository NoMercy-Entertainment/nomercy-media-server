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
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using NoMercy.Launcher.Icons;

namespace NoMercy.Launcher.Services;

public enum ServerState
{
    Disconnected,
    Starting,
    Running,
}

/// <summary>Draws the tray icon and the menu icons in the launcher's own look.</summary>
public static class TrayIconFactory
{
    private const int IconSize = 64;
    private const int MenuIconSize = 32;

    // The mark as on the sign-in page: the back shape the accent (Nm-Violet-9), the front the
    // lightest violet (Nm-Violet-12). The tray draws before any window exists, so the token
    // values are written out here.
    private static readonly IBrush MarkAccent = new SolidColorBrush(Color.Parse("#6E56CF"));
    private static readonly IBrush MarkLight = new SolidColorBrush(Color.Parse("#E2DDFE"));
    private static readonly IBrush MenuStroke = new SolidColorBrush(Color.Parse("#B4B4B4"));

    private static readonly Point DotCenter = new(51, 51);

    /// <summary>macOS tints a template icon to the menu bar, like an Android themed icon.</summary>
    public static bool UsesTemplateIcon => OperatingSystem.IsMacOS();

    public static WindowIcon CreateIcon(ServerState state)
    {
        using RenderTargetBitmap bitmap = UsesTemplateIcon switch
        {
            true => DrawMonochrome(),
            false => Draw(state),
        };
        using MemoryStream stream = new();
        bitmap.Save(stream);
        stream.Position = 0;

        return new(stream);
    }

    internal static RenderTargetBitmap Draw(ServerState state)
    {
        RenderTargetBitmap bitmap = new(new PixelSize(IconSize, IconSize));
        using DrawingContext context = bitmap.CreateDrawingContext();

        // No tile: the taskbar shows through. A clear ring keeps the dot apart from the mark.
        Geometry aroundDot = new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(0, 0, IconSize, IconSize)),
            new EllipseGeometry(new Rect(DotCenter.X - 13, DotCenter.Y - 13, 26, 26))
        );
        using (context.PushGeometryClip(aroundDot))
            DrawMark(context);

        context.DrawEllipse(Dot(state), null, DotCenter, 10, 10);

        return bitmap;
    }

    /// <summary>The Android themed-icon glyph in black; the system tints it.</summary>
    internal static RenderTargetBitmap DrawMonochrome()
    {
        RenderTargetBitmap bitmap = new(new PixelSize(IconSize, IconSize));
        using DrawingContext context = bitmap.CreateDrawingContext();
        using DrawingContext.PushedState scaled = context.PushTransform(
            Matrix.CreateScale(IconSize / 24.0, IconSize / 24.0)
        );

        foreach (Geometry path in NoMercyMonochromeMarkData.Paths)
            context.DrawGeometry(Brushes.Black, null, path);

        return bitmap;
    }

    private static void DrawMark(DrawingContext context)
    {
        // The mark is 130 wide and its shapes are centered on y 65; 27 leaves room for the dot.
        const double scale = 54.0 / 130;
        Matrix place =
            Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(5, 27 - 65 * scale);

        using DrawingContext.PushedState placed = context.PushTransform(place);

        context.DrawGeometry(MarkAccent, null, NoMercyMarkData.Back);
        context.DrawGeometry(MarkLight, null, NoMercyMarkData.Front);
    }

    private static IBrush Dot(ServerState state) =>
        new SolidColorBrush(
            Color.Parse(
                state switch
                {
                    ServerState.Running => "#22C55E",
                    ServerState.Starting => "#EAB308",
                    _ => "#EF4444",
                }
            )
        );

    /// <summary>The tray icon's state dot, for the status line of the menu.</summary>
    public static Bitmap CreateStateDot(ServerState state)
    {
        RenderTargetBitmap bitmap = new(new PixelSize(MenuIconSize, MenuIconSize));
        using DrawingContext context = bitmap.CreateDrawingContext();
        context.DrawEllipse(Dot(state), null, new Point(16, 16), 7, 7);

        return bitmap;
    }

    /// <summary>A Moooom icon as a bitmap, because a native menu item takes no vector.</summary>
    public static Bitmap CreateMenuIcon(string name)
    {
        RenderTargetBitmap bitmap = new(new PixelSize(MenuIconSize, MenuIconSize));
        using DrawingContext context = bitmap.CreateDrawingContext();
        using DrawingContext.PushedState scaled = context.PushTransform(
            Matrix.CreateScale(MenuIconSize / 24.0, MenuIconSize / 24.0)
        );

        Pen pen = new(MenuStroke, 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, pen, Geometry.Parse(MoooomIconData.Paths[name]));

        return bitmap;
    }
}
