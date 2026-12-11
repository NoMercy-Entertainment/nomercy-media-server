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
using System.Runtime.InteropServices;
using System.Text;

namespace NoMercy.App;

/// <summary>
/// Paints the native window in our color until WebView2 covers it. InfiniFrame 0.62.1
/// paints the Windows theme brush (white in light mode) and ignores SetBackgroundColor.
/// </summary>
public static class HostWindowPaint
{
    private const uint WmEraseBackground = 0x0014;
    private const uint WmPaint = 0x000F;
    private const int GwlpWndProc = -4;
    private const int HookCbt = 5;
    private const int HookCreateWindow = 3;
    private const string NativeWindowClass = "InfiniFrame";

    private delegate IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    // Held in fields: Windows calls these for the window's whole life.
    private static WindowProc? _procedure;
    private static HookProc? _hook;
    private static IntPtr _hookHandle;
    private static string _color = WebViewBackground.HostWindowColor;
    private static IntPtr _original;
    private static IntPtr _brush;

    public static bool PaintsItself(uint message) => message is WmEraseBackground or WmPaint;

    /// <summary>"#RRGGBB" as the Win32 COLORREF, which stores blue first.</summary>
    public static uint ToColorRef(string hex)
    {
        uint rgb = uint.Parse(
            hex.TrimStart('#'),
            NumberStyles.HexNumber,
            CultureInfo.InvariantCulture
        );
        return ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
    }

    public static bool AttachesAt(int hookCode, string windowClass) =>
        hookCode == HookCreateWindow && windowClass == NativeWindowClass;

    /// <summary>InfiniFrame's constructor shows and paints the window before OnWindowCreated runs.</summary>
    public static void AttachOnCreate(string hexColor)
    {
        if (!OperatingSystem.IsWindows() || _hook is not null)
            return;

        _color = hexColor;
        _hook = OnHook;
        _hookHandle = SetWindowsHookEx(HookCbt, _hook, IntPtr.Zero, GetCurrentThreadId());
    }

    private static IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code == HookCreateWindow)
        {
            StringBuilder name = new(64);
            GetClassName(wParam, name, name.Capacity);
            if (AttachesAt(code, name.ToString()))
            {
                Attach(wParam, _color);
                UnhookWindowsHookEx(_hookHandle);
            }
        }

        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    public static void Attach(IntPtr hwnd, string hexColor)
    {
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero || _procedure is not null)
            return;

        _brush = CreateSolidBrush(ToColorRef(hexColor));
        _procedure = Paint;
        _original = SetWindowLongPtr(
            hwnd,
            GwlpWndProc,
            Marshal.GetFunctionPointerForDelegate(_procedure)
        );
    }

    private static IntPtr Paint(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (!PaintsItself(message))
            return CallWindowProc(_original, hwnd, message, wParam, lParam);

        if (message == WmEraseBackground)
        {
            GetClientRect(hwnd, out Rect client);
            FillRect(wParam, ref client, _brush);
            return 1;
        }

        IntPtr dc = BeginPaint(hwnd, out PaintStruct paint);
        FillRect(dc, ref paint.Area, _brush);
        EndPaint(hwnd, ref paint);
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintStruct
    {
        public IntPtr Dc;
        public int Erase;
        public Rect Area;
        public int Restore;
        public int IncUpdate;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] Reserved;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProc(
        IntPtr previous,
        IntPtr hwnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam
    );

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr dc, ref Rect rect, IntPtr brush);

    [DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr hwnd, out PaintStruct paint);

    [DllImport("user32.dll")]
    private static extern bool EndPaint(IntPtr hwnd, ref PaintStruct paint);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint color);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
    private static extern IntPtr SetWindowsHookEx(
        int hookType,
        HookProc procedure,
        IntPtr module,
        uint threadId
    );

    [DllImport("user32.dll")]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(
        IntPtr hook,
        int code,
        IntPtr wParam,
        IntPtr lParam
    );

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int capacity);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
