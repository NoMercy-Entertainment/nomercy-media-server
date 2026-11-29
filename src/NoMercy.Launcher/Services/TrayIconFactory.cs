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

    // The launcher surface, so the white mark reads on a light and on a dark taskbar.
    private static readonly IBrush Tile = new SolidColorBrush(Color.Parse("#161616"));
    private static readonly IBrush Mark = Brushes.White;
    private static readonly IBrush MenuStroke = new SolidColorBrush(Color.Parse("#B4B4B4"));

    public static WindowIcon CreateIcon(ServerState state)
    {
        using RenderTargetBitmap bitmap = Draw(state);
        using MemoryStream stream = new();
        bitmap.Save(stream);
        stream.Position = 0;

        return new(stream);
    }

    internal static RenderTargetBitmap Draw(ServerState state)
    {
        RenderTargetBitmap bitmap = new(new PixelSize(IconSize, IconSize));
        using DrawingContext context = bitmap.CreateDrawingContext();

        context.DrawRectangle(Tile, null, new RoundedRect(new Rect(0, 0, IconSize, IconSize), 14));
        DrawMark(context);

        // A dark ring keeps the dot apart from the mark under it.
        context.DrawEllipse(Tile, null, new Point(51, 51), 13, 13);
        context.DrawEllipse(Dot(state), null, new Point(51, 51), 10, 10);

        return bitmap;
    }

    private static void DrawMark(DrawingContext context)
    {
        // The mark is 130 wide and its shapes are centered on y 65; 27 leaves room for the dot.
        const double scale = 54.0 / 130;
        Matrix place =
            Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(5, 27 - 65 * scale);

        using DrawingContext.PushedState placed = context.PushTransform(place);

        using (context.PushOpacity(0.55))
            context.DrawGeometry(Mark, null, NoMercyMarkData.Back);

        context.DrawGeometry(Mark, null, NoMercyMarkData.Front);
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
