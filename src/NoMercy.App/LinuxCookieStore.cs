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

using System.Runtime.InteropServices;

namespace NoMercy.App;

/// <summary>
/// Keeps the Linux app window's cookies in a file. WebKitGTK holds them in memory by default,
/// so the sign-in made in the sign-in window was gone when "Open app" started the app.
/// </summary>
public static class LinuxCookieStore
{
    private const string Gtk = "libgtk-3.so.0";
    private const string GLib = "libglib-2.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";
    private const string WebKit = "libwebkit2gtk-4.1.so.0";

    // WEBKIT_COOKIE_PERSISTENT_STORAGE_SQLITE
    private const int SqliteStorage = 1;

    public static string CookieFile(string browserDataPath) =>
        Path.Combine(browserDataPath, "cookies.sqlite");

    /// <summary>Call on the window's thread right after it is created. False when not on Linux.</summary>
    public static bool Persist(nint gtkWindow, string browserDataPath)
    {
        if (!OperatingSystem.IsLinux() || gtkWindow == IntPtr.Zero)
            return false;

        try
        {
            nint webViewType = webkit_web_view_get_type();
            nint view = FindWebView(gtkWindow, Children, w => IsA(w, webViewType));
            if (view == IntPtr.Zero)
                return false;

            nint context = webkit_web_view_get_context(view);
            nint data = webkit_web_context_get_website_data_manager(context);
            nint cookies = webkit_website_data_manager_get_cookie_manager(data);
            webkit_cookie_manager_set_persistent_storage(
                cookies,
                CookieFile(browserDataPath),
                SqliteStorage
            );
            return true;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    public static nint FindWebView(
        nint root,
        Func<nint, IEnumerable<nint>> children,
        Func<nint, bool> isWebView
    )
    {
        if (isWebView(root))
            return root;

        foreach (nint child in children(root))
        {
            nint found = FindWebView(child, children, isWebView);
            if (found != IntPtr.Zero)
                return found;
        }

        return IntPtr.Zero;
    }

    private static bool IsA(nint instance, nint type) =>
        g_type_check_instance_is_a(instance, type) != 0;

    private static List<nint> Children(nint widget)
    {
        List<nint> result = [];
        if (!IsA(widget, gtk_container_get_type()))
            return result;

        // A GList node is { data, next, prev }.
        nint list = gtk_container_get_children(widget);
        for (nint node = list; node != IntPtr.Zero; node = Marshal.ReadIntPtr(node, IntPtr.Size))
            result.Add(Marshal.ReadIntPtr(node));
        g_list_free(list);

        return result;
    }

    [DllImport(Gtk)]
    private static extern nint gtk_container_get_type();

    [DllImport(Gtk)]
    private static extern nint gtk_container_get_children(nint container);

    [DllImport(GLib)]
    private static extern void g_list_free(nint list);

    [DllImport(GObject)]
    private static extern int g_type_check_instance_is_a(nint instance, nint type);

    [DllImport(WebKit)]
    private static extern nint webkit_web_view_get_type();

    [DllImport(WebKit)]
    private static extern nint webkit_web_view_get_context(nint webView);

    [DllImport(WebKit)]
    private static extern nint webkit_web_context_get_website_data_manager(nint context);

    [DllImport(WebKit)]
    private static extern nint webkit_website_data_manager_get_cookie_manager(nint manager);

    [DllImport(WebKit)]
    private static extern void webkit_cookie_manager_set_persistent_storage(
        nint cookieManager,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filename,
        int storage
    );
}
