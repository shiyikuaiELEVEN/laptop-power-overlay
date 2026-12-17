using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace LaptopPowerOverlay
{
    internal sealed class OverlayWindow : Window
    {
        private static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display");
        private static readonly FontFamily BodyFont = new FontFamily("Microsoft YaHei UI");

        private readonly OverlaySettings settings;
        private readonly SettingsStore settingsStore;
        private readonly PowerMonitor monitor;
        private readonly uint showMessage;
        private readonly DispatcherTimer saveTimer;

        private TextBlock valueText = null!;
        private TextBlock unitText = null!;
        private TextBlock statusText = null!;
        private TextBlock sourceText = null!;
        private TextBlock hotKeyText = null!;
        private TextBlock cpuLabel = null!;
        private TextBlock cpuValue = null!;
        private TextBlock gpuLabel = null!;
        private TextBlock gpuValue = null!;
        private TextBlock batteryLabel = null!;
        private TextBlock batteryValue = null!;
        private TextBlock noteText = null!;
        private Border statusBadge = null!;
        private Border expandedPanel = null!;
        private Ellipse statusDot = null!;
        private RotateTransform chevronTransform = null!;
        private MenuItem detailsMenuItem = null!;
        private MenuItem topmostMenuItem = null!;

        private Forms.NotifyIcon? trayIcon;
        private Forms.ToolStripMenuItem? trayShowItem;
        private Forms.ToolStripMenuItem? trayTopmostItem;
        private HwndSource? windowSource;
        private IntPtr windowHandle;
        private int registeredHotKeyId;
        private string hotKeyDisplay = "ALT + R";
        private bool allowClose;
        private bool isExpanded;
        private bool isTopmost;

        public OverlayWindow(
            OverlaySettings settings,
            SettingsStore settingsStore,
            PowerMonitor monitor,
            uint showMessage)
        {
            this.settings = settings;
            this.settingsStore = settingsStore;
            this.monitor = monitor;
            this.showMessage = showMessage;
            isExpanded = settings.IsExpanded;
            isTopmost = settings.Topmost;

            Title = "整机功率浮窗";
            Width = 332;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = isTopmost;
            WindowStartupLocation = WindowStartupLocation.Manual;

            Content = BuildContent();
            ApplyExpansionState();

            saveTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            saveTimer.Tick += (sender, args) =>
            {
                saveTimer.Stop();
                PersistSettings();
            };

            SourceInitialized += HandleSourceInitialized;
            Loaded += HandleLoaded;
            Closing += HandleClosing;
            LocationChanged += HandleLocationChanged;
            monitor.SnapshotUpdated += HandleSnapshotUpdated;
        }

        private Border BuildContent()
        {
            Border card = new Border
            {
                Margin = new Thickness(10),
                Padding = new Thickness(18, 15, 15, 16),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 17, 20, 29)),
                BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(42, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 24,
                    ShadowDepth = 5,
                    Direction = 270,
                    Opacity = 0.46,
                    Color = Colors.Black
                },
                ContextMenu = BuildWindowContextMenu()
            };

            StackPanel body = new StackPanel();
            card.Child = body;

            body.Children.Add(BuildHeader());
            body.Children.Add(BuildPrimaryReading());
            body.Children.Add(BuildSourceLine());
            body.Children.Add(BuildExpandedPanel());
            return card;
        }

        private Grid BuildHeader()
        {
            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(31) });

            Border iconTile = new Border
            {
                Width = 29,
                Height = 29,
                CornerRadius = new CornerRadius(9),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new LinearGradientBrush(
                    System.Windows.Media.Color.FromRgb(25, 211, 197),
                    System.Windows.Media.Color.FromRgb(47, 123, 255),
                    42),
                Child = new Path
                {
                    Data = Geometry.Parse("M 9,1 L 3,10 L 8,10 L 7,19 L 15,8 L 10,8 Z"),
                    Fill = Brushes.White,
                    Stretch = Stretch.Uniform,
                    Width = 14,
                    Height = 15,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(iconTile, 0);
            header.Children.Add(iconTile);

            TextBlock title = Text(
                "整机功率",
                13.5,
                FontWeights.SemiBold,
                ColorFromHex("#F7F9FD"));
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(title, 1);
            header.Children.Add(title);

            statusBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 4, 8, 4),
                Background = new SolidColorBrush(ColorFromHex("#263A4354")),
                VerticalAlignment = VerticalAlignment.Center,
                Child = BuildStatusContent()
            };
            Grid.SetColumn(statusBadge, 2);
            header.Children.Add(statusBadge);

            Border expandButton = new Border
            {
                Width = 27,
                Height = 27,
                CornerRadius = new CornerRadius(8),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Tag = "interactive",
                ToolTip = "展开或收起详情",
                Child = new Path
                {
                    Data = Geometry.Parse("M 2,4 L 7,9 L 12,4"),
                    Stroke = new SolidColorBrush(ColorFromHex("#AAB3C3")),
                    StrokeThickness = 1.8,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 14,
                    Height = 10,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    RenderTransform = chevronTransform = new RotateTransform(0)
                }
            };
            expandButton.MouseLeftButtonUp += (sender, args) =>
            {
                args.Handled = true;
                SetExpanded(!isExpanded);
            };
            Grid.SetColumn(expandButton, 3);
            header.Children.Add(expandButton);

            return header;
        }

        private StackPanel BuildStatusContent()
        {
            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };

            statusDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = new SolidColorBrush(ColorFromHex("#8A94A6")),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0)
            };
            content.Children.Add(statusDot);

            statusText = Text(
                "正在读取",
                10.5,
                FontWeights.Medium,
                ColorFromHex("#C6CEDB"));
            content.Children.Add(statusText);
            return content;
        }

        private Grid BuildPrimaryReading()
        {
            Grid reading = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            reading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            reading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            reading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            reading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            valueText = Text("--", 38, FontWeights.SemiBold, Colors.White);
            valueText.FontFamily = DisplayFont;
            valueText.LineHeight = 41;
            valueText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            Grid.SetColumn(valueText, 0);
            reading.Children.Add(valueText);

            unitText = Text(
                "W",
                14,
                FontWeights.SemiBold,
                ColorFromHex("#9AA8BC"));
            unitText.VerticalAlignment = VerticalAlignment.Bottom;
            unitText.Margin = new Thickness(5, 0, 0, 7);
            Grid.SetColumn(unitText, 1);
            reading.Children.Add(unitText);

            Border hotKeyBadge = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 5),
                Background = new SolidColorBrush(ColorFromHex("#18FFFFFF")),
                BorderBrush = new SolidColorBrush(ColorFromHex("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 6),
                Child = hotKeyText = Text(
                    hotKeyDisplay,
                    9.5,
                    FontWeights.SemiBold,
                    ColorFromHex("#B7C4D7"))
            };
            Grid.SetColumn(hotKeyBadge, 3);
            reading.Children.Add(hotKeyBadge);
            return reading;
        }

        private TextBlock BuildSourceLine()
        {
            sourceText = Text(
                "等待第一组传感器数据",
                10.5,
                FontWeights.Normal,
                ColorFromHex("#98A3B5"));
            sourceText.Margin = new Thickness(0, 2, 0, 0);
            sourceText.TextTrimming = TextTrimming.CharacterEllipsis;
            return sourceText;
        }

        private Border BuildExpandedPanel()
        {
            expandedPanel = new Border
            {
                Margin = new Thickness(0, 14, 0, 0),
                Padding = new Thickness(0, 13, 0, 0),
                BorderBrush = new SolidColorBrush(ColorFromHex("#20FFFFFF")),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };

            StackPanel details = new StackPanel();
            expandedPanel.Child = details;
            details.Children.Add(BuildDetailRow("CPU 封装", out cpuLabel, out cpuValue));
            details.Children.Add(BuildDetailRow("显卡", out gpuLabel, out gpuValue));
            details.Children.Add(BuildDetailRow("电池", out batteryLabel, out batteryValue));

            noteText = Text(
                "离电时读取电池输出功率；插电时汇总可读取的核心部件。",
                10,
                FontWeights.Normal,
                ColorFromHex("#98A3B5"));
            noteText.TextWrapping = TextWrapping.Wrap;
            noteText.LineHeight = 16;
            noteText.Margin = new Thickness(1, 11, 1, 0);
            details.Children.Add(noteText);
            return expandedPanel;
        }

        private Grid BuildDetailRow(
            string label,
            out TextBlock labelBlock,
            out TextBlock valueBlock)
        {
            Grid row = new Grid
            {
                Margin = new Thickness(0, 4, 0, 4)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            labelBlock = Text(label, 10.5, FontWeights.Normal, ColorFromHex("#8F9BAD"));
            Grid.SetColumn(labelBlock, 0);
            row.Children.Add(labelBlock);

            valueBlock = Text("--", 10.5, FontWeights.Medium, ColorFromHex("#E5EAF2"));
            valueBlock.HorizontalAlignment = HorizontalAlignment.Right;
            valueBlock.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(valueBlock, 1);
            row.Children.Add(valueBlock);
            return row;
        }

        private ContextMenu BuildWindowContextMenu()
        {
            ContextMenu menu = CreateDarkContextMenu();

            detailsMenuItem = new MenuItem { Header = isExpanded ? "收起详情" : "展开详情" };
            detailsMenuItem.Click += (sender, args) => SetExpanded(!isExpanded);
            menu.Items.Add(detailsMenuItem);

            topmostMenuItem = new MenuItem
            {
                Header = "始终置顶",
                IsCheckable = true,
                IsChecked = isTopmost
            };
            topmostMenuItem.Click += (sender, args) => SetTopmost(topmostMenuItem.IsChecked);
            menu.Items.Add(topmostMenuItem);

            menu.Items.Add(new Separator());
            MenuItem exitItem = new MenuItem { Header = "退出" };
            exitItem.Click += (sender, args) => ExitApplication();
            menu.Items.Add(exitItem);
            return menu;
        }

        private static ContextMenu CreateDarkContextMenu()
        {
            ContextMenu menu = new ContextMenu
            {
                Background = new SolidColorBrush(ColorFromHex("#1B202B")),
                Foreground = new SolidColorBrush(ColorFromHex("#F0F3F8")),
                BorderBrush = new SolidColorBrush(ColorFromHex("#3A4250")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4)
            };

            Style itemStyle = new Style(typeof(MenuItem));
            itemStyle.Setters.Add(new Setter(ForegroundProperty, menu.Foreground));
            itemStyle.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(9, 5, 12, 5)));
            menu.Resources.Add(typeof(MenuItem), itemStyle);
            return menu;
        }

        private void HandleSourceInitialized(object? sender, EventArgs args)
        {
            windowHandle = new WindowInteropHelper(this).Handle;
            windowSource = HwndSource.FromHwnd(windowHandle);
            windowSource?.AddHook(WindowMessageHook);
            RegisterGlobalHotKey();
            CreateTrayIcon();
        }

        private void HandleLoaded(object sender, RoutedEventArgs args)
        {
            PositionWindow();
            monitor.Start();
        }

        private void PositionWindow()
        {
            if (settings.Left.HasValue && settings.Top.HasValue)
            {
                Left = settings.Left.Value;
                Top = settings.Top.Value;
                if (!IsFullyInsideVirtualScreen())
                {
                    MoveToDefaultPosition();
                }
            }
            else
            {
                MoveToDefaultPosition();
            }
        }

        private void MoveToDefaultPosition()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 16;
            Top = workArea.Top + 18;
        }

        private bool IsFullyInsideVirtualScreen()
        {
            double virtualLeft = SystemParameters.VirtualScreenLeft;
            double virtualTop = SystemParameters.VirtualScreenTop;
            double virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
            double virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;
            return Left + 24 >= virtualLeft
                && Top + 24 >= virtualTop
                && Left + Width - 24 <= virtualRight
                && Top + 40 <= virtualBottom;
        }

        private void RegisterGlobalHotKey()
        {
            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.AltRHotKeyId,
                NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyR))
            {
                registeredHotKeyId = NativeMethods.AltRHotKeyId;
                hotKeyDisplay = "ALT + R";
                return;
            }

            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.FallbackHotKeyId,
                NativeMethods.ModControl | NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyR))
            {
                registeredHotKeyId = NativeMethods.FallbackHotKeyId;
                hotKeyDisplay = "CTRL + ALT + R";
                ShowHotKeyFallbackNotice("Alt+R 已被其他程序占用，已改用 Ctrl+Alt+R。");
                return;
            }

            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.FallbackHotKeyId,
                NativeMethods.ModAlt | NativeMethods.ModShift | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyR))
            {
                registeredHotKeyId = NativeMethods.FallbackHotKeyId;
                hotKeyDisplay = "ALT + SHIFT + R";
                ShowHotKeyFallbackNotice("Alt+R 已被其他程序占用，已改用 Alt+Shift+R。");
                return;
            }

            hotKeyDisplay = "托盘";
        }

        private void ShowHotKeyFallbackNotice(string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                hotKeyText.Text = hotKeyDisplay;
                if (trayIcon != null)
                {
                    trayIcon.BalloonTipTitle = "快捷键冲突";
                    trayIcon.BalloonTipText = message;
                    trayIcon.ShowBalloonTip(3500);
                }
            }));
        }

        private IntPtr WindowMessageHook(
            IntPtr hwnd,
            int message,
            IntPtr wordParameter,
            IntPtr longParameter,
            ref bool handled)
        {
            if (message == NativeMethods.WmHotKey
                && wordParameter.ToInt32() == registeredHotKeyId)
            {
                ToggleOverlay();
                handled = true;
            }
            else if (showMessage != 0 && message == unchecked((int)showMessage))
            {
                Dispatcher.BeginInvoke(new Action(ShowOverlay));
                handled = true;
            }

            return IntPtr.Zero;
        }

        private void ToggleOverlay()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsVisible)
                {
                    Hide();
                }
                else
                {
                    ShowOverlay();
                }
            }));
        }

        private void ShowOverlay()
        {
            if (!IsVisible)
            {
                Show();
            }

            Topmost = false;
            Topmost = isTopmost;
        }

        private void CreateTrayIcon()
        {
            try
            {
                Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
                trayShowItem = new Forms.ToolStripMenuItem("显示 / 隐藏");
                trayShowItem.ShortcutKeyDisplayString = hotKeyDisplay;
                trayShowItem.Click += (sender, args) => ToggleOverlay();
                menu.Items.Add(trayShowItem);

                trayTopmostItem = new Forms.ToolStripMenuItem("始终置顶");
                trayTopmostItem.Checked = isTopmost;
                trayTopmostItem.Click += (sender, args) => SetTopmost(!isTopmost);
                menu.Items.Add(trayTopmostItem);
                menu.Items.Add(new Forms.ToolStripSeparator());

                Forms.ToolStripMenuItem exitItem = new Forms.ToolStripMenuItem("退出");
                exitItem.Click += (sender, args) => ExitApplication();
                menu.Items.Add(exitItem);

                trayIcon = new Forms.NotifyIcon
                {
                    Icon = CreateTrayIconImage(),
                    Text = "整机功率浮窗",
                    ContextMenuStrip = menu,
                    Visible = true
                };
                trayIcon.DoubleClick += (sender, args) => ToggleOverlay();
            }
            catch (Exception exception)
            {
                Log.Write("创建托盘图标失败", exception);
            }
        }

        private static Drawing.Icon CreateTrayIconImage()
        {
            using (Drawing.Bitmap bitmap = new Drawing.Bitmap(
                32,
                32,
                Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (Drawing.Graphics graphics = Drawing.Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(Drawing.Color.Transparent);
                using (Drawing.SolidBrush background = new Drawing.SolidBrush(
                    Drawing.Color.FromArgb(31, 39, 54)))
                {
                    graphics.FillEllipse(background, 1, 1, 30, 30);
                }

                Drawing.PointF[] bolt =
                {
                    new Drawing.PointF(17, 4),
                    new Drawing.PointF(8, 17),
                    new Drawing.PointF(15, 17),
                    new Drawing.PointF(13, 28),
                    new Drawing.PointF(24, 13),
                    new Drawing.PointF(17, 13)
                };
                using (Drawing.SolidBrush accent = new Drawing.SolidBrush(
                    Drawing.Color.FromArgb(51, 217, 199)))
                {
                    graphics.FillPolygon(accent, bolt);
                }

                IntPtr iconHandle = bitmap.GetHicon();
                try
                {
                    using (Drawing.Icon temporary = Drawing.Icon.FromHandle(iconHandle))
                    {
                        return (Drawing.Icon)temporary.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(iconHandle);
                }
            }
        }

        private void HandleSnapshotUpdated(PowerSnapshot snapshot)
        {
            Dispatcher.BeginInvoke(new Action(() => ApplySnapshot(snapshot)));
        }

        private void ApplySnapshot(PowerSnapshot snapshot)
        {
            if (snapshot.TotalWatts.HasValue)
            {
                valueText.Text = snapshot.TotalWatts.Value.ToString("0.0", CultureInfo.CurrentCulture);
            }
            else
            {
                valueText.Text = "--";
            }

            statusText.Text = snapshot.StatusText;
            SetStatusAppearance(snapshot.PrimaryKind);

            string powerContext;
            if (snapshot.BatteryPercent.HasValue)
            {
                powerContext = snapshot.IsOnBattery
                    ? string.Format(
                        CultureInfo.CurrentCulture,
                        "电量 {0:0}%",
                        snapshot.BatteryPercent.Value)
                    : string.Format(
                        CultureInfo.CurrentCulture,
                        "已接通电源 · {0:0}%",
                        snapshot.BatteryPercent.Value);
            }
            else
            {
                powerContext = snapshot.IsOnBattery ? "使用电池" : "已接通电源";
            }

            sourceText.Text = snapshot.IsOnBattery && snapshot.EstimatedBatteryRuntime.HasValue
                ? "预计还可使用 " + FormatRemainingTime(snapshot.EstimatedBatteryRuntime.Value)
                    + " · " + powerContext
                : snapshot.SourceText + " · " + powerContext;

            cpuValue.Text = FormatWatts(snapshot.CpuWatts);
            cpuValue.ToolTip = snapshot.CpuName;

            gpuLabel.Text = snapshot.GpuIsDiscrete
                ? "显卡（独显）"
                : snapshot.GpuWatts.HasValue ? "显卡（核显）" : "显卡";
            gpuValue.Text = FormatWatts(snapshot.GpuWatts);
            gpuValue.ToolTip = snapshot.GpuName;
            if (!snapshot.GpuIsDiscrete && snapshot.GpuWatts.HasValue)
            {
                gpuValue.Text += " · 不重复计入";
            }

            if (snapshot.BatteryDischargeWatts.HasValue)
            {
                string discharge = string.Format(
                    CultureInfo.CurrentCulture,
                    "{0:0.0} W",
                    snapshot.BatteryDischargeWatts.Value);
                batteryValue.Text = snapshot.EstimatedBatteryRuntime.HasValue
                    ? discharge + " · 约 "
                        + FormatRemainingTime(snapshot.EstimatedBatteryRuntime.Value)
                    : discharge + " · 放电中";
            }
            else if (snapshot.HasBattery)
            {
                batteryValue.Text = snapshot.BatteryPercent.HasValue
                    ? string.Format(
                        CultureInfo.CurrentCulture,
                        "电量 {0:0}%",
                        snapshot.BatteryPercent.Value)
                    : "已检测到电池";
            }
            else
            {
                batteryValue.Text = "未检测到电池";
            }

            noteText.Text = string.IsNullOrWhiteSpace(snapshot.Note)
                ? "离电时读取电池输出功率；插电时汇总可读取的核心部件。"
                : snapshot.Note;

            if (trayIcon != null)
            {
                string total = snapshot.TotalWatts.HasValue
                    ? snapshot.TotalWatts.Value.ToString("0.0", CultureInfo.CurrentCulture) + " W"
                    : "-- W";
                string trayText = snapshot.IsOnBattery && snapshot.EstimatedBatteryRuntime.HasValue
                    ? "整机功率 " + total + " · 预计 "
                        + FormatRemainingTime(snapshot.EstimatedBatteryRuntime.Value)
                    : "整机功率 " + total + " · " + snapshot.StatusText;
                trayIcon.Text = trayText.Length <= 63 ? trayText : trayText.Substring(0, 63);
            }
        }

        private void SetStatusAppearance(PrimaryPowerKind kind)
        {
            Color background;
            Color foreground;
            Color dot;

            if (kind == PrimaryPowerKind.BatteryRealtime)
            {
                background = ColorFromHex("#2432D19E");
                foreground = ColorFromHex("#A9F3DD");
                dot = ColorFromHex("#4CE0AF");
            }
            else if (kind == PrimaryPowerKind.ComponentEstimate)
            {
                background = ColorFromHex("#2AF5B84B");
                foreground = ColorFromHex("#FFD68A");
                dot = ColorFromHex("#F7BB52");
            }
            else
            {
                background = ColorFromHex("#263A4354");
                foreground = ColorFromHex("#C6CEDB");
                dot = ColorFromHex("#8A94A6");
            }

            statusBadge.Background = new SolidColorBrush(background);
            statusText.Foreground = new SolidColorBrush(foreground);
            statusDot.Fill = new SolidColorBrush(dot);
        }

        private static string FormatWatts(double? watts)
        {
            return watts.HasValue
                ? watts.Value.ToString("0.0", CultureInfo.CurrentCulture) + " W"
                : "未读取到";
        }

        private static string FormatRemainingTime(TimeSpan remaining)
        {
            int totalMinutes = (int)Math.Round(remaining.TotalMinutes);
            if (totalMinutes < 1)
            {
                return "不足 1 分钟";
            }

            if (totalMinutes < 60)
            {
                return totalMinutes.ToString(CultureInfo.CurrentCulture) + " 分钟";
            }

            int hours = totalMinutes / 60;
            int minutes = totalMinutes % 60;
            return minutes == 0
                ? hours.ToString(CultureInfo.CurrentCulture) + " 小时"
                : string.Format(
                    CultureInfo.CurrentCulture,
                    "{0} 小时 {1} 分",
                    hours,
                    minutes);
        }

        private void SetExpanded(bool expanded)
        {
            if (isExpanded == expanded)
            {
                return;
            }

            isExpanded = expanded;
            ApplyExpansionState();
            ScheduleSave();
        }

        private void ApplyExpansionState()
        {
            if (expandedPanel == null || chevronTransform == null || detailsMenuItem == null)
            {
                return;
            }

            expandedPanel.Visibility = isExpanded ? Visibility.Visible : Visibility.Collapsed;
            chevronTransform.Angle = isExpanded ? 180 : 0;
            detailsMenuItem.Header = isExpanded ? "收起详情" : "展开详情";
        }

        private void SetTopmost(bool topmost)
        {
            isTopmost = topmost;
            Topmost = isTopmost;
            if (topmostMenuItem != null)
            {
                topmostMenuItem.IsChecked = isTopmost;
            }

            if (trayTopmostItem != null)
            {
                trayTopmostItem.Checked = isTopmost;
            }

            ScheduleSave();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs args)
        {
            base.OnMouseLeftButtonDown(args);
            DependencyObject? source = args.OriginalSource as DependencyObject;
            if (source != null && IsInteractive(source))
            {
                return;
            }

            if (args.ButtonState == MouseButtonState.Pressed)
            {
                try
                {
                    DragMove();
                    ScheduleSave();
                }
                catch (InvalidOperationException)
                {
                    // The mouse button may have been released before DragMove began.
                }
            }
        }

        private static bool IsInteractive(DependencyObject source)
        {
            DependencyObject? current = source;
            while (current != null)
            {
                FrameworkElement? element = current as FrameworkElement;
                if (element != null
                    && string.Equals(element.Tag as string, "interactive", StringComparison.Ordinal))
                {
                    return true;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            return false;
        }

        private void HandleLocationChanged(object? sender, EventArgs args)
        {
            ScheduleSave();
        }

        private void ScheduleSave()
        {
            if (!IsLoaded)
            {
                return;
            }

            saveTimer.Stop();
            saveTimer.Start();
        }

        private void PersistSettings()
        {
            settings.Left = Left;
            settings.Top = Top;
            settings.IsExpanded = isExpanded;
            settings.Topmost = isTopmost;
            settingsStore.Save(settings);
        }

        private void HandleClosing(object? sender, System.ComponentModel.CancelEventArgs args)
        {
            if (!allowClose)
            {
                args.Cancel = true;
                Hide();
                return;
            }

            monitor.SnapshotUpdated -= HandleSnapshotUpdated;
            saveTimer.Stop();
            PersistSettings();

            if (registeredHotKeyId != 0)
            {
                NativeMethods.UnregisterHotKey(windowHandle, registeredHotKeyId);
                registeredHotKeyId = 0;
            }

            windowSource?.RemoveHook(WindowMessageHook);
            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.ContextMenuStrip?.Dispose();
                trayIcon.Icon?.Dispose();
                trayIcon.Dispose();
                trayIcon = null;
            }
        }

        private void ExitApplication()
        {
            allowClose = true;
            System.Windows.Application.Current.Shutdown();
        }

        private static TextBlock Text(
            string text,
            double fontSize,
            FontWeight weight,
            Color color)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = BodyFont,
                FontSize = fontSize,
                FontWeight = weight,
                Foreground = new SolidColorBrush(color)
            };
        }

        private static Color ColorFromHex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
    }
}
