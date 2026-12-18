using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using Forms = System.Windows.Forms;

namespace LaptopPowerOverlay
{
    internal sealed class OverlayWindow : Window
    {
        private const double TileWidth = 128;
        private const double HorizontalChrome = 48;
        private const int MaximumColumns = 6;

        private static readonly FontFamily DisplayFont = new FontFamily("Segoe UI Variable Display");
        private static readonly FontFamily BodyFont = new FontFamily("Microsoft YaHei UI");

        private readonly OverlaySettings settings;
        private readonly SettingsStore settingsStore;
        private readonly PowerMonitor monitor;
        private readonly uint showMessage;
        private readonly DispatcherTimer saveTimer;
        private readonly bool openCustomizeOnLoad;

        private WrapPanel metricsPanel = null!;
        private MenuItem topmostMenuItem = null!;
        private Forms.NotifyIcon? trayIcon;
        private Forms.ToolStripMenuItem? trayShowItem;
        private Forms.ToolStripMenuItem? trayTopmostItem;
        private HwndSource? windowSource;
        private IntPtr windowHandle;
        private List<string> selectedMetricIds;
        private PowerSnapshot? lastSnapshot;
        private int registeredHotKeyId;
        private string hotKeyDisplay = "ALT + F12";
        private bool allowClose;
        private bool isTopmost;

        public OverlayWindow(
            OverlaySettings settings,
            SettingsStore settingsStore,
            PowerMonitor monitor,
            uint showMessage,
            bool openCustomizeOnLoad)
        {
            this.settings = settings;
            this.settingsStore = settingsStore;
            this.monitor = monitor;
            this.showMessage = showMessage;
            this.openCustomizeOnLoad = openCustomizeOnLoad;
            if (settings.MetricMigrationVersion < 2
                && settings.MetricIds != null
                && settings.MetricIds.Count > 0)
            {
                settings.MetricIds = MetricCatalog.AddMemoryMetricForMigration(settings.MetricIds);
            }
            settings.MetricMigrationVersion = 2;
            selectedMetricIds = MetricCatalog.Normalize(settings.MetricIds);
            settings.MetricIds = new List<string>(selectedMetricIds);
            isTopmost = settings.Topmost;

            Title = "电脑状态";
            WindowStyle = WindowStyle.None;
            SizeToContent = SizeToContent.Height;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = isTopmost;
            WindowStartupLocation = WindowStartupLocation.Manual;

            Content = BuildContent();
            UpdateWindowWidth();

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
            metricsPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            return new Border
            {
                Margin = new Thickness(10),
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromArgb(214, 6, 6, 6)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 16,
                    ShadowDepth = 3,
                    Direction = 270,
                    Opacity = 0.42,
                    Color = Colors.Black
                },
                ContextMenu = BuildContextMenu(),
                Child = metricsPanel
            };
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = CreateDarkContextMenu();

            MenuItem customizeItem = new MenuItem
            {
                Header = "自定义显示..."
            };
            customizeItem.Click += (sender, args) => OpenCustomizeWindow();
            menu.Items.Add(customizeItem);

            topmostMenuItem = new MenuItem
            {
                Header = "始终置顶",
                IsCheckable = true,
                IsChecked = isTopmost
            };
            topmostMenuItem.Click += (sender, args) => SetTopmost(topmostMenuItem.IsChecked);
            menu.Items.Add(topmostMenuItem);

            menu.Items.Add(new Separator());
            MenuItem exitItem = new MenuItem
            {
                Header = "退出"
            };
            exitItem.Click += (sender, args) => ExitApplication();
            menu.Items.Add(exitItem);
            return menu;
        }

        private static ContextMenu CreateDarkContextMenu()
        {
            ContextMenu menu = new ContextMenu
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#181818")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F2F2F2")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#414141")),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                FontFamily = BodyFont
            };

