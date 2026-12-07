using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;
using VoltDock.Models;
using VoltDock.Services;

namespace VoltDock.UI
{
    public sealed class SetupWindow : Window
    {
        private const double ShadowGutter = 20.0;
        private const double InstallCardWidth = 476.0;
        private const double UninstallCardWidth = 446.0;

        private enum ViewStage
        {
            Ready,
            Working,
            Completed,
            Failed
        }

        private readonly bool _uninstallMode;
        private readonly bool _supportsAppDir;
        private readonly bool _hasPerMachineLegacy;
        private readonly string _versionText;
        private readonly ExistingInstallationInfo? _existing;
        private readonly InstallOptions _options;
        private readonly string _uninstallDir;

        private readonly Border _cardShell;
        private readonly Grid _rootGrid;
        private readonly Border _topAccentBar;
        private readonly StackPanel _bodyStack;

        private Button? _installBtn;
        private TextBlock? _dirErrorText;
        private UiTheme _theme;
        private ViewStage _stage = ViewStage.Ready;
        private bool _customExpanded;
        private bool _purgeDataOnUninstall;
        private int _progressPercent;
        private string _progressText = string.Empty;
        private InstallerResult? _result;

        public InstallerResult? Result => _result;
        public bool LaunchAppRequested { get; private set; }

        public SetupWindow(bool uninstallMode, string? initialDirOverride = null)
        {
            _uninstallMode = uninstallMode;
            _supportsAppDir = SingleFileBundleExtractor.HasEmbeddedAppDirOverlay(Environment.ProcessPath);
            _versionText = UpdateChecker.GetCurrentVersionString();
            _existing = InstallerEngine.DetectExistingInstallation();
            _hasPerMachineLegacy = !uninstallMode && InstallerEngine.DetectAllLegacyInstallations().Exists(x => x.IsPerMachine);
            _theme = AppPreferences.IsLightTaskbar() ? UiTheme.Studio : UiTheme.Obsidian;

            string defaultDir = !string.IsNullOrWhiteSpace(initialDirOverride)
                ? initialDirOverride.Trim()
                : (_existing != null && !string.IsNullOrWhiteSpace(_existing.InstallDir)
                    ? _existing.InstallDir
                    : InstallerEngine.GetDefaultInstallDir());

            _options = new InstallOptions
            {
                InstallDir = defaultDir,
                Layout = _supportsAppDir ? InstallLayout.AppDir : InstallLayout.SingleFile,
                CreateDesktopShortcut = true,
                CreateStartMenuShortcut = true,
                LaunchAtLogin = true
            };
            _uninstallDir = !string.IsNullOrWhiteSpace(initialDirOverride)
                ? initialDirOverride.Trim()
                : InstallerEngine.ResolveInstalledDirForUninstall(Environment.ProcessPath);

            Title = Localizer.T(_uninstallMode ? "setup.uninstall_window_title" : "setup.window_title");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;

            double cardW = _uninstallMode ? UninstallCardWidth : InstallCardWidth;
            Width = cardW + ShadowGutter * 2;

            _topAccentBar = new Border
            {
                Height = 3,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(18, 18, 0, 0)
            };

            _bodyStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(26, 20, 26, 24)
            };

            _rootGrid = new Grid();
            _rootGrid.Children.Add(_topAccentBar);
            _rootGrid.Children.Add(_bodyStack);

            _cardShell = new Border
            {
                Margin = new Thickness(ShadowGutter),
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = _rootGrid
            };
            _cardShell.MouseLeftButtonDown += OnCardDrag;

            Content = _cardShell;

            KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && _stage != ViewStage.Working)
                {
                    Close();
                }
            };

            RebuildVisuals();
        }

        private void OnCardDrag(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            if (e.OriginalSource is DependencyObject dep)
            {
                DependencyObject? cur = dep;
                while (cur != null && cur != _cardShell)
                {
                    if (cur is System.Windows.Controls.Primitives.ButtonBase
                        || cur is TextBox
                        || (cur is FrameworkElement fe && fe.Cursor == Cursors.Hand))
                    {
                        return;
                    }

                    cur = (cur is Visual || cur is System.Windows.Media.Media3D.Visual3D)
                        ? VisualTreeHelper.GetParent(cur)
                        : LogicalTreeHelper.GetParent(cur);
                }
            }

            try
            {
                DragMove();
            }
            catch
            {
                // Ignore transient drag exceptions
            }
        }

        private void RebuildVisuals()
        {
            ThemePalette pal = ThemePalette.Get(_theme);
            bool dark = pal.IsDark;

            _cardShell.Background = pal.WindowBackground;
            _cardShell.BorderBrush = pal.WindowBorder;
            _cardShell.Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 30,
                ShadowDepth = 8,
                Opacity = dark ? 0.50 : 0.16,
                Direction = 270
            };

            var accentGrad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5)
            };
            if (_uninstallMode)
            {
                accentGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 0.0));
                accentGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xF5, 0x9E, 0x0B), 1.0));
            }
            else
            {
                accentGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0xB9, 0x81), 0.0));
                accentGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x38, 0xBD, 0xF8), 1.0));
            }
            accentGrad.Freeze();
            _topAccentBar.Background = accentGrad;

            _bodyStack.Children.Clear();

            // Top window bar (theme toggle + close)
            _bodyStack.Children.Add(BuildTopChrome(pal));

            if (_uninstallMode)
            {
                BuildUninstallBody(pal);
            }
            else
            {
                BuildInstallBody(pal);
            }
        }

        private UIElement BuildTopChrome(ThemePalette pal)
        {
            var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };

            var rightBtns = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(rightBtns, Dock.Right);

            Button themeBtn = VectorVisuals.CreatePillButton(
                pal.IsDark ? "☀" : "☾",
                pal,
                activeOrPrimary: false,
                onClick: () =>
                {
                    _theme = pal.IsDark ? UiTheme.Studio : UiTheme.Obsidian;
                    RebuildVisuals();
                },
                fontSize: 11.5,
                padding: new Thickness(7, 3, 7, 4),
                cornerRadius: 8);
            themeBtn.Margin = new Thickness(0, 0, 6, 0);
            rightBtns.Children.Add(themeBtn);

            Button closeBtn = VectorVisuals.CreatePillButton(
                "✕",
                pal,
                activeOrPrimary: false,
                onClick: Close,
                fontSize: 11,
                padding: new Thickness(8, 3, 8, 4),
                cornerRadius: 8);
            closeBtn.IsEnabled = _stage != ViewStage.Working;
            rightBtns.Children.Add(closeBtn);

            dock.Children.Add(rightBtns);

            // Left subtle brand tag
            dock.Children.Add(new TextBlock
            {
                Text = _uninstallMode ? "VOLTDOCK · UNINSTALL" : "VOLTDOCK · INSTALLER",
                FontFamily = pal.MonoFont,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            });

            return dock;
        }

        private void BuildInstallBody(ThemePalette pal)
        {
            if (_stage == ViewStage.Completed)
            {
                BuildInstallCompletedView(pal);
                return;
            }

            if (_stage == ViewStage.Failed)
            {
                BuildErrorView(pal);
                return;
            }

            // Hero header
            var hero = new Grid { Margin = new Thickness(0, 6, 0, 16) };
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement emblem = CreateBrandEmblem(pal, danger: false);
            Grid.SetColumn(emblem, 0);
            hero.Children.Add(emblem);

            var titleCol = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new TextBlock
            {
                Text = "VoltDock",
                FontFamily = pal.UiFont,
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            titleRow.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = pal.AccentSoftBackground,
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(10, 2, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"v{_versionText}",
                    FontFamily = pal.MonoFont,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pal.AccentSoftText
                }
            });
            titleCol.Children.Add(titleRow);

            titleCol.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.tagline"),
                FontFamily = pal.UiFont,
                FontSize = 12,
                Foreground = pal.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

            Grid.SetColumn(titleCol, 1);
            hero.Children.Add(titleCol);
            _bodyStack.Children.Add(hero);

            // Feature pills strip
            var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 16) };
            pills.Children.Add(CreateFeatureChip(Localizer.T("setup.pill_inline"), pal));
            pills.Children.Add(CreateFeatureChip(Localizer.Tf("setup.pill_protocols", ProtocolRegistry.All.Length), pal));
            pills.Children.Add(CreateFeatureChip(Localizer.T(_options.Layout == InstallLayout.AppDir ? "setup.pill_appdir" : "setup.pill_clean"), pal));
            _bodyStack.Children.Add(pills);

            if (_stage == ViewStage.Working)
            {
                BuildProgressCard(pal, Localizer.T("setup.installing_title"), isUninstall: false);
                return;
            }

            // Optional existing version upgrade notice + auto-filled path preview
            if (_existing != null)
            {
                var noticeStack = new StackPanel { Orientation = Orientation.Vertical };
                noticeStack.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrWhiteSpace(_existing.Version)
                        ? Localizer.Tf("setup.existing_hint_fmt", _existing.Version)
                        : Localizer.T("setup.existing_hint_generic"),
                    FontFamily = pal.UiFont,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = pal.AccentSoftText,
                    TextWrapping = TextWrapping.Wrap
                });
                noticeStack.Children.Add(new TextBlock
                {
                    Text = Localizer.Tf("setup.existing_path_fmt", _options.InstallDir),
                    FontFamily = pal.MonoFont,
                    FontSize = 10.5,
                    Foreground = pal.TextSecondary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                if (_hasPerMachineLegacy)
                {
                    noticeStack.Children.Add(new TextBlock
                    {
                        Text = Localizer.T("setup.legacy_uac_hint"),
                        FontFamily = pal.UiFont,
                        FontSize = 10.5,
                        Foreground = pal.TextMuted,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                }

                _bodyStack.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = pal.AccentSoftBackground,
                    BorderBrush = pal.CardBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 14),
                    Child = noticeStack
                });
            }

            // Primary big CTA button
            bool dirValid = InstallerEngine.ValidateInstallDir(_options.InstallDir, out string? initialDirErrKey);
            string ctaText = _existing != null
                ? Localizer.Tf("setup.upgrade_now_fmt", _versionText)
                : Localizer.T("setup.install_now");
            Button installBtn = VectorVisuals.CreatePillButton(
                ctaText,
                pal,
                activeOrPrimary: true,
                onClick: () => _ = StartInstallAsync(),
                fontSize: 14,
                padding: new Thickness(18, 11, 18, 11),
                cornerRadius: 11);
            installBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            installBtn.Margin = new Thickness(0, 2, 0, 12);
            installBtn.IsEnabled = dirValid;
            installBtn.Opacity = dirValid ? 1.0 : 0.45;
            _installBtn = installBtn;
            _dirErrorText = null;
            _bodyStack.Children.Add(installBtn);
            _ = initialDirErrKey;

            // Secondary row: customize options toggle + MIT link
            var footerRow = new DockPanel { Margin = new Thickness(-4, 0, -4, _customExpanded ? 10 : 0) };

            Button licenseBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.license_link"),
                pal,
                activeOrPrimary: false,
                onClick: () => OpenUrl("https://github.com/rain8908/VoltDock/blob/main/LICENSE"),
                fontSize: 11,
                padding: new Thickness(8, 4, 8, 4),
                cornerRadius: 7,
                customBg: Brushes.Transparent,
                customHoverBg: pal.ButtonBackground,
                customFg: pal.TextMuted,
                customBorder: Brushes.Transparent);
            licenseBtn.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(licenseBtn, Dock.Right);
            footerRow.Children.Add(licenseBtn);

            Button customBtn = VectorVisuals.CreatePillButton(
                Localizer.T(_customExpanded ? "setup.custom_close" : "setup.custom_open"),
                pal,
                activeOrPrimary: false,
                onClick: () =>
                {
                    _customExpanded = !_customExpanded;
                    RebuildVisuals();
                },
                fontSize: 11.5,
                padding: new Thickness(8, 4, 8, 4),
                cornerRadius: 7,
                customBg: Brushes.Transparent,
                customHoverBg: pal.ButtonBackground,
                customFg: pal.AccentSoftText,
                customBorder: Brushes.Transparent);
            customBtn.FontWeight = FontWeights.SemiBold;
            customBtn.HorizontalAlignment = HorizontalAlignment.Left;
            customBtn.VerticalAlignment = VerticalAlignment.Center;
            footerRow.Children.Add(customBtn);
            _bodyStack.Children.Add(footerRow);

            // Expandable custom options panel
            if (_customExpanded)
            {
                _bodyStack.Children.Add(BuildCustomOptionsCard(pal));
            }
        }

        private UIElement BuildCustomOptionsCard(ThemePalette pal)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };

            // Install path row
            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.install_dir"),
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var pathDock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            Button browseBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.browse"),
                pal,
                activeOrPrimary: false,
                onClick: BrowseInstallFolder,
                fontSize: 11.5,
                padding: new Thickness(11, 5, 11, 5),
                cornerRadius: 8);
            browseBtn.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(browseBtn, Dock.Right);
            pathDock.Children.Add(browseBtn);

            bool initDirOk = InstallerEngine.ValidateInstallDir(_options.InstallDir, out string? initErrKey);
            var dirErrText = new TextBlock
            {
                Text = initDirOk ? string.Empty : Localizer.T(initErrKey ?? "setup.err_invalid_dir"),
                FontFamily = pal.UiFont,
                FontSize = 10.5,
                Foreground = ThemePalette.Solid("#EF4444"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, -6, 0, 10),
                Visibility = initDirOk ? Visibility.Collapsed : Visibility.Visible
            };
            _dirErrorText = dirErrText;

            var pathBox = new TextBox
            {
                Text = _options.InstallDir,
                FontFamily = pal.MonoFont,
                FontSize = 11,
                Padding = new Thickness(8, 5, 8, 5),
                Background = pal.IconBadgeBackground,
                Foreground = pal.TextPrimary,
                CaretBrush = pal.TextPrimary,
                BorderBrush = initDirOk ? pal.CardBorder : ThemePalette.Solid("#EF4444"),
                BorderThickness = new Thickness(1),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            pathBox.TextChanged += (_, _) =>
            {
                _options.InstallDir = pathBox.Text;
                bool ok = InstallerEngine.ValidateInstallDir(_options.InstallDir, out string? errKey);
                pathBox.BorderBrush = ok ? pal.CardBorder : ThemePalette.Solid("#EF4444");
                dirErrText.Text = ok ? string.Empty : Localizer.T(errKey ?? "setup.err_invalid_dir");
                dirErrText.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
                if (_installBtn != null)
                {
                    _installBtn.IsEnabled = ok;
                    _installBtn.Opacity = ok ? 1.0 : 0.45;
                }
            };
            pathDock.Children.Add(pathBox);
            stack.Children.Add(pathDock);
            stack.Children.Add(dirErrText);

            if (_supportsAppDir)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = Localizer.T("setup.layout_label"),
                    FontFamily = pal.UiFont,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = pal.TextPrimary,
                    Margin = new Thickness(0, 0, 0, 6)
                });

                var layoutWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
                Button appDirBtn = VectorVisuals.CreatePillButton(
                    Localizer.T("setup.layout_appdir"),
                    pal,
                    activeOrPrimary: _options.Layout == InstallLayout.AppDir,
                    onClick: () =>
                    {
                        if (_options.Layout != InstallLayout.AppDir)
                        {
                            _options.Layout = InstallLayout.AppDir;
                            RebuildVisuals();
                        }
                    },
                    fontSize: 11,
                    padding: new Thickness(10, 5, 10, 5),
                    cornerRadius: 8);
                appDirBtn.Margin = new Thickness(0, 0, 6, 4);
                layoutWrap.Children.Add(appDirBtn);

                Button sfBtn = VectorVisuals.CreatePillButton(
                    Localizer.T("setup.layout_singlefile"),
                    pal,
                    activeOrPrimary: _options.Layout == InstallLayout.SingleFile,
                    onClick: () =>
                    {
                        if (_options.Layout != InstallLayout.SingleFile)
                        {
                            _options.Layout = InstallLayout.SingleFile;
                            RebuildVisuals();
                        }
                    },
                    fontSize: 11,
                    padding: new Thickness(10, 5, 10, 5),
                    cornerRadius: 8);
                sfBtn.Margin = new Thickness(0, 0, 0, 4);
                layoutWrap.Children.Add(sfBtn);
                stack.Children.Add(layoutWrap);
            }

            stack.Children.Add(new Border { Height = 1, Background = pal.DividerBrush, Margin = new Thickness(0, 0, 0, 4) });

            stack.Children.Add(CreateOptionToggleRow(Localizer.T("setup.opt_desktop"), _options.CreateDesktopShortcut, pal, hasDivider: true, v => _options.CreateDesktopShortcut = v));
            stack.Children.Add(CreateOptionToggleRow(Localizer.T("setup.opt_startmenu"), _options.CreateStartMenuShortcut, pal, hasDivider: true, v => _options.CreateStartMenuShortcut = v));
            stack.Children.Add(CreateOptionToggleRow(Localizer.T("setup.opt_autostart"), _options.LaunchAtLogin, pal, hasDivider: false, v => _options.LaunchAtLogin = v));

            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 6),
                Child = stack
            };
        }

        private void BuildInstallCompletedView(ThemePalette pal)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 10, 0, 0)
            };

            stack.Children.Add(CreateCheckmarkBadge(pal, danger: false));

            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.done_title"),
                FontFamily = pal.UiFont,
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 6)
            });

            stack.Children.Add(new TextBlock
            {
                Text = Localizer.Tf("setup.done_sub_fmt", _result?.InstalledExePath ?? _options.InstallDir),
                FontFamily = pal.MonoFont,
                FontSize = 10.5,
                Foreground = pal.TextMuted,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 20)
            });

            Button launchBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.launch_now"),
                pal,
                activeOrPrimary: true,
                onClick: () =>
                {
                    LaunchAppRequested = true;
                    Close();
                },
                fontSize: 13.5,
                padding: new Thickness(18, 10, 18, 10),
                cornerRadius: 11);
            launchBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            launchBtn.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(launchBtn);

            Button finishBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.finish"),
                pal,
                activeOrPrimary: false,
                onClick: Close,
                fontSize: 12,
                padding: new Thickness(14, 7, 14, 7),
                cornerRadius: 10);
            finishBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            stack.Children.Add(finishBtn);

            _bodyStack.Children.Add(stack);
        }

        private void BuildUninstallBody(ThemePalette pal)
        {
            if (_stage == ViewStage.Completed)
            {
                var done = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 10, 0, 0) };
                done.Children.Add(CreateCheckmarkBadge(pal, danger: false));
                done.Children.Add(new TextBlock
                {
                    Text = Localizer.T("setup.uninstall_done_title"),
                    FontFamily = pal.UiFont,
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = pal.TextPrimary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 14, 0, 6)
                });
                done.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrWhiteSpace(_result?.WarningMessage)
                        ? _result.WarningMessage
                        : Localizer.T("setup.uninstall_done_sub"),
                    FontFamily = pal.UiFont,
                    FontSize = 12,
                    Foreground = pal.TextSecondary,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(8, 0, 8, 20)
                });
                Button closeBtn = VectorVisuals.CreatePillButton(
                    Localizer.T("setup.close"),
                    pal,
                    activeOrPrimary: true,
                    onClick: Close,
                    fontSize: 13,
                    padding: new Thickness(18, 9, 18, 9),
                    cornerRadius: 10);
                closeBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
                done.Children.Add(closeBtn);
                _bodyStack.Children.Add(done);
                return;
            }

            if (_stage == ViewStage.Failed)
            {
                BuildErrorView(pal);
                return;
            }

            // Uninstall Hero
            var hero = new Grid { Margin = new Thickness(0, 6, 0, 14) };
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement emblem = CreateBrandEmblem(pal, danger: true);
            Grid.SetColumn(emblem, 0);
            hero.Children.Add(emblem);

            var titleCol = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };
            titleCol.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.uninstall_title"),
                FontFamily = pal.UiFont,
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary
            });
            titleCol.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.uninstall_desc"),
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetColumn(titleCol, 1);
            hero.Children.Add(titleCol);
            _bodyStack.Children.Add(hero);

            if (_stage == ViewStage.Working)
            {
                BuildProgressCard(pal, Localizer.T("setup.uninstalling_title"), isUninstall: true);
                return;
            }

            // Installed path badge
            _bodyStack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBlock
                {
                    Text = _uninstallDir,
                    FontFamily = pal.MonoFont,
                    FontSize = 10.5,
                    Foreground = pal.TextMuted,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            });

            // Purge user data option card
            var purgeStack = new StackPanel();
            purgeStack.Children.Add(CreateOptionToggleRow(
                Localizer.T("setup.uninstall_purge"),
                _purgeDataOnUninstall,
                pal,
                hasDivider: false,
                v => _purgeDataOnUninstall = v,
                subtitle: AppPreferences.DefaultDataDirectory));

            _bodyStack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 4, 14, 4),
                Margin = new Thickness(0, 0, 0, 18),
                Child = purgeStack
            });

            // Action buttons
            var btnGrid = new Grid();
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button cancelBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.cancel"),
                pal,
                activeOrPrimary: false,
                onClick: Close,
                fontSize: 13,
                padding: new Thickness(14, 10, 14, 10),
                cornerRadius: 10);
            cancelBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(cancelBtn, 0);
            btnGrid.Children.Add(cancelBtn);

            Button uninstallBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.uninstall_confirm"),
                pal,
                activeOrPrimary: true,
                onClick: () => _ = StartUninstallAsync(),
                fontSize: 13,
                padding: new Thickness(14, 10, 14, 10),
                cornerRadius: 10,
                customBg: ThemePalette.Solid("#EF4444"),
                customHoverBg: ThemePalette.Solid("#DC2626"),
                customFg: Brushes.White,
                customBorder: Brushes.Transparent);
            uninstallBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(uninstallBtn, 2);
            btnGrid.Children.Add(uninstallBtn);

            _bodyStack.Children.Add(btnGrid);
        }

        private void BuildProgressCard(ThemePalette pal, string heading, bool isUninstall)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical };

            var headerRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var pctText = new TextBlock
            {
                Text = $"{_progressPercent}%",
                FontFamily = pal.MonoFont,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = isUninstall ? ThemePalette.Solid("#EF4444") : pal.AccentSoftText,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(pctText, Dock.Right);
            headerRow.Children.Add(pctText);

            headerRow.Children.Add(new TextBlock
            {
                Text = heading,
                FontFamily = pal.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = pal.TextPrimary
            });
            stack.Children.Add(headerRow);

            // Smooth rounded progress bar
            var track = new Border
            {
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = pal.TrackBackground,
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 10)
            };

            int pct = Math.Clamp(_progressPercent, 2, 100);
            var barGrid = new Grid();
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pct, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 100 - pct), GridUnitType.Star) });

            var fillGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            if (isUninstall)
            {
                fillGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 0));
                fillGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0xF5, 0x9E, 0x0B), 1));
            }
            else
            {
                fillGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x10, 0xB9, 0x81), 0));
                fillGrad.GradientStops.Add(new GradientStop(Color.FromRgb(0x38, 0xBD, 0xF8), 1));
            }
            fillGrad.Freeze();

            var fill = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = fillGrad
            };
            Grid.SetColumn(fill, 0);
            barGrid.Children.Add(fill);
            track.Child = barGrid;
            stack.Children.Add(track);

            stack.Children.Add(new TextBlock
            {
                Text = _progressText,
                FontFamily = pal.UiFont,
                FontSize = 11.5,
                Foreground = pal.TextMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            _bodyStack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 14, 16, 14),
                Child = stack
            });
        }

        private void BuildErrorView(ThemePalette pal)
        {
            var stack = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 10, 0, 0) };
            stack.Children.Add(CreateCheckmarkBadge(pal, danger: true));

            stack.Children.Add(new TextBlock
            {
                Text = Localizer.T("setup.err_title"),
                FontFamily = pal.UiFont,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = pal.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 8)
            });

            stack.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = pal.CardBackground,
                BorderBrush = ThemePalette.Solid("#55EF4444"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 16),
                Child = new TextBlock
                {
                    Text = _result?.ErrorMessage ?? "Unknown error",
                    FontFamily = pal.UiFont,
                    FontSize = 11.5,
                    Foreground = pal.TextSecondary,
                    TextWrapping = TextWrapping.Wrap
                }
            });

            var btnGrid = new Grid();
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button closeBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.close"),
                pal,
                activeOrPrimary: false,
                onClick: Close,
                fontSize: 12.5,
                padding: new Thickness(14, 9, 14, 9),
                cornerRadius: 10);
            closeBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(closeBtn, 0);
            btnGrid.Children.Add(closeBtn);

            Button retryBtn = VectorVisuals.CreatePillButton(
                Localizer.T("setup.retry"),
                pal,
                activeOrPrimary: true,
                onClick: () =>
                {
                    _stage = ViewStage.Ready;
                    RebuildVisuals();
                },
                fontSize: 12.5,
                padding: new Thickness(14, 9, 14, 9),
                cornerRadius: 10);
            retryBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(retryBtn, 2);
            btnGrid.Children.Add(retryBtn);

            stack.Children.Add(btnGrid);
            _bodyStack.Children.Add(stack);
        }

        private async Task StartInstallAsync()
        {
            _stage = ViewStage.Working;
            _progressPercent = 8;
            _progressText = Localizer.T("setup.step_stop_old");
            RebuildVisuals();

            InstallerResult res = await InstallerEngine.InstallAsync(_options, (pct, step) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _progressPercent = pct;
                    _progressText = step;
                    RebuildVisuals();
                });
            });

            if (res.Success)
            {
                await Task.Delay(220);
            }

            _result = res;
            _stage = res.Success ? ViewStage.Completed : ViewStage.Failed;
            RebuildVisuals();
        }

        private async Task StartUninstallAsync()
        {
            _stage = ViewStage.Working;
            _progressPercent = 10;
            _progressText = Localizer.T("setup.step_stop_old");
            RebuildVisuals();

            InstallerResult res = await InstallerEngine.UninstallAsync(_uninstallDir, _purgeDataOnUninstall, (pct, step) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _progressPercent = pct;
                    _progressText = step;
                    RebuildVisuals();
                });
            });

            if (res.Success)
            {
                await Task.Delay(200);
            }

            _result = res;
            _stage = res.Success ? ViewStage.Completed : ViewStage.Failed;
            RebuildVisuals();
        }

        private void BrowseInstallFolder()
        {
            var dlg = new OpenFolderDialog
            {
                Title = Localizer.T("setup.install_dir"),
                InitialDirectory = System.IO.Directory.Exists(_options.InstallDir)
                    ? _options.InstallDir
                    : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };

            if (dlg.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
            {
                string picked = dlg.FolderName.TrimEnd('\\');
                string leaf = System.IO.Path.GetFileName(picked);
                if (!string.Equals(leaf, "VoltDock", StringComparison.OrdinalIgnoreCase))
                {
                    picked = System.IO.Path.Combine(picked, "VoltDock");
                }
                _options.InstallDir = picked;
                RebuildVisuals();
            }
        }

        private static UIElement CreateBrandEmblem(ThemePalette pal, bool danger)
        {
            var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            if (danger)
            {
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x28, 0xEF, 0x44, 0x44), 0));
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 0xF5, 0x9E, 0x0B), 1));
            }
            else
            {
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x2A, 0x10, 0xB9, 0x81), 0));
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(0x1D, 0x38, 0xBD, 0xF8), 1));
            }
            bg.Freeze();

            Color strokeColor = danger ? Color.FromRgb(0xEF, 0x44, 0x44) : Color.FromRgb(0x10, 0xB9, 0x81);
            var strokeBrush = new SolidColorBrush(strokeColor);
            strokeBrush.Freeze();

            var canvas = new Canvas { Width = 30, Height = 30 };

            // Rounded battery dock body
            var body = new Rectangle
            {
                Width = 22,
                Height = 16,
                RadiusX = 4,
                RadiusY = 4,
                Stroke = strokeBrush,
                StrokeThickness = 2
            };
            Canvas.SetLeft(body, 2);
            Canvas.SetTop(body, 7);
            canvas.Children.Add(body);

            // Battery cap
            var cap = new Border
            {
                Width = 3,
                Height = 7,
                CornerRadius = new CornerRadius(0, 2, 2, 0),
                Background = strokeBrush
            };
            Canvas.SetLeft(cap, 25);
            Canvas.SetTop(cap, 11.5);
            canvas.Children.Add(cap);

            // Crisp lightning bolt inside
            var bolt = new Path
            {
                Data = Geometry.Parse("M 14.5,10 L 9.5,16 L 13.2,16 L 11.5,20.5 L 17.5,14.2 L 13.8,14.2 Z"),
                Fill = strokeBrush
            };
            canvas.Children.Add(bolt);

            return new Border
            {
                Width = 54,
                Height = 54,
                CornerRadius = new CornerRadius(15),
                Background = bg,
                BorderBrush = danger ? ThemePalette.Solid("#44EF4444") : ThemePalette.Solid("#4410B981"),
                BorderThickness = new Thickness(1),
                Child = new Viewbox
                {
                    Width = 30,
                    Height = 30,
                    Child = canvas
                }
            };
        }

        private static UIElement CreateCheckmarkBadge(ThemePalette pal, bool danger)
        {
            Brush stroke = danger ? ThemePalette.Solid("#EF4444") : ThemePalette.Solid("#10B981");
            Brush fill = danger ? ThemePalette.Solid("#22EF4444") : ThemePalette.Solid("#2210B981");

            var glyph = new Path
            {
                Data = danger
                    ? Geometry.Parse("M 7,7 L 19,19 M 19,7 L 7,19")
                    : Geometry.Parse("M 5,13.5 L 10.5,19 L 21,7.5"),
                Stroke = stroke,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 26,
                Height = 26,
                Stretch = Stretch.Uniform
            };

            return new Border
            {
                Width = 56,
                Height = 56,
                CornerRadius = new CornerRadius(28),
                Background = fill,
                BorderBrush = stroke,
                BorderThickness = new Thickness(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = glyph
            };
        }

        private static UIElement CreateFeatureChip(string text, ThemePalette pal)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = pal.CardBackground,
                BorderBrush = pal.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Child = new TextBlock
                {
                    Text = text,
                    FontFamily = pal.UiFont,
                    FontSize = 11,
                    Foreground = pal.TextSecondary
                }
            };
        }

        private static UIElement CreateOptionToggleRow(
            string title,
            bool initialValue,
            ThemePalette pal,
            bool hasDivider,
            Action<bool> onChanged,
            string? subtitle = null)
        {
            var container = new StackPanel();
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };

            Border toggle = VectorVisuals.CreateToggleSwitch(initialValue, pal, onChanged);
            toggle.MouseLeftButtonDown += (_, e) => e.Handled = true;
            toggle.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);

            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            labels.Children.Add(new TextBlock
            {
                Text = title,
                FontFamily = pal.UiFont,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = pal.TextPrimary
            });
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                labels.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontFamily = pal.MonoFont,
                    FontSize = 10,
                    Foreground = pal.TextMuted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }
            row.Children.Add(labels);
            container.Children.Add(row);

            if (hasDivider)
            {
                container.Children.Add(new Border { Height = 1, Background = pal.DividerBrush });
            }

            return container;
        }

        private static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                // Ignore browser launch errors
            }
        }
    }
}
