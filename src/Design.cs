using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;

namespace Lunalo
{
    class Design
    {
        public static Brush Color(string code) => (Brush)new BrushConverter().ConvertFromString(code);
        public readonly Brush Ink, Muted, Accent, Paper, Line, Surface, Contrast;
        public Design(bool light)
        {
            Ink = Color(light ? "#101B2E" : "#F2F6FC");
            Muted = Color(light ? "#4E6076" : "#A6B6CA");
            Accent = Color(light ? "#435D83" : "#BAD6FA");
            Paper = light ? new LinearGradientBrush(new GradientStopCollection {
                new GradientStop(Colors.White,0),
                new GradientStop(System.Windows.Media.Color.FromRgb(245,248,252),.38),
                new GradientStop(System.Windows.Media.Color.FromRgb(225,231,241),1)
            },90) : Color("#080F1D");
            Line = Color(light ? "#ABBACF" : "#314159");
            Surface = Color(light ? "#D5DFEB" : "#14233A");
            Contrast = light ? Brushes.White : Color("#071222");
        }

        public TextBlock Label(string text, double size = 14, Brush brush = null) => new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = brush ?? Ink,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        static readonly ControlTemplate Template = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
 <Border Background='{TemplateBinding Background}' CornerRadius='17' Padding='{TemplateBinding Padding}'>
 <Grid><Border x:Name='Hover' Margin='-6,-3' CornerRadius='13'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid></Border>
 <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Hover' Property='Background' Value='#229BBDE2'/></Trigger>
 <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.65'/></Trigger>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Hover' Property='Background' Value='#409BBDE2'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        public Button Button(string text, string hint, Action action, bool glyph = false, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                ToolTip = hint,
                Template = Template,
                Height = 34,
                MinWidth = 34,
                FontSize = glyph ? 16 : 13,
                Padding = new Thickness(glyph ? 6 : 14, 4, glyph ? 6 : 14, 4),
                Margin = new Thickness(2, 0, 2, 0),
                Background = primary ? Accent : glyph ? Brushes.Transparent : Surface,
                Foreground = primary ? Contrast : Ink,
                FontFamily = new FontFamily(glyph ? "Segoe Fluent Icons" : "Segoe UI"),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            System.Windows.Automation.AutomationProperties.SetName(b, hint);
            b.Click += (s, e) => action();
            return b;
        }

        public static StackPanel Row(params UIElement[] items)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            foreach (var i in items)
                row.Children.Add(i);
            return row;
        }

        public static void Fade(UIElement e) => e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(160)));
        public static IntPtr Protect(Window window)
        {
            var h = new WindowInteropHelper(window).Handle;
            Desktop.SetWindowDisplayAffinity(h, 17);
            return h;
        }

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr h, int index, int bits);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, int flags);
        public Window Point(System.Drawing.Rectangle rect, string label)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                Width = 100,
                Height = 80,
                IsHitTestVisible = false
            };
            var ring = new Border
            {
                BorderBrush = Color("#7594BF"),
                BorderThickness = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Background = Color("#228CB9ED"),
                Margin = new Thickness(3, 27, 3, 3)
            };
            var tag = new Border
            {
                Child = Label(label, 12, Color("#101D30")),
                Background = Color("#E3EBF7"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 3, 9, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };
            w.Content = new Grid
            {
                Children =
                {
                    ring,
                    tag
                }
            };
            w.SourceInitialized += (s, e) =>
            {
                var h = Protect(w);
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080000A0);
                SetWindowPos(h, new IntPtr(-1), rect.X - 6, rect.Y - 30, rect.Width + 12, rect.Height + 36, 16);
            };
            w.Show();
            Fade(ring);
            return w;
        }
    }
}
