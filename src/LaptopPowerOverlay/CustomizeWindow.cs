using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace LaptopPowerOverlay
{
    internal sealed class CustomizeWindow : Window
    {
        private static readonly FontFamily BodyFont = new FontFamily("Microsoft YaHei UI");
        private readonly Action<List<string>> onSave;
        private readonly List<MetricOption> available = new List<MetricOption>();
        private readonly List<MetricOption> selected = new List<MetricOption>();
        private ListBox availableList = null!;
        private ListBox selectedList = null!;

        public CustomizeWindow(
            IEnumerable<string> currentMetricIds,
            Action<List<string>> onSave)
        {
            this.onSave = onSave;
            foreach (string metricId in MetricCatalog.Normalize(currentMetricIds))
            {
                MetricOption? option = MetricCatalog.All.FirstOrDefault(item =>
                    string.Equals(item.Id, metricId, StringComparison.OrdinalIgnoreCase));
                if (option != null)
                {
                    selected.Add(option);
                }
            }

            available.AddRange(MetricCatalog.All.Where(option =>
                !selected.Any(chosen => chosen.Id == option.Id)));

            Title = "自定义弹窗信息";
            Width = 720;
            Height = 620;
            MinWidth = 650;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid("#101010");
            Foreground = Solid("#F2F2F2");
            FontFamily = BodyFont;
            ResizeMode = ResizeMode.CanResizeWithGrip;

            Content = BuildLayout();
            RefreshLists();
            SourceInitialized += (sender, args) =>
                NativeMethods.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
        }

        private Grid BuildLayout()
        {
            Grid root = new Grid
            {
                Margin = new Thickness(22)
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel header = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 16)
            };
            header.Children.Add(Text("自定义弹窗信息", 22, FontWeights.SemiBold, "#FFFFFF"));
            header.Children.Add(Text(
                "选择要显示的指标。右侧列表从上到下就是悬浮窗中的排列顺序。",
                11.5,
                FontWeights.Normal,
                "#9A9A9A"));
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            Grid editor = new Grid();
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(94) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(editor, 1);
            root.Children.Add(editor);

            editor.Children.Add(BuildListPanel(
                "可选指标",
                "双击可直接添加",
                out availableList));
            availableList.MouseDoubleClick += (sender, args) => AddSelected();

            StackPanel actions = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0)
            };
            actions.Children.Add(ActionButton("添加 →", AddSelected));
            actions.Children.Add(ActionButton("← 移除", RemoveSelected));
            actions.Children.Add(ActionButton("上移", MoveSelectedUp));
            actions.Children.Add(ActionButton("下移", MoveSelectedDown));
            Grid.SetColumn(actions, 1);
            editor.Children.Add(actions);

            Grid rightPanel = BuildListPanel(
                "弹窗中显示",
                "按当前顺序显示",
                out selectedList);
            selectedList.MouseDoubleClick += (sender, args) => RemoveSelected();
            Grid.SetColumn(rightPanel, 2);
            editor.Children.Add(rightPanel);

            WrapPanel presets = new WrapPanel
            {
                Margin = new Thickness(0, 16, 0, 14)
            };
            presets.Children.Add(Text(
                "预设：",
                11,
                FontWeights.Medium,
                "#8F8F8F"));
            foreach (string presetName in new[] { "推荐", "极简", "游戏", "散热", "续航", "完整" })
            {
                Button presetButton = ActionButton(presetName, () => ApplyPreset(presetName));
                presetButton.Margin = new Thickness(8, 0, 0, 0);
                presetButton.MinWidth = 68;
                presets.Children.Add(presetButton);
            }

            Grid.SetRow(presets, 2);
            root.Children.Add(presets);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock hint = Text(
                "可随时右键悬浮窗重新调整",
                10.5,
                FontWeights.Normal,
                "#7F7F7F");
            hint.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hint, 0);
            footer.Children.Add(hint);

            Button cancel = ActionButton("取消", Close);
            cancel.MinWidth = 86;
            cancel.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(cancel, 1);
            footer.Children.Add(cancel);

            Button save = ActionButton("保存", SaveAndClose);
            save.MinWidth = 86;
            save.Background = Solid("#F2F2F2");
            save.Foreground = Solid("#101010");
            Grid.SetColumn(save, 2);
            footer.Children.Add(save);

            Grid.SetRow(footer, 3);
            root.Children.Add(footer);
            return root;
        }

        private static Grid BuildListPanel(
            string title,
            string subtitle,
            out ListBox listBox)
        {
            Grid panel = new Grid();
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            StackPanel heading = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            heading.Children.Add(Text(title, 13, FontWeights.SemiBold, "#F2F2F2"));
            heading.Children.Add(Text(subtitle, 9.5, FontWeights.Normal, "#838383"));
            Grid.SetRow(heading, 0);
            panel.Children.Add(heading);

            listBox = new ListBox
            {
                Background = Solid("#181818"),
                Foreground = Solid("#EDEDED"),
                BorderBrush = Solid("#3A3A3A"),
                BorderThickness = new Thickness(1),
                FontFamily = BodyFont,
                FontSize = 11.5,
                Padding = new Thickness(4),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemContainerStyle = BuildListItemStyle()
            };
            Grid.SetRow(listBox, 1);
            panel.Children.Add(listBox);
            return panel;
        }

        private static Style BuildListItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(ForegroundProperty, Solid("#EDEDED")));
            style.Setters.Add(new Setter(PaddingProperty, new Thickness(9, 6, 9, 6)));
            style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
            style.Setters.Add(new Setter(MarginProperty, new Thickness(1)));

            Trigger selected = new Trigger
            {
                Property = ListBoxItem.IsSelectedProperty,
                Value = true
            };
            selected.Setters.Add(new Setter(BackgroundProperty, Solid("#34FFFFFF")));
            selected.Setters.Add(new Setter(ForegroundProperty, Solid("#FFFFFF")));
            style.Triggers.Add(selected);
            return style;
        }

        private static Button ActionButton(string text, Action action)
        {
            Button button = new Button
            {
                Content = text,
                Background = Solid("#292929"),
                Foreground = Solid("#F2F2F2"),
                BorderBrush = Solid("#4A4A4A"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 7, 11, 7),
                Margin = new Thickness(0, 4, 0, 4),
                FontFamily = BodyFont,
                FontSize = 11,
                Cursor = Cursors.Hand
            };
            button.Click += (sender, args) => action();
            return button;
        }

        private void RefreshLists()
        {
            int availableIndex = availableList.SelectedIndex;
            int selectedIndex = selectedList.SelectedIndex;
            availableList.ItemsSource = available.Select(item => item.DisplayText).ToList();
            selectedList.ItemsSource = selected.Select(item => item.DisplayText).ToList();
            if (availableIndex >= 0 && availableIndex < available.Count)
            {
                availableList.SelectedIndex = availableIndex;
            }

            if (selectedIndex >= 0 && selectedIndex < selected.Count)
            {
                selectedList.SelectedIndex = selectedIndex;
            }
        }

        private void AddSelected()
        {
            int index = availableList.SelectedIndex;
            if (index < 0 || index >= available.Count)
            {
                return;
            }

            MetricOption option = available[index];
            available.RemoveAt(index);
            selected.Add(option);
            RefreshLists();
            selectedList.SelectedIndex = selected.Count - 1;
        }

        private void RemoveSelected()
        {
            int index = selectedList.SelectedIndex;
            if (index < 0 || index >= selected.Count)
            {
                return;
            }

            MetricOption option = selected[index];
            selected.RemoveAt(index);
            available.Add(option);
            List<MetricOption> sortedAvailable = available
                .OrderBy(item => IndexOfMetric(item.Id))
                .ToList();
            available.Clear();
            available.AddRange(sortedAvailable);
            RefreshLists();
        }

        private void MoveSelectedUp()
        {
            int index = selectedList.SelectedIndex;
            if (index <= 0 || index >= selected.Count)
            {
                return;
            }

            MetricOption option = selected[index];
            selected[index] = selected[index - 1];
            selected[index - 1] = option;
            RefreshLists();
            selectedList.SelectedIndex = index - 1;
        }

        private void MoveSelectedDown()
        {
            int index = selectedList.SelectedIndex;
            if (index < 0 || index >= selected.Count - 1)
            {
                return;
            }

            MetricOption option = selected[index];
            selected[index] = selected[index + 1];
            selected[index + 1] = option;
            RefreshLists();
            selectedList.SelectedIndex = index + 1;
        }

        private void ApplyPreset(string presetName)
        {
            selected.Clear();
            foreach (string metricId in MetricCatalog.GetPreset(presetName))
            {
                MetricOption? option = MetricCatalog.All.FirstOrDefault(item => item.Id == metricId);
                if (option != null)
                {
                    selected.Add(option);
                }
            }

            available.Clear();
            available.AddRange(MetricCatalog.All.Where(option =>
                !selected.Any(chosen => chosen.Id == option.Id)));
            RefreshLists();
        }

        private void SaveAndClose()
        {
            if (selected.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "至少保留一个弹窗指标。",
                    "无法保存",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            onSave(selected.Select(option => option.Id).ToList());
            Close();
        }

        private static int IndexOfMetric(string id)
        {
            for (int index = 0; index < MetricCatalog.All.Count; index++)
            {
                if (MetricCatalog.All[index].Id == id)
                {
                    return index;
                }
            }

            return int.MaxValue;
        }

        private static TextBlock Text(
            string text,
            double fontSize,
            FontWeight weight,
            string color)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = BodyFont,
                FontSize = fontSize,
                FontWeight = weight,
                Foreground = Solid(color)
            };
        }

        private static SolidColorBrush Solid(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
