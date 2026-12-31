using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using F = System.Windows.Forms;
using DrawingColor = System.Drawing.Color;
using DrawingPoint = System.Drawing.Point;

namespace MonitorShade
{
    internal sealed class TrayBrightness : Window
    {
        private sealed class Row
        {
            internal readonly StackPanel Panel = new StackPanel { Margin = new Thickness(0, 7, 0, 4) };
            internal readonly TextBlock Label = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
            internal readonly TextBlock Detail = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
            internal readonly TextBlock Number = new TextBlock { Margin = new Thickness(8, 0, 0, 0), FontWeight = FontWeights.SemiBold };
            internal readonly Slider Slider = new Slider { Maximum = 100, TickFrequency = 1, IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 10 };

            internal Row(Action<int> set)
            {
                var header = new DockPanel();
                DockPanel.SetDock(Number, Dock.Right);
                header.Children.Add(Number);
                header.Children.Add(Label);
                Detail.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                Panel.Children.Add(header);
                Panel.Children.Add(Detail);
                Panel.Children.Add(Slider);
                Slider.ValueChanged += delegate { set((int)Slider.Value); };
            }

            internal void Update(string label, string detail, int value, bool enabled, bool showValue)
            {
                Label.Text = label;
                Label.ToolTip = label;
                Detail.Text = detail;
                Detail.ToolTip = detail;
                Detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
                Number.Text = showValue ? value.ToString(CultureInfo.CurrentCulture) + "%" : "—";
                AutomationProperties.SetName(Slider, label);
                Slider.IsEnabled = enabled;
                Slider.Value = value;
            }
        }

        private readonly BrightnessPage brightness;
        private readonly TextBlock heading, status;
        private readonly Button settings, close;
        private readonly CheckBox sync;
        private readonly StackPanel rows;
        private readonly Dictionary<string, Row> sliders = new Dictionary<string, Row>();
        private DrawingPoint anchor;
        private Rectangle screenBounds, workArea;
        private double dpi;
        private IntPtr handle;
        private bool updating, updateQueued;