            Style itemStyle = new Style(typeof(MenuItem));
            itemStyle.Setters.Add(new Setter(ForegroundProperty, menu.Foreground));
            itemStyle.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(10, 6, 18, 6)));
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
            if (openCustomizeOnLoad)
            {
                Dispatcher.BeginInvoke(new Action(OpenCustomizeWindow));
            }
        }

        private void RegisterGlobalHotKey()
        {
            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.AltF12HotKeyId,
                NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyF12))
            {
                registeredHotKeyId = NativeMethods.AltF12HotKeyId;
                hotKeyDisplay = "ALT + F12";
                return;
            }

            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.FallbackHotKeyId,
                NativeMethods.ModControl | NativeMethods.ModAlt | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyF12))
            {
                registeredHotKeyId = NativeMethods.FallbackHotKeyId;
                hotKeyDisplay = "CTRL + ALT + F12";
                ShowHotKeyFallbackNotice("Alt+F12 已被其他程序占用，已改用 Ctrl+Alt+F12。");
                return;
            }

            if (NativeMethods.RegisterHotKey(
                windowHandle,
                NativeMethods.FallbackHotKeyId,
                NativeMethods.ModAlt | NativeMethods.ModShift | NativeMethods.ModNoRepeat,
                NativeMethods.VirtualKeyF12))
            {
                registeredHotKeyId = NativeMethods.FallbackHotKeyId;
                hotKeyDisplay = "ALT + SHIFT + F12";
                ShowHotKeyFallbackNotice("Alt+F12 已被其他程序占用，已改用 Alt+Shift+F12。");
                return;
            }

            hotKeyDisplay = "托盘";
        }

        private void ShowHotKeyFallbackNotice(string message)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (trayShowItem != null)
                {
                    trayShowItem.ShortcutKeyDisplayString = hotKeyDisplay;
                }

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

                Forms.ToolStripMenuItem customizeItem = new Forms.ToolStripMenuItem("自定义显示...");
                customizeItem.Click += (sender, args) => OpenCustomizeWindow();
                menu.Items.Add(customizeItem);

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
                    Text = "电脑状态",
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
                    Drawing.Color.FromArgb(12, 12, 12)))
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
                using (Drawing.SolidBrush accent = new Drawing.SolidBrush(Drawing.Color.White))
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

        private void OpenCustomizeWindow()
        {
            CustomizeWindow dialog = new CustomizeWindow(
                selectedMetricIds,
                ApplyMetricSelection);
            dialog.Owner = this;
            dialog.ShowDialog();
        }

        private void ApplyMetricSelection(List<string> metricIds)
        {
            selectedMetricIds = MetricCatalog.Normalize(metricIds);
            settings.MetricIds = new List<string>(selectedMetricIds);
            UpdateWindowWidth();
            KeepWindowInsideScreen();
            RenderSnapshot(lastSnapshot);
            ScheduleSave();
        }

        private void UpdateWindowWidth()
        {
            int columns = Math.Max(1, Math.Min(MaximumColumns, selectedMetricIds.Count));
            Width = HorizontalChrome + columns * TileWidth;
        }

        private void HandleSnapshotUpdated(PowerSnapshot snapshot)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                lastSnapshot = snapshot;
                RenderSnapshot(snapshot);
            }));
        }

        private void RenderSnapshot(PowerSnapshot? snapshot)
        {
            metricsPanel.Children.Clear();
            if (snapshot == null)
            {
                metricsPanel.Children.Add(BuildMetricTile(
                    new MetricDisplay("状态", "正在读取", "等待第一组传感器数据"),
                    0));
                return;
            }

            int tileIndex = 0;
            foreach (string metricId in selectedMetricIds)
            {
                MetricDisplay display = MetricCatalog.Resolve(metricId, snapshot);
                metricsPanel.Children.Add(BuildMetricTile(display, tileIndex));
                tileIndex++;
            }

            UpdateTrayText(snapshot);
        }

        private static Border BuildMetricTile(MetricDisplay display, int index)
        {
            StackPanel content = new StackPanel();
            content.Children.Add(new TextBlock
            {
                Text = display.Label,
                FontFamily = BodyFont,
                FontSize = 9.5,
                FontWeight = FontWeights.Medium,
                Foreground = Brush("#8B8B8B"),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            TextBlock value = new TextBlock
            {
                Text = display.Value,
                FontFamily = DisplayFont,
                FontSize = display.Value.Length > 11
                    ? 12.5
                    : display.Value.Length > 8 ? 14 : 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#F5F5F5"),
                Margin = new Thickness(0, 4, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = display.ToolTip
            };
            content.Children.Add(value);

            Border tile = new Border
            {
                Width = TileWidth,
                Padding = new Thickness(11, 9, 10, 9),
                BorderBrush = Brush("#1FFFFFFF"),
                BorderThickness = new Thickness(0, 0, 1, 0),
                Child = content,
                ToolTip = display.ToolTip
            };
            return tile;
        }

        private void UpdateTrayText(PowerSnapshot snapshot)
        {
            if (trayIcon == null)
            {
                return;
            }

            string total = snapshot.TotalWatts.HasValue
                ? snapshot.TotalWatts.Value.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)
                    + " W"
                : "-- W";
            string text = "电脑状态 " + total + " · " + hotKeyDisplay;
            trayIcon.Text = text.Length <= 63 ? text : text.Substring(0, 63);
        }

        private void PositionWindow()
        {
            if (settings.Left.HasValue && settings.Top.HasValue)
            {
                Left = settings.Left.Value;
                Top = settings.Top.Value;
                KeepWindowInsideScreen();
                return;
            }

            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 16;
            Top = workArea.Top + 18;
        }

        private void KeepWindowInsideScreen()
        {
            if (!IsLoaded && double.IsNaN(Left))
            {
                return;
            }

            double virtualLeft = SystemParameters.VirtualScreenLeft;
            double virtualTop = SystemParameters.VirtualScreenTop;
            double virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
            double virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;
            Left = Math.Max(virtualLeft + 4, Math.Min(Left, virtualRight - Width - 4));
            Top = Math.Max(virtualTop + 4, Math.Min(Top, virtualBottom - 90));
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
            if (args.ButtonState != MouseButtonState.Pressed)
            {
                return;
            }

            try
            {
                DragMove();
                ScheduleSave();
            }
            catch (InvalidOperationException)
            {
                // The button may have been released before the drag started.
            }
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
            settings.IsExpanded = false;
            settings.Topmost = isTopmost;
            settings.MetricIds = new List<string>(selectedMetricIds);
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

        private static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
