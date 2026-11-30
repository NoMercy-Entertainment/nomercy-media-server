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

using Avalonia.Controls;
using Avalonia.Input;

namespace NoMercy.Launcher.Views;

public partial class StartupArgumentsView : UserControl
{
    public StartupArgumentsView()
    {
        InitializeComponent();
        FormRows.KeyDown += OnRowsKeyDown;
    }

    // A key left unhandled reaches the page carousel, which then changes the page.
    private void OnRowsKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Up:
                FormRows.LineUp();
                break;
            case Key.Down:
                FormRows.LineDown();
                break;
            case Key.Home:
                FormRows.ScrollToHome();
                break;
            case Key.End:
                FormRows.ScrollToEnd();
                break;
            case Key.Left:
            case Key.Right:
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
