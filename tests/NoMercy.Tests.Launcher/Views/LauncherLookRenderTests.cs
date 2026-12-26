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
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

// Avalonia has one UI thread per process. LauncherTestFramework takes it for these tests before any other runs.
[CollectionDefinition(CollectionName, DisableParallelization = true)]
[Collection(CollectionName)]
public sealed class LauncherLookRenderTests
{
    private const string CollectionName = "LauncherLook";

    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() =>
        HeadlessUnitTestSession.StartNew(typeof(ThemeApp), AvaloniaTestIsolationLevel.PerAssembly)
    );

    internal static void TakeUiThread() => OnUiThread(() => true);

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

    // The tests share one UI thread: a window left open keeps drawing and slows every test after it.
    private static T OnUiThread<T>(Func<T> work)
    {
        return Session
            .Value.Dispatch(() => ClosingItsWindows(work), CancellationToken.None)
            .GetAwaiter()
            .GetResult();
    }

    private static T ClosingItsWindows<T>(Func<T> work)
    {
        List<Window> opened = [];
        using IDisposable opening = Window.WindowOpenedEvent.AddClassHandler<Window>(
            (window, _) => opened.Add(window)
        );

        try
        {
            return work();
        }
        finally
        {
            opened.ForEach(window => window.Close());
        }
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
            yield return
            [
                $"Nm-Accent-{step}",
                $"Nm-Violet-{step}",
            ];
            yield return
            [
                $"Nm-Accent-A{step}",
                $"Nm-Violet-A{step}",
            ];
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
            new[]
            {
                Resolve(accent),
                Resolve(accent + "-Brush"),
                Resolve(violet),
            }
        );

        colors[0].Should().Be(colors[2]);
        colors[1].Should().Be(colors[2]);
    }

    // The log viewer and the tray post from background threads while these tests draw.
    [Fact]
    public async Task PostsFromAnotherThread_LeaveTheUiThreadWhereItIs()
    {
        for (int draw = 0; draw < 20; draw++)
        {
            await Task.Run(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { }));
            OnUiThread(() => Resolve("Nm-Accent-9")).Should().Be(Color.Parse("#6E56CF"));
        }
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
        // Away from the glow and below the wash, the card is its own color: Nm-Violet-1.
        plain.Should().Be(Color.Parse("#14121F"));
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

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return (value <= 0.04045) switch
            {
                true => value / 12.92,
                false => Math.Pow((value + 0.055) / 1.055, 2.4),
            };
        }

        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
    }

    private static double Contrast(Color first, Color second)
    {
        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static (double Brightest, double Mean) ButtonFill(bool hover)
    {
        return OnUiThread(() =>
        {
            Button button = new()
            {
                Classes = { "pill", "primary" },
                Content = "Update now",
                Width = 160,
                Height = 40,
            };
            ((IPseudoClasses)button.Classes).Set(":pointerover", hover);
            Window window = new()
            {
                Content = button,
                Width = 200,
                Height = 80,
            };
            window.Show();
            Bitmap frame = Capture(
                window,
                hover switch
                {
                    true => "primary-button-hover",
                    false => "primary-button-rest",
                }
            );
            Color[] fills = Region(frame, 30, 24, 36, 56);
            return (fills.Max(Luminance), fills.Average(Luminance));
        });
    }

    [Fact]
    public void PrimaryButton_Hover_KeepsWhiteTextAtAaOnTheBrightestPixel()
    {
        (double brightest, double _) = ButtonFill(hover: true);

        ((1.05 / (brightest + 0.05))).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void PrimaryButton_Hover_IsLiftedAboveRest()
    {
        (double _, double rest) = ButtonFill(hover: false);
        (double _, double hover) = ButtonFill(hover: true);

        hover.Should().BeGreaterThan(rest);
    }

    // Controls that paint their own fill under their text; their contrast is tested on that fill.
    private static readonly Type[] OwnFill =
    [
        typeof(Button),
        typeof(ToggleSwitch),
        typeof(TextBox),
        typeof(ComboBox),
        typeof(ListBoxItem),
    ];

    // WCAG 1.4.3 as the user meets it: every text on every page against the brightest backdrop
    // pixel under it (glow, wash and grain included); 4.5:1, or 3:1 for large text.
    [Fact]
    public void MainWindow_EveryTextKeepsAaOverTheBackdropUnderIt()
    {
        NoMercy.Launcher.Services.ServerConnection connection = new(
            "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
        );
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            connection,
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        const int width = 900;
        const int height = 640;

        int checkedTexts = 0;
        List<string> failures = OnUiThread(() =>
        {
            // The bare card, the same size: what lies under every line of text.
            Window backdropWindow = new()
            {
                Classes = { "launcher" },
                Content = new Border
                {
                    Classes = { "surface" },
                    Child = new Border { Classes = { "surface-noise" } },
                },
                Width = width,
                Height = height,
            };
            backdropWindow.Show();
            Bitmap backdrop = Capture(backdropWindow, "card-with-noise");
            backdropWindow.Close();

            NoMercy.Launcher.Views.MainWindow window = new(viewModel)
            {
                Width = width,
                Height = height,
            };
            window.Show();
            List<string> found = [];
            for (int page = 0; page < 4; page++)
            {
                viewModel.SelectedTabIndex = page;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                foreach (TextBlock text in window.GetVisualDescendants().OfType<TextBlock>())
                {
                    if (
                        !text.IsEffectivelyVisible
                        || string.IsNullOrWhiteSpace(text.Text)
                        || text.Opacity == 0
                        || text.Bounds.Width < 1
                        || text.GetVisualAncestors()
                            .Any(a => OwnFill.Any(t => t.IsInstanceOfType(a)))
                        || text.Foreground is not ISolidColorBrush brush
                    )
                        continue;

                    Point? origin = text.TranslatePoint(new Point(0, 0), window);
                    if (origin is null)
                        continue;

                    int x0 = Math.Clamp((int)origin.Value.X, 0, width - 1);
                    int y0 = Math.Clamp((int)origin.Value.Y, 0, height - 1);
                    int x1 = Math.Clamp((int)(origin.Value.X + text.Bounds.Width), x0 + 1, width);
                    int y1 = Math.Clamp((int)(origin.Value.Y + text.Bounds.Height), y0 + 1, height);
                    Color under = Region(backdrop, x0, y0, x1, y1).MaxBy(Luminance);

                    bool large =
                        text.FontSize >= 24
                        || (text.FontSize >= 18.66 && text.FontWeight >= FontWeight.Bold);
                    double needed = large switch
                    {
                        true => 3.0,
                        false => 4.5,
                    };
                    checkedTexts++;
                    double ratio = Contrast(Over(brush.Color, under), under);
                    if (ratio < needed)
                        found.Add($"page {page} \"{text.Text}\": {ratio:0.00}:1, needs {needed}:1");
                }
            }

            window.Close();
            return found;
        });

        checkedTexts.Should().BeGreaterThan(20, "the four pages hold labels, values and help text");
        failures.Should().BeEmpty();
    }

    // A text color with alpha, laid over the backdrop the way the renderer does.
    private static Color Over(Color top, Color under)
    {
        double a = top.A / 255.0;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    [Fact]
    public void MainWindow_EveryPageRendersOnTheVioletCard()
    {
        // A pipe name no server answers, so the window shows the stopped state and talks to nobody.
        NoMercy.Launcher.Services.ServerConnection connection = new(
            "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
        );
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            connection,
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        string[] pages = ["server", "settings", "startup", "logs"];

        Color[] railAccents = OnUiThread<Color[]>(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            List<Color> accents = [];
            for (int index = 0; index < pages.Length; index++)
            {
                viewModel.SelectedTabIndex = index;
                Bitmap frame = Capture(window, "page-" + pages[index]);
                accents.Add(Region(frame, 16, 16, 260, 400).MaxBy(c => (int)c.B - c.G)!);
            }

            window.Close();
            return [.. accents];
        });

        // The selected rail item carries the accent: on every page the rail holds a violet pixel.
        railAccents.Should().OnlyContain(c => c.B > c.G + 40 && c.R > c.G);
    }

    [Theory]
    [InlineData("Light", true)]
    [InlineData("Dark", false)]
    public void MainWindow_FollowsTheThemeVariant_OnEveryPage(string variant, bool light)
    {
        NoMercy.Launcher.Services.ServerConnection connection = new(
            "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
        );
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            connection,
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        string[] pages = ["server", "settings", "startup", "logs"];

        double[] brightness = OnUiThread<double[]>(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.RequestedThemeVariant = light switch
            {
                true => ThemeVariant.Light,
                false => ThemeVariant.Dark,
            };
            window.Show();
            List<double> seen = [];
            for (int index = 0; index < pages.Length; index++)
            {
                viewModel.SelectedTabIndex = index;
                Bitmap frame = Capture(window, $"page-{pages[index]}-{variant.ToLowerInvariant()}");
                Color[] surface = Region(frame, 600, 300, 880, 560);
                seen.Add(surface.Average(c => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255));
            }

            window.Close();
            return [.. seen];
        });

        if (light)
            brightness
                .Should()
                .OnlyContain(b => b > 0.7, "the light look is a pale surface on every page");
        else
            brightness
                .Should()
                .OnlyContain(b => b < 0.3, "the dark look is a dark surface on every page");
    }

    // Violet: blue well above green and red above green, as every Nm-Violet step is.
    private static bool IsViolet(Color c) => c.B > c.G + 40 && c.R > c.G;

    [Fact]
    public void Logo_IsTheVioletMarkOfTheSignInPage()
    {
        Color[] pixels = OnUiThread<Color[]>(() =>
        {
            Window window = new()
            {
                Classes = { "launcher" },
                Content = new NoMercy.Launcher.NoMercyMark { Width = 130, Height = 130 },
                Width = 130,
                Height = 130,
            };
            window.Show();
            return Region(Capture(window, "logo"), 0, 0, 130, 130);
        });

        // The back shape carries the accent, the front shape the lightest violet.
        pixels.Should().Contain(c => IsViolet(c) && c.R < 140, "the back shape is Nm-Violet-9");
        pixels.Should().Contain(c => c.R > 200 && c.B > 240, "the front shape is Nm-Violet-12");
    }

    [Fact]
    public void TrayIcon_IsTheVioletMarkWithoutATile()
    {
        Color[] corners = OnUiThread<Color[]>(() =>
        {
            Bitmap icon = NoMercy.Launcher.Services.TrayIconFactory.Draw(
                NoMercy.Launcher.Services.ServerState.Running
            );
            // The straight left and bottom edges, clear of the mark and the dot.
            return
            [
                .. Region(icon, 0, 28, 3, 36),
                .. Region(icon, 20, 61, 30, 64),
            ];
        });

        // The taskbar shows through: no backdrop behind the mark (decision 2026-12-06).
        corners.Should().OnlyContain(c => c.A == 0, "the tray icon has no tile");
    }

    [Fact]
    public void TrayIcon_Monochrome_IsTheAndroidGlyphInOneColor()
    {
        Color[] pixels = OnUiThread<Color[]>(() =>
        {
            Bitmap icon = NoMercy.Launcher.Services.TrayIconFactory.DrawMonochrome();
            return Region(icon, 0, 0, 64, 64);
        });

        Color[] ink = pixels.Where(c => c.A > 200).ToArray();
        ink.Should().NotBeEmpty("the glyph is drawn");
        ink.Should()
            .OnlyContain(c => c.R < 20 && c.G < 20 && c.B < 20, "the system tints one color");
    }

    [Fact]
    public void TrayIcon_IsTheVioletMark()
    {
        Color[] pixels = OnUiThread<Color[]>(() =>
        {
            Bitmap icon = NoMercy.Launcher.Services.TrayIconFactory.Draw(
                NoMercy.Launcher.Services.ServerState.Running
            );
            string? folder = Environment.GetEnvironmentVariable("NOMERCY_LAUNCHER_SHOTS");
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
                icon.Save(Path.Combine(folder, "tray-icon.png"));
            }

            return Region(icon, 0, 0, 64, 40);
        });

        pixels.Should().Contain(c => IsViolet(c) && c.R < 140, "the back shape is Nm-Violet-9");
        pixels.Should().Contain(c => c.R > 200 && c.B > 240, "the front shape is Nm-Violet-12");
        pixels
            .Should()
            .NotContain(c => c.R > 245 && c.G > 245 && c.B > 245, "no white mark is left");
    }

    [Fact]
    public void BootDialog_SignInOpen_LongLinkWrapsInsideTheCard()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        string longLink = "https://auth.example.test/realms/nomercy/device/" + new string('a', 40);

        (Rect link, Rect card, int lines) = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            viewModel.ServerControlViewModel.SignIn.ApplyStatus(
                new()
                {
                    SignIn = new()
                    {
                        State = "open",
                        UserCode = "ABCD-1234",
                        VerificationUri = longLink,
                        VerificationUriComplete = longLink + "?user_code=ABCD-1234",
                    },
                    Steps = RealBootStages.Upto(8),
                }
            );
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Capture(window, "dialog-signin-long-link");
            TextBlock text = InDialog(window)
                .OfType<TextBlock>()
                .First(t => t.Name == "SignInLink");
            Control dialogCard = InDialog(window)
                .OfType<Control>()
                .First(c => c.Name == "BootDialogCard");
            Rect linkBox = text.TranslatePoint(new Point(0, 0), window) switch
            {
                { } origin => new Rect(origin, text.Bounds.Size),
                _ => default,
            };
            Rect cardBox = new(
                dialogCard.TranslatePoint(new Point(0, 0), window)!.Value,
                dialogCard.Bounds.Size
            );
            return (linkBox, cardBox, (int)Math.Round(text.Bounds.Height / text.FontSize));
        });

        card.Contains(link)
            .Should()
            .BeTrue("the link stays inside the card: link {0}, card {1}", link, card);
        lines.Should().BeGreaterThan(1, "a link wider than the card wraps onto more lines");
    }

    [Fact]
    public void ServerPage_HoldsStartStopAndRestart_AndTheBottomBarDoesNot()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        string[] names = ["StartButton", "StopButton", "RestartButton"];

        (string[] onPage, string[] inBottomBar) = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            List<Button> buttons = [.. window.GetVisualDescendants().OfType<Button>()];
            Button quit = buttons.First(b => b.Name == "QuitButton");
            Visual bottomBar = quit.GetVisualParent()!;
            return (
                buttons
                    .Where(b =>
                        names.Contains(b.Name)
                        && b.GetVisualAncestors()
                            .OfType<NoMercy.Launcher.Views.ServerControlView>()
                            .Any()
                    )
                    .Select(b => b.Name!)
                    .ToArray(),
                bottomBar
                    .GetVisualDescendants()
                    .OfType<Button>()
                    .Select(b => b.Name ?? string.Empty)
                    .Where(n => names.Contains(n))
                    .ToArray()
            );
        });

        onPage.Should().BeEquivalentTo(names);
        inBottomBar.Should().BeEmpty();
    }

    [Fact]
    public void BootDialog_Card_HasTheSameSurfaceAsTheMainWindow()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;

        (Color mainSurface, Color dialogCard, bool dialogWasHidden) = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            bool hidden = !InDialog(window)
                .First(c => c is Control { Name: "BootDialogCard" })
                .IsEffectivelyVisible;
            Bitmap main = Capture(window, "surface-main");
            Color mainPixel = Pixel(main, 450, 20);

            viewModel.ServerControlViewModel.SignIn.ApplyStatus(
                new()
                {
                    SignIn = new() { State = "none" },
                    Steps = RealBootStages.Upto(8),
                }
            );
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Control card = InDialog(window)
                .OfType<Control>()
                .First(c => c.Name == "BootDialogCard");
            Point origin = card.TranslatePoint(new Point(), window)!.Value;
            Bitmap open = Capture(window, "surface-dialog");
            return (mainPixel, Pixel(open, 450, (int)origin.Y + 3), hidden);
        });

        dialogWasHidden.Should().BeTrue();
        ((int)dialogCard.R).Should().BeCloseTo(mainSurface.R, 12);
        ((int)dialogCard.G).Should().BeCloseTo(mainSurface.G, 12);
        ((int)dialogCard.B).Should().BeCloseTo(mainSurface.B, 12);
    }

    [Fact]
    public void BootDialog_SignInStates_ShowCodeQrAndOnePrimaryAction()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        (string State, string? Code)[] states =
        [
            ("none", null),
            ("open", "ABCD-1234"),
            ("expired", null),
        ];

        List<string> summary = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            List<string> lines = [];
            foreach ((string state, string? code) in states)
            {
                viewModel.ServerControlViewModel.SignIn.ApplyStatus(
                    new()
                    {
                        SignIn = new()
                        {
                            State = state,
                            UserCode = code,
                            VerificationUri = code switch
                            {
                                null => null,
                                _ => "https://auth.example.test/device",
                            },
                            VerificationUriComplete = code switch
                            {
                                null => null,
                                _ => "https://auth.example.test/device?user_code=" + code,
                            },
                        },
                        Steps = RealBootStages.Upto(8),
                    }
                );
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Capture(window, "dialog-signin-" + state);
                Control card = InDialog(window)
                    .OfType<Control>()
                    .First(c => c.Name == "BootDialogCard");
                bool qr = InDialog(window)
                    .OfType<Image>()
                    .Any(i => i.Name == "SignInQr" && i.IsEffectivelyVisible);
                List<Button> buttons =
                [
                    .. InDialog(window).OfType<Button>().Where(b => b.IsEffectivelyVisible),
                ];
                string texts = string.Join(
                    "|",
                    InDialog(window)
                        .OfType<TextBlock>()
                        .Where(t => t.IsEffectivelyVisible)
                        .Select(t => t.Text)
                );
                string solid = card switch
                {
                    Border { Background: IBrush { Opacity: 1 } } => "solid",
                    _ => "not-solid",
                };
                lines.Add(
                    $"{state};{texts};{string.Join("|", buttons.Select(b => b.Content))};{buttons.Count(b => b.Classes.Contains("primary"))};{qr};{solid};{card.Bounds.Y};{card.Bounds.Width}"
                );
            }

            return lines;
        });

        string[][] rows = summary.Select(l => l.Split(';')).ToArray();
        rows.Should()
            .OnlyContain(r => r[3] == "1" && r[5] == "solid", "one primary action, solid card");
        rows.Select(r => r[2])
            .Should()
            .Equal("Signing in…", "Open in browser", "Sign in with NoMercy");
        rows.Should()
            .OnlyContain(
                r => r[1].StartsWith("Starting NoMercy MediaServer|"),
                "the title comes first"
            );
        rows.Should()
            .OnlyContain(
                r => r[1].Contains("Database updated") && r[1].Contains("Sign-in checked"),
                "the stages always show, done ones in the past tense"
            );
        rows.Select(r => r[6]).Distinct().Should().HaveCount(1, "the card keeps one top");
        rows.Select(r => r[7]).Distinct().Should().HaveCount(1, "the card keeps one width");
        rows[0][1].Should().Contain("Sign in to start using this server.");
        rows[0][4].Should().Be("False");
        rows[1]
            [1]
            .Should()
            .Contain("ABCD-1234")
            .And.Contain("or use your phone")
            .And.Contain("https://auth.example.test/device");
        rows[1][4].Should().Be("True");
        rows[2][1].Should().Contain("The code expired. Get a new one.");
        rows[2][4].Should().Be("False");
    }

    [Fact]
    public void BootDialog_OneColumn_WidensForSignIn_AndShrinksBack()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        NoMercy.Launcher.ViewModels.SignInViewModel signIn = viewModel
            .ServerControlViewModel
            .SignIn;
        using CancellationTokenSource stop = new();

        List<string> rows = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            List<string> lines = [];

            void Settle(int ticks) => SettleTransitions(ticks);

            void Shot(string name)
            {
                Capture(window, "l1q-" + name);
                Border card = InDialog(window)
                    .OfType<Border>()
                    .First(c => c.Name == "BootDialogCard");
                int surfacePixels = card.IsEffectivelyVisible switch
                {
                    true => (int)card.Bounds.Width,
                    false => 0,
                };
                bool right = InDialog(window)
                    .OfType<Control>()
                    .First(c => c.Name == "BootRightColumn")
                    .IsEffectivelyVisible;
                Button button = InDialog(window)
                    .OfType<Button>()
                    .First(b => b.Name == "SignInButton");
                bool error = InDialog(window)
                    .OfType<TextBlock>()
                    .First(t => t.Name == "SignInError")
                    .IsEffectivelyVisible;
                lines.Add(
                    $"{name};{surfacePixels};{right};{button.Content};{button.IsEnabled};{error}"
                );
            }

            NoMercy.Launcher.Models.BootStatus Status(string state, int done, bool ready) =>
                new()
                {
                    SignIn = new() { State = state, Ready = ready },
                    Steps = RealBootStages.Upto(done),
                };

            signIn.ApplyStatus(Status("none", 4, false));
            Settle(40);
            Shot("1-booting");
            signIn.ApplyStatus(Status("none", 8, false));
            Border probe = InDialog(window).OfType<Border>().First(c => c.Name == "BootDialogCard");
            // Headless time follows the wall clock, so the mid frame is sampled from MaxWidth.
            List<double> widths = [probe.MaxWidth];
            for (int t = 1; t <= 4; t++)
            {
                Settle(1);
                widths.Add(probe.MaxWidth);
            }
            lines.Add("maxwidth;" + string.Join(",", widths.Select(w => w.ToString("0"))));
            Shot("2-after-swap");
            Settle(40);
            Shot("3-preparing");
            signIn.ApplyStatus(Status("none", 8, true));
            Settle(2);
            Shot("4-ready");
            _ = signIn.SignInAsync(stop.Token);
            Settle(2);
            Shot("5-busy");
            DateTime deadline = DateTime.UtcNow.AddSeconds(15);
            while (!signIn.ShowSignInError && DateTime.UtcNow < deadline)
                Settle(1);
            Shot("6-error");
            stop.Cancel();
            signIn.ApplyStatus(Status("signed_in", 9, true));
            Settle(40);
            Shot("7-signed-in");
            return lines;
        });

        string? folder = Environment.GetEnvironmentVariable("NOMERCY_LAUNCHER_SHOTS");
        if (!string.IsNullOrEmpty(folder))
            File.WriteAllLines(Path.Combine(folder, "l1q-measure.txt"), rows);
        double[] samples = [.. rows[1].Split(';')[1].Split(',').Select(double.Parse)];
        string[][] r = [.. rows.Where(l => !l.StartsWith("maxwidth;")).Select(l => l.Split(';'))];
        int narrow = int.Parse(r[0][1]);
        int wide = int.Parse(r[2][1]);
        (r[0][2], r[2][2], r[6][2])
            .Should()
            .Be(("False", "True", "False"), "one, two, then one column");
        wide.Should().BeGreaterThan(narrow + 200, "the card widens for sign-in");
        samples[0].Should().Be(346, "the widen starts from the one-column width");
        samples.Should().Contain(w => w > 346 && w < 640, "the width animates between the two");
        int.Parse(r[6][1]).Should().Be(narrow, "the card shrinks back");
        (r[2][3], r[2][4]).Should().Be(("Preparing sign-in…", "False"));
        (r[3][3], r[3][4])
            .Should()
            .Be(("Signing in…", "False"), "the sign-in starts itself once the server is ready");
        (r[4][3], r[4][4]).Should().Be(("Signing in…", "False"));
        r[5][5].Should().Be("True", "a call the server does not answer is shown");
    }

    [Fact]
    public void BootDialog_RadiiAreConcentric_AndTheQrDecodesToTheVerificationUrl()
    {
        const string url = "https://auth.example.test/device?user_code=ABCD-1234";
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;

        (double Outer, double Padding, double Inner, bool[,] Grid) shown = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            viewModel.ServerControlViewModel.SignIn.Apply(
                new()
                {
                    State = "open",
                    UserCode = "ABCD-1234",
                    VerificationUri = "https://auth.example.test/device",
                    VerificationUriComplete = url,
                }
            );
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Border card = InDialog(window).OfType<Border>().First(c => c.Name == "BootDialogCard");
            Border tile = InDialog(window).OfType<Border>().First(c => c.Name == "SignInQrTile");
            Image image = InDialog(window).OfType<Image>().First(i => i.Name == "SignInQr");
            using MemoryStream png = new(NoMercy.Launcher.Services.QrPng.Create(url));
            Bitmap decoded = new(png);
            int modules = (decoded.PixelSize.Width / QrPixelsPerModule) - 8;
            bool[,] grid = new bool[modules, modules];
            // The PNG is 8-bit gray; redraw it as BGRA so the pixel reader accepts it.
            int side = decoded.PixelSize.Width;
            using RenderTargetBitmap redrawn = new(decoded.PixelSize);
            using (DrawingContext context = redrawn.CreateDrawingContext())
                context.DrawImage(decoded, new Rect(0, 0, side, side));
            Color[] pixels = Region(redrawn, 0, 0, side, side);
            for (int row = 0; row < modules; row++)
            for (int column = 0; column < modules; column++)
            {
                int x = ((column + 4) * QrPixelsPerModule) + (QrPixelsPerModule / 2);
                int y = ((row + 4) * QrPixelsPerModule) + (QrPixelsPerModule / 2);
                grid[row, column] = pixels[(y * side) + x].R < 128;
            }

            image.Source.Should().NotBeNull("the dialog draws the code");
            return (card.CornerRadius.TopLeft, card.Padding.Left, tile.CornerRadius.TopLeft, grid);
        });

        shown.Outer.Should().Be(shown.Inner + shown.Padding, "the radii are concentric");
        using QRCoder.QRCodeGenerator generator = new();
        using QRCoder.QRCodeData expected = generator.CreateQrCode(
            url,
            QRCoder.QRCodeGenerator.ECCLevel.L
        );
        // The matrix carries a 4-module quiet zone on each side; the grid read from the PNG does not.
        int size = expected.ModuleMatrix.Count - 8;
        shown.Grid.GetLength(0).Should().Be(size);
        for (int row = 0; row < size; row++)
        for (int column = 0; column < size; column++)
            shown
                .Grid[row, column]
                .Should()
                .Be(expected.ModuleMatrix[row + 4][column + 4], $"module {row},{column}");
    }

    private const int QrPixelsPerModule = 8;

    private static IEnumerable<Visual> InDialog(Visual window) =>
        window
            .GetVisualDescendants()
            .First(c => c is Control { Name: "BootDialog" })
            .GetVisualDescendants();

    private static List<string> PagePositions(Visual window) =>
        [
            .. window
                .GetVisualDescendants()
                .Where(v =>
                    v is Control { IsEffectivelyVisible: true } and (TextBlock or Button)
                    && !v.GetVisualAncestors().Any(a => a is Control { Name: "BootDialog" })
                )
                .Cast<Control>()
                .Select(c =>
                    $"{(c as TextBlock)?.Text ?? (c as Button)?.Content}@{c.TranslatePoint(new Point(), window)}/{c.Bounds.Size}"
                ),
        ];

    [Theory]
    [InlineData(760, 480, false)]
    [InlineData(1024, 720, false)]
    [InlineData(1920, 1080, true)]
    public void BootDialog_TwoColumns_FitTheWindow_WithAllStagesAndTheFullSignInColumn(
        int width,
        int height,
        bool maximized
    )
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        NoMercy.Launcher.Models.SignInPrompt Prompt(string state) =>
            new()
            {
                State = state,
                UserCode = state switch
                {
                    "open" => "ABCD-1234",
                    _ => null,
                },
                VerificationUri = state switch
                {
                    "open" => "https://auth.example.test/device",
                    _ => null,
                },
                VerificationUriComplete = state switch
                {
                    "open" => "https://auth.example.test/device?user_code=ABCD-1234",
                    _ => null,
                },
            };
        (string Name, NoMercy.Launcher.Models.BootStatus Status)[] cases =
        [
            ("signin-open", new() { SignIn = Prompt("open"), Steps = RealBootStages.Upto(8) }),
            ("signin-none", new() { SignIn = Prompt("none"), Steps = RealBootStages.Upto(8) }),
            (
                "signin-expired",
                new() { SignIn = Prompt("expired"), Steps = RealBootStages.Upto(8) }
            ),
            ("running", new() { SignIn = Prompt("signed_in"), Steps = RealBootStages.Upto(11) }),
            (
                "failed",
                new()
                {
                    SignIn = Prompt("signed_in"),
                    Steps = RealBootStages.Upto(
                        2,
                        "failed",
                        "Database is locked by another process"
                    ),
                    LastError = "Database is locked by another process",
                }
            ),
        ];

        List<string> problems = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel)
            {
                Width = width,
                Height = height,
            };
            window.Show();
            if (maximized)
                window.ToggleMaximized();
            List<string> found = [];
            foreach ((string name, NoMercy.Launcher.Models.BootStatus status) in cases)
            {
                viewModel.ServerControlViewModel.SignIn.ApplyStatus(status);
                SettleTransitions(40);
                Capture(
                    window,
                    $"boot-{name}-{width}x{height}{(maximized switch { true => "-maximized", false => "" })}"
                );
                List<Visual> dialog = [.. InDialog(window)];
                Rect Box(Control c) =>
                    new(c.TranslatePoint(new Point(), window) ?? default, c.Bounds.Size);
                Rect windowBox = new(0, 0, window.Bounds.Width, window.Bounds.Height);
                Rect card = Box(dialog.OfType<Border>().First(c => c.Name == "BootDialogCard"));
                if (!windowBox.Contains(card))
                    found.Add($"{name}: card {card} outside window {windowBox}");

                Rect surface = Box(window.FindControl<Border>("Surface")!).Deflate(1);
                if (Math.Abs((card.Y - surface.Y) - (surface.Bottom - card.Bottom)) > 1)
                    found.Add(
                        $"{name}: card not centered vertically: {card.Y - surface.Y} above, {surface.Bottom - card.Bottom} below"
                    );
                if (Math.Abs((card.X - surface.X) - (surface.Right - card.Right)) > 1)
                    found.Add(
                        $"{name}: card not centered horizontally: {card.X - surface.X} left, {surface.Right - card.Right} right"
                    );

                foreach (
                    string button in new[] { "CloseButton", "MaximizeButton", "MinimizeButton" }
                )
                    if (window.FindControl<Button>(button) is not { } control)
                        found.Add($"{name}: no {button}");
                    else if (Box(control).Intersects(card))
                        found.Add($"{name}: {button} {Box(control)} overlaps the card {card}");

                foreach (
                    Control c in dialog
                        .OfType<Control>()
                        .Where(c => c.IsEffectivelyVisible && c is TextBlock or Button or Image)
                )
                    if (!card.Contains(Box(c)))
                        found.Add(
                            $"{name}: {c.GetType().Name} {(c as TextBlock)?.Text} {Box(c)} outside the card {card}"
                        );

                if (dialog.OfType<ScrollViewer>().Any())
                    found.Add($"{name}: the dialog scrolls");

                ItemsControl steps = dialog
                    .OfType<ItemsControl>()
                    .First(c => c.Name == "BootSteps");
                if (steps.Items.Count != RealBootStages.All.Length)
                    found.Add(
                        $"{name}: {steps.Items.Count} stages listed, {RealBootStages.All.Length} expected"
                    );

                Control stepsColumn = dialog
                    .OfType<Control>()
                    .First(c => c.Name == "BootStepsColumn");
                Control rightColumn = dialog
                    .OfType<Control>()
                    .First(c => c.Name == "BootRightColumn");
                if (rightColumn.IsEffectivelyVisible && Box(stepsColumn).Right > Box(rightColumn).X)
                    found.Add($"{name}: the step list is not left of the right column");

                if (name == "signin-open")
                {
                    foreach (
                        string id in new[]
                        {
                            "SignInCode",
                            "SignInLink",
                            "SignInQr",
                            "SignInButton",
                        }
                    )
                        if (
                            dialog.OfType<Control>().FirstOrDefault(c => c.Name == id)
                            is not { IsEffectivelyVisible: true } part
                        )
                            found.Add($"{name}: {id} not visible");
                        else if (!card.Contains(Box(part)))
                            found.Add($"{name}: {id} cut off");

                    Rect group = Box(
                        dialog.OfType<Control>().First(c => c.Name == "SignInCodeGroup")
                    );
                    Rect button = Box(
                        dialog.OfType<Control>().First(c => c.Name == "SignInButton")
                    );
                    Rect column = Box(rightColumn);
                    double above = group.Y - button.Bottom;
                    double below = column.Bottom - group.Bottom;
                    if (Math.Abs(above - below) > 1)
                        found.Add(
                            $"{name}: QR group not centered vertically: {above} above, {below} below"
                        );
                    if (Math.Abs((group.X - column.X) - (column.Right - group.Right)) > 1)
                        found.Add(
                            $"{name}: QR group not centered horizontally: {group.X - column.X} left, {column.Right - group.Right} right"
                        );
                }

                List<string> kinds =
                [
                    .. steps
                        .GetVisualDescendants()
                        .OfType<NoMercy.Launcher.Icons.MoooomIcon>()
                        .Where(i => i.IsEffectivelyVisible)
                        .Select(i => i.Kind),
                ];
                if (
                    name == "failed"
                    && (kinds.Count(k => k == "check") != 2 || kinds.Count(k => k == "cross") != 1)
                )
                    found.Add($"{name}: icons {string.Join(",", kinds)}");
                if (name == "running" && kinds.Count(k => k == "check") != 11)
                    found.Add($"{name}: icons {string.Join(",", kinds)}");
            }

            return found;
        });

        problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData(760, 480)]
    [InlineData(1024, 720)]
    public void BootDialog_ScrimStaysInsideTheRoundedSurface(int width, int height)
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;

        List<string> problems = OnUiThread(() =>
        {
            // The headless frame is opaque black, so a white backdrop stands in for the desktop behind the margin.
            NoMercy.Launcher.Views.MainWindow window = new(viewModel)
            {
                Width = width,
                Height = height,
                Background = Brushes.White,
            };
            window.Show();
            Bitmap without = Capture(window, $"scrim-off-{width}x{height}");
            viewModel.ServerControlViewModel.SignIn.ApplyStatus(
                new()
                {
                    SignIn = new() { State = "none" },
                    Steps = RealBootStages.Upto(8),
                }
            );
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Bitmap with = Capture(window, $"scrim-on-{width}x{height}");

            // The margin, and the corner points outside the 24 arc, hold the shadow and nothing else.
            (int X, int Y)[] outside =
            [
                (4, 4),
                (width / 2, 4),
                (4, height / 2),
                (width - 5, height / 2),
                (width / 2, height - 5),
                (19, 19),
                (width - 20, 19),
                (19, height - 20),
                (width - 20, height - 20),
            ];
            List<string> found = [];
            foreach ((int x, int y) in outside)
            {
                Color a = Pixel(without, x, y);
                Color b = Pixel(with, x, y);
                if (
                    Math.Abs(a.A - b.A) > 2
                    || Math.Abs(a.R - b.R) > 2
                    || Math.Abs(a.G - b.G) > 2
                    || Math.Abs(a.B - b.B) > 2
                )
                    found.Add($"({x},{y}) is {a} without the dialog and {b} with it");
            }

            return found;
        });

        problems.Should().BeEmpty("the dark scrim must not paint outside the rounded window");
    }

    [Fact]
    public void MinimizeButton_SitsLeftOfMaximize_IsNamed_AndMinimizesTheWindow()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;

        (
            bool Found,
            string Name,
            string Tip,
            double MinimizeRight,
            double MaximizeLeft,
            WindowState State
        ) shown = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel)
            {
                Width = 1024,
                Height = 720,
            };
            window.Show();
            Button? minimize = window.FindControl<Button>("MinimizeButton");
            Button maximize = window.FindControl<Button>("MaximizeButton")!;
            if (minimize is null)
                return (false, "", "", 0, 0, window.WindowState);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            minimize.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            return (
                true,
                Avalonia.Automation.AutomationProperties.GetName(minimize) ?? "",
                ToolTip.GetTip(minimize)?.ToString() ?? "",
                minimize.Bounds.Right,
                maximize.Bounds.Left,
                window.WindowState
            );
        });

        shown.Found.Should().BeTrue("the window has a minimize button");
        shown.Name.Should().Be("Minimize");
        shown.Tip.Should().Be("Minimize");
        shown.MinimizeRight.Should().BeLessThan(shown.MaximizeLeft + 0.5);
        shown.State.Should().Be(WindowState.Minimized);
    }

    [Fact]
    public void ToggleMaximized_SwitchesBetweenNormalAndMaximized_AndDropsTheRoundedFrame()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;

        (
            bool First,
            bool FirstOpaque,
            Thickness FirstMargin,
            string FirstTip,
            bool Second,
            bool SecondOpaque,
            string SecondTip
        ) shown = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel)
            {
                Width = 1024,
                Height = 720,
            };
            window.Show();
            Border surface = window.FindControl<Border>("Surface")!;
            Button maximize = window.FindControl<Button>("MaximizeButton")!;
            window.ToggleMaximized();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            bool first = window.IsFilled;
            bool firstOpaque = window.Classes.Contains("opaque");
            Thickness firstMargin = surface.Margin;
            string firstTip = Avalonia.Controls.ToolTip.GetTip(maximize)?.ToString() ?? "";
            window.ToggleMaximized();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            return (
                first,
                firstOpaque,
                firstMargin,
                firstTip,
                window.IsFilled,
                window.Classes.Contains("opaque"),
                Avalonia.Controls.ToolTip.GetTip(maximize)?.ToString() ?? ""
            );
        });

        shown.First.Should().BeTrue("maximize fills the work area");
        shown.FirstOpaque.Should().BeTrue("maximized drops the rounded corners");
        shown.FirstMargin.Should().Be(new Thickness(0), "maximized drops the outer margin");
        shown.FirstTip.Should().Be("Restore");
        shown.Second.Should().BeFalse();
        shown.SecondOpaque.Should().BeFalse();
        shown.SecondTip.Should().Be("Maximize");
    }

    [Fact]
    public void SplashWindow_ShowsTheLogoTheTitleAndAQuietProgressBar()
    {
        (string? Title, bool Progress, bool Indeterminate, Rect Surface, Rect Content) shown =
            OnUiThread(() =>
            {
                NoMercy.Launcher.Views.SplashWindow window = new();
                window.Show();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Capture(window, "splash");
                Rect Box(Control c) =>
                    new(c.TranslatePoint(new Point(), window) ?? default, c.Bounds.Size);
                ProgressBar bar = window.FindControl<ProgressBar>("SplashProgress")!;
                TextBlock title = window.FindControl<TextBlock>("SplashTitle")!;
                Control mark = window
                    .GetVisualDescendants()
                    .OfType<NoMercy.Launcher.NoMercyMark>()
                    .First();
                Rect content = Box(title).Union(Box(bar)).Union(Box(mark));
                return (
                    title.Text,
                    bar.IsVisible,
                    bar.IsIndeterminate,
                    Box(window.FindControl<Border>("Surface")!).Deflate(1),
                    content
                );
            });

        shown.Title.Should().Be("Starting NoMercy MediaServer");
        shown.Progress.Should().BeTrue();
        shown.Indeterminate.Should().BeTrue();
        shown.Surface.Contains(shown.Content).Should().BeTrue("nothing is cut off");
        Math.Abs(
                (shown.Content.Y - shown.Surface.Y) - (shown.Surface.Bottom - shown.Content.Bottom)
            )
            .Should()
            .BeLessThanOrEqualTo(1, "the splash content is centered");
    }

    [Fact]
    public void BootStages_ListEachStateWithItsError_AndTheApiUpOffersOpenApp()
    {
        NoMercy.Launcher.ViewModels.MainViewModel viewModel = new(
            new NoMercy.Launcher.Services.ServerConnection(
                "nomercy-launcher-render-" + Guid.NewGuid().ToString("N")
            ),
            new NoMercy.Launcher.Services.ServerProcessLauncher()
        );
        viewModel.ServerControlViewModel.LiveStatus = false;
        List<List<string>> positions = [];
        List<string> shown = OnUiThread(() =>
        {
            NoMercy.Launcher.Views.MainWindow window = new(viewModel) { Width = 900, Height = 640 };
            window.Show();
            List<string> lines = [];
            (string Name, NoMercy.Launcher.Models.BootStatus Status, bool ApiUp)[] cases =
            [
                (
                    "boot-running",
                    new()
                    {
                        SignIn = new() { State = "signed_in" },
                        Steps = RealBootStages.Upto(2),
                    },
                    false
                ),
                (
                    "boot-failed",
                    new()
                    {
                        SignIn = new() { State = "signed_in" },
                        Steps = RealBootStages.Upto(2, "failed", "Database is locked"),
                        LastError = "Database is locked",
                    },
                    false
                ),
                (
                    "page-only",
                    new()
                    {
                        SignIn = new() { State = "signed_in" },
                        Steps = [.. RealBootStages.Upto(1, "done").Take(1)],
                    },
                    false
                ),
                (
                    "api-up",
                    new()
                    {
                        SignIn = new() { State = "signed_in" },
                        Steps = RealBootStages.Upto(RealBootStages.All.Length),
                    },
                    true
                ),
            ];
            foreach ((string name, NoMercy.Launcher.Models.BootStatus status, bool apiUp) in cases)
            {
                viewModel.ServerControlViewModel.SignIn.ApplyStatus(status);
                viewModel.ServerControlViewModel.IsServerRunning = apiUp;
                viewModel.ServerControlViewModel.ServerStatus = apiUp switch
                {
                    true => "Connected",
                    false => "Disconnected",
                };
                viewModel.ServerControlViewModel.ServerName = apiUp switch
                {
                    true => "Living room",
                    false => "--",
                };
                viewModel.ServerControlViewModel.StatusColor = apiUp switch
                {
                    true => "#22C55E",
                    false => "#EF4444",
                };
                viewModel.ServerControlViewModel.Version = apiUp switch
                {
                    true => "0.1.560",
                    false => "--",
                };
                viewModel.ServerControlViewModel.Platform = apiUp switch
                {
                    true => "Windows (X64)",
                    false => "--",
                };
                viewModel.ServerControlViewModel.Uptime = apiUp switch
                {
                    true => "2h 14m",
                    false => "--",
                };
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Capture(window, name);
                IEnumerable<Visual> dialog = InDialog(window);
                bool dialogShown = window
                    .GetVisualDescendants()
                    .OfType<Control>()
                    .First(c => c.Name == "BootDialog")
                    .IsEffectivelyVisible;
                string dialogButtons = dialogShown switch
                {
                    true => string.Join(
                        "|",
                        dialog
                            .OfType<Button>()
                            .Where(b => b.IsEffectivelyVisible)
                            .Select(b => b.Content)
                    ),
                    false => "",
                };
                int primaries = dialogShown switch
                {
                    true => dialog
                        .OfType<Button>()
                        .Count(b => b.IsEffectivelyVisible && b.Classes.Contains("primary")),
                    false => 0,
                };
                string dialogTexts = dialogShown switch
                {
                    true => string.Join(
                        "|",
                        dialog
                            .OfType<TextBlock>()
                            .Where(t => t.IsEffectivelyVisible)
                            .Select(t => t.Text)
                    ),
                    false => "",
                };
                string pageTexts = string.Join(
                    "|",
                    window
                        .GetVisualDescendants()
                        .OfType<TextBlock>()
                        .Where(t => t.IsEffectivelyVisible)
                        .Select(t => t.Text)
                );
                string pageButtons = string.Join(
                    "|",
                    window
                        .GetVisualDescendants()
                        .OfType<Button>()
                        .Where(b => b.IsEffectivelyVisible)
                        .Select(b => b.Content)
                );
                positions.Add(PagePositions(window));
                double top = dialogShown switch
                {
                    true => dialog.OfType<Border>().First(c => c.Name == "BootDialogCard").Bounds.Y,
                    false => 0,
                };
                lines.Add(
                    $"{name};{dialogShown};{dialogTexts};{dialogButtons};{primaries};{pageTexts};{pageButtons};{top}"
                );
            }

            return lines;
        });

        string[][] rows = shown.Select(l => l.Split(';')).ToArray();
        rows[0][1].Should().Be("True");
        rows.Take(2).Select(r => r[7]).Distinct().Should().HaveCount(1, "the card keeps one top");
        rows.Take(2)
            .Should()
            .OnlyContain(r => r[2].StartsWith("Starting NoMercy MediaServer|"), "title first");
        rows[1][2].Should().NotContain("Signed in", "no bare Signed in line");
        rows[0]
            [2]
            .Should()
            .Contain("Backup restored")
            .And.Contain("Updating the database")
            .And.Contain("Starting the web server");
        rows[0][3].Should().BeEmpty("a running stage needs no action");
        rows[1][2].Should().Contain("Updating the database").And.Contain("Database is locked");
        rows[1][3].Should().Be("View logs|Retry", "the primary sits last, on the right");
        rows[1][4].Should().Be("1");
        rows[3]
            [1]
            .Should()
            .Be("False", "the dialog closes when the API is up and the user is signed in");
        rows[3][5].Should().Contain("|Connected|").And.NotContain("Disconnected");
        rows[3][5].Should().Contain("0.1.560").And.Contain("2h 14m").And.NotContain("|--|");
        rows[3][6].Should().Contain("Open app").And.NotContain("Start server");
        positions
            .Take(3)
            .Should()
            .OnlyContain(
                p => p.SequenceEqual(positions[2]),
                "the page never moves under the dialog"
            );
    }

    [Theory]
    [InlineData("cross")]
    [InlineData("arrowExpand")]
    public void RoundIconButton_GlyphIsCenteredInItsCircle(string kind)
    {
        (double dx, double dy) = OnUiThread(() =>
        {
            Button button = new()
            {
                Classes = { "close" },
                Content = new NoMercy.Launcher.Icons.MoooomIcon { Kind = kind },
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            };
            Window window = new()
            {
                Background = Brushes.Black,
                Content = button,
                Width = 120,
                Height = 120,
            };
            window.Show();
            Bitmap frame = Capture(window, "round-button-" + kind);
            Rect circle = button.Bounds;
            double minX = double.MaxValue,
                minY = double.MaxValue,
                maxX = -1,
                maxY = -1;
            for (int y = 0; y < 120; y++)
            for (int x = 0; x < 120; x++)
            {
                if (Luminance(Pixel(frame, x, y)) < 0.02)
                    continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x + 1);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y + 1);
            }

            return (
                ((minX + maxX) / 2) - (circle.X + (circle.Width / 2)),
                ((minY + maxY) / 2) - (circle.Y + (circle.Height / 2))
            );
        });

        Math.Abs(dx)
            .Should()
            .BeLessThanOrEqualTo(1, "the glyph's center sits on the circle's center across");
        Math.Abs(dy)
            .Should()
            .BeLessThanOrEqualTo(1, "the glyph's center sits on the circle's center down");
    }

    // Headless time moves only on render ticks, so the card's width transition needs them.
    private static void SettleTransitions(int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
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

    private static Color Pixel(Bitmap frame, int x, int y) => Region(frame, x, y, x + 1, y + 1)[0];

    private static Color[] Region(Bitmap frame, int x0, int y0, int x1, int y1)
    {
        using MemoryStream stream = new();
        frame.Save(stream);
        stream.Position = 0;
        WriteableBitmap decoded = WriteableBitmap.Decode(stream);
        using Avalonia.Platform.ILockedFramebuffer buffer = decoded.Lock();
        bool bgra = buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        List<Color> colors = [];
        byte[] bytes = new byte[4];
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            System.Runtime.InteropServices.Marshal.Copy(
                buffer.Address + (y * buffer.RowBytes) + (x * 4),
                bytes,
                0,
                4
            );
            colors.Add(
                bgra switch
                {
                    true => Color.FromArgb(bytes[3], bytes[2], bytes[1], bytes[0]),
                    false => Color.FromArgb(bytes[3], bytes[0], bytes[1], bytes[2]),
                }
            );
        }

        return [.. colors];
    }
}