        internal TrayBrightness(BrightnessPage brightness, Action openSettings)
        {
            this.brightness = brightness;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SizeToContent = SizeToContent.Height;
            ShowInTaskbar = false;
            Topmost = true;
            UseLayoutRounding = true;
            Title = Program.ProductName;
            Border surface;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MonitorShade.TrayBrightness.xaml"))
                surface = (Border)XamlReader.Load(stream);
            Content = surface;
            TextPresentation.Apply(surface, false);
            heading = (TextBlock)surface.FindName("Heading");
            status = (TextBlock)surface.FindName("Status");
            settings = (Button)surface.FindName("SettingsButton");
            close = (Button)surface.FindName("CloseButton");
            sync = (CheckBox)surface.FindName("SyncToggle");
            rows = (StackPanel)surface.FindName("Rows");
            close.Click += delegate { Hide(); };
            settings.Click += delegate { Hide(); openSettings(); };
            sync.Click += delegate { brightness.TraySyncEnabled = sync.IsChecked == true; Update(); };
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; Hide(); }
            };
            Deactivated += delegate { if (IsVisible) Hide(); };
            IsVisibleChanged += delegate { if (IsVisible) brightness.BrightnessChanged += QueueUpdate; else brightness.BrightnessChanged -= QueueUpdate; };
            SizeChanged += delegate { if (IsVisible) Position(ActualHeight, false); };
        }

        internal void ApplyAppearance(bool light, string font)
        {
            var palette = NativePalette.Resolve(light);
            Resources["Panel"] = Brush(palette.Background);
            Resources["Ink"] = Brush(palette.Text);
            Resources["Edge"] = Brush(palette.Focus);
            Resources["Muted"] = Brush(palette.Muted);
            Resources["Hover"] = Brush(SystemParameters.HighContrast ? palette.Background : palette.Hover);
            Resources["Accent"] = Brush(SystemParameters.HighContrast ? palette.Hover : palette.Text);
            FontFamily = TextPresentation.KoreanFamily(font, TextPresentation.HasWindowsFont);
            heading.Text = UiText.Translate("밝기");
            settings.Content = UiText.Translate("설정 열기");
            sync.Content = UiText.Translate("밝기 동기화");
            close.ToolTip = UiText.Translate("닫기");
            AutomationProperties.SetName(close, (string)close.ToolTip);
        }

        internal void ShowNear(DrawingPoint anchor)
        {
            this.anchor = anchor;
            var screen = F.Screen.FromPoint(anchor);
            screenBounds = screen.Bounds;
            workArea = screen.WorkingArea;
            dpi = MonitorDpi(anchor);
            Width = Math.Max(1, Math.Min(352, (workArea.Width - 16) / dpi));
            MaxHeight = Math.Max(1, (workArea.Height - 16) / dpi);
            Update();
            var root = (FrameworkElement)Content;
            root.Measure(new System.Windows.Size(Width, MaxHeight));
            handle = new WindowInteropHelper(this).EnsureHandle();
            // Move the HWND in physical pixels before showing so WPF uses the tray monitor's DPI.
            Position(root.DesiredSize.Height, true);
            Show();
            Position(ActualHeight, false);
            Activate();
            if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
                root.BeginAnimation(OpacityProperty, new DoubleAnimation(.8, 1, TimeSpan.FromMilliseconds(120)) {
                    FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            var first = sliders.Values.Select(row => row.Slider).FirstOrDefault(slider => slider.IsEnabled);
            if (first != null) first.Focus(); else close.Focus();
        }

        internal void Verify(Action<bool, string> check)
        {
            ApplyAppearance(true, "SUIT");
            Update();
            ((FrameworkElement)Content).Measure(new System.Windows.Size(352, 480));
            check(rows.IsMeasureValid && sliders.Count == 3 && sliders["master"].Slider.Value == 74,
                "Tray brightness loads the real panel and shows one group slider and two monitors");
            sliders["master"].Slider.Value = 62;
            Update();
            check(brightness.Readouts().All(m => m.Percent == 62), "Tray group slider uses the DDC queue for both linked monitors");
            brightness.TraySyncEnabled = false;
            sliders["preview-2"].Slider.Value = 33;
            Update();
            check(brightness.Readouts().First(m => m.Id == "preview-2").Percent == 33 &&
                brightness.Readouts().First(m => m.Id == "preview-1").Percent == 62,
                "Tray per-monitor slider stays independent when synchronization is off");
            brightness.PreviewDiscovery(1);
            Update();
            check(!sliders.ContainsKey("master") && !sliders["new-monitor"].Slider.IsEnabled &&
                sliders["new-monitor"].Number.Text == "—", "Tray panel disables an unsupported monitor without showing a false zero");
            brightness.PreviewDiscovery(4);
            Update();
            check(sliders.Count == 0 && status.Text == UiText.Translate("연결된 모니터가 없습니다.") && !sync.IsEnabled,
                "The tray panel has a usable empty state");
            brightness.PreviewDiscovery(3);
            brightness.TraySyncEnabled = true;
        }

        private void Position(double height, bool sizeWindow)
        {
            var size = new System.Drawing.Size((int)Math.Ceiling(Width * dpi), (int)Math.Ceiling(height * dpi));
            Rectangle bounds = Place(anchor, screenBounds, workArea, size, (int)Math.Round(8 * dpi));
            Native.SetWindowPos(handle, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, sizeWindow ? 0x0014u : 0x0015u);
        }

        private void QueueUpdate()
        {
            if (updateQueued) return;
            updateQueued = true;
            Dispatcher.BeginInvoke(new Action(delegate {
                updateQueued = false;
                if (IsVisible) Update();
            }));
        }

        internal void Update()
        {
            updating = true;
            try
            {
                var monitors = brightness.Readouts();
                sync.IsChecked = brightness.TraySyncEnabled;
                sync.IsEnabled = monitors.Any(m => m.CanAdjust);
                var linked = monitors.Where(m => m.Supported && m.Selected).ToArray();
                var keys = new List<string>();
                if (linked.Length > 1)
                {
                    bool canControl = linked.Any(m => m.CanAdjust);
                    AddRow(keys, "master", "전체 밝기", "", linked.Max(m => m.Percent), canControl, canControl);
                }
                for (int index = 0; index < monitors.Length; index++)
                {
                    var m = monitors[index];
                    string label = monitors.Length == 2 && monitors[0].X != monitors[1].X
                        ? UiText.Translate(index == 0 ? "왼쪽 모니터" : "오른쪽 모니터")
                        : UiText.Translate("모니터") + " " + (index + 1);
                    string detail = m.Supported ? m.Name : m.Name + " · " + UiText.Translate(string.IsNullOrEmpty(m.Status) ? "DDC/CI 사용 불가" : m.Status);
                    AddRow(keys, m.Id, label, detail, m.Percent, m.CanAdjust, m.Supported);
                }
                foreach (string id in sliders.Keys.Except(keys).ToArray())
                {
                    bool focused = sliders[id].Slider.IsKeyboardFocusWithin;
                    rows.Children.Remove(sliders[id].Panel);
                    sliders.Remove(id);
                    if (focused) close.Focus();
                }
                status.Text = UiText.Translate(brightness.TrayStatus);
                status.Visibility = string.IsNullOrEmpty(status.Text) ? Visibility.Collapsed : Visibility.Visible;
            }
            finally { updating = false; }
        }

        private void AddRow(List<string> keys, string id, string label, string detail, int value, bool enabled, bool showValue)
        {
            Row row;
            if (!sliders.TryGetValue(id, out row))
            {
                row = new Row(percent => { if (!updating) brightness.WebBrightness(id, percent, false); });
                sliders.Add(id, row);
            }
            row.Update(UiText.Translate(label), detail, value, enabled, showValue);
            int index = keys.Count;
            if (rows.Children.IndexOf(row.Panel) != index)
            {
                bool focused = row.Slider.IsKeyboardFocusWithin;
                rows.Children.Remove(row.Panel);
                rows.Children.Insert(index, row.Panel);
                if (focused && enabled) row.Slider.Focus();
            }
            keys.Add(id);
        }

        internal static Rectangle Place(DrawingPoint anchor, Rectangle screen, Rectangle work, System.Drawing.Size size, int gap)
        {
            int x = anchor.X - size.Width / 2;
            int y = anchor.Y - size.Height - gap;
            if (anchor.Y < work.Top || (y < work.Top && anchor.Y < work.Bottom)) y = anchor.Y + gap;
            if (anchor.X < work.Left) x = anchor.X + gap;
            else if (anchor.X >= work.Right && work.Right < screen.Right) x = anchor.X - size.Width - gap;
            x = Math.Max(work.Left, Math.Min(x, work.Right - size.Width - gap));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - size.Height - gap));
            return new Rectangle(x, y, size.Width, size.Height);
        }

        private static double MonitorDpi(DrawingPoint point)
        {
            uint horizontal, vertical;
            return GetDpiForMonitor(MonitorFromPoint(point, 2), 0, out horizontal, out vertical) == 0 ? horizontal / 96.0 : 1;
        }

        private static SolidColorBrush Brush(DrawingColor color)
        { return new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.R, color.G, color.B)); }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(DrawingPoint point, uint flags);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    }
}
