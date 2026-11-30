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
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class LauncherLookRenderTests
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() =>
        HeadlessUnitTestSession.StartNew(typeof(ThemeApp))
    );

    public sealed class ThemeApp : Application
    {
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder
                .Configure<ThemeApp>()
                .UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

        public override void Initialize()
        {
            RequestedThemeVariant = ThemeVariant.Dark;
            Styles.Add(new FluentTheme());
            Resources.MergedDictionaries.Add(
                new Avalonia.Markup.Xaml.Styling.ResourceInclude(
                    new Uri("avares://NoMercyLauncher/")
                )
                {
                    Source = new Uri("avares://NoMercyLauncher/Theme/NmTheme.axaml"),
                }
            );
            Styles.Add(
                new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://NoMercyLauncher/"))
                {
                    Source = new Uri("avares://NoMercyLauncher/Styles/LauncherStyles.axaml"),
                }
            );
        }
    }

    private static T OnUiThread<T>(Func<T> work)
    {
        return Session.Value.Dispatch(work, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static Color Resolve(string key)
    {
        Application
            .Current!.TryGetResource(key, ThemeVariant.Dark, out object? value)
            .Should()
            .BeTrue(key);
        return value switch
        {
            Color color => color,
            ISolidColorBrush brush => brush.Color,
            _ => throw new InvalidOperationException(key + " is " + value?.GetType()),
        };
    }

    public static IEnumerable<object[]> AccentSteps()
    {
        for (int step = 1; step <= 12; step++)
        {
            yield return [$"Nm-Accent-{step}", $"Nm-Violet-{step}"];
            yield return [$"Nm-Accent-A{step}", $"Nm-Violet-A{step}"];
        }

        yield return ["Nm-Accent", "Nm-Violet-9"];
        yield return ["Nm-Accent-Hover", "Nm-Violet-10"];
        yield return ["Nm-Switch-Checked-Bg", "Nm-Violet-9"];
    }

    [Theory]
    [MemberData(nameof(AccentSteps))]
    public void AccentKey_ResolvesToItsVioletTwin(string accent, string violet)
    {
        Color[] colors = OnUiThread(() =>
            new[] { Resolve(accent), Resolve(accent + "-Brush"), Resolve(violet) }
        );

        colors[0].Should().Be(colors[2]);
        colors[1].Should().Be(colors[2]);
    }

    [Fact]
    public void Accent9_IsTheNoMercyViolet()
    {
        OnUiThread(() => Resolve("Nm-Accent-9")).Should().Be(Color.Parse("#6E56CF"));
    }

    [Fact]
    public void Accent_AnyHueLeftIsNotTeal()
    {
        Color[] colors = OnUiThread(() =>
            new[]
            {
                Resolve("Nm-Accent"),
                Resolve("Nm-Accent-11"),
                Resolve("Nm-Accent-Hover"),
                Resolve("Nm-Switch-Checked-Bg"),
            }
        );

        colors.Should().OnlyContain(c => c.B > c.G);
    }

    [Fact]
    public void Card_GlowsVioletAtTheTopRightCornerOnly()
    {
        (Color glow, Color plain) = OnUiThread(() =>
        {
            Border card = new()
            {
                Classes = { "surface" },
                Width = 640,
                Height = 480,
            };
            Window window = new()
            {
                Classes = { "launcher" },
                Content = card,
                Width = 640,
                Height = 480,
            };
            window.Show();
            Bitmap frame = Capture(window, "card");
            return (Pixel(frame, 580, 40), Pixel(frame, 40, 440));
        });

        ((int)glow.B).Should().BeGreaterThan(plain.B + 20);
        ((int)glow.R).Should().BeGreaterThan(plain.R + 10);
        plain.Should().Be(Color.Parse("#151718"));
    }

    [Fact]
    public void PrimaryButton_IsVioletWithWhiteLabel()
    {
        (Color fill, Color label) = OnUiThread(() =>
        {
            Button button = new()
            {
                Classes = { "pill", "primary" },
                Content = "Update now",
                Width = 160,
                Height = 40,
            };
            Window window = new()
            {
                Content = button,
                Width = 200,
                Height = 80,
            };
            window.Show();
            Bitmap frame = Capture(window, "primary-button");
            Color fillPixel = Pixel(frame, 34, 40);
            ContentPresenter presenter = button
                .GetVisualDescendants()
                .OfType<ContentPresenter>()
                .First(p => p.Name == "PART_ContentPresenter");
            return (fillPixel, ((ISolidColorBrush)presenter.Foreground!).Color);
        });

        ((int)fill.B).Should().BeGreaterThan(fill.G + 40);
        ((int)fill.R).Should().BeInRange(0x60, 0x80);
        label.Should().Be(Colors.White);
    }

    private static Bitmap Capture(TopLevel top, string name)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Bitmap frame = top.CaptureRenderedFrame()!;
        string? folder = Environment.GetEnvironmentVariable("NOMERCY_LAUNCHER_SHOTS");
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"));
        }

        return frame;
    }

    private static Color Pixel(Bitmap frame, int x, int y)
    {
        using MemoryStream stream = new();
        frame.Save(stream);
        stream.Position = 0;
        WriteableBitmap decoded = WriteableBitmap.Decode(stream);
        using Avalonia.Platform.ILockedFramebuffer buffer = decoded.Lock();
        byte[] bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(
            buffer.Address + (y * buffer.RowBytes) + (x * 4),
            bytes,
            0,
            4
        );
        return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
            ? Color.FromArgb(bytes[3], bytes[2], bytes[1], bytes[0])
            : Color.FromArgb(bytes[3], bytes[0], bytes[1], bytes[2]);
    }
}
