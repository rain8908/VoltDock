using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using VoltDock.Models;

namespace VoltDock.UI
{
    internal static class VectorVisuals
    {
        public static FrameworkElement CreateDeviceIcon(DeviceKind kind, double size, Brush stroke)
        {
            var canvas = new Canvas
            {
                Width = 20,
                Height = 20
            };

            const double sw = 1.75;
            switch (kind)
            {
                case DeviceKind.Mouse:
                    var body = new Rectangle
                    {
                        Width = 10,
                        Height = 15.6,
                        RadiusX = 5,
                        RadiusY = 5,
                        Stroke = stroke,
                        StrokeThickness = sw
                    };
                    Canvas.SetLeft(body, 5);
                    Canvas.SetTop(body, 2.2);
                    canvas.Children.Add(body);
                    canvas.Children.Add(MakeLine(10, 5.6, 10, 8.6, stroke, sw));
                    break;

                case DeviceKind.Keyboard:
                    var kb = new Rectangle
                    {
                        Width = 16.4,
                        Height = 10.4,
                        RadiusX = 2.2,
                        RadiusY = 2.2,
                        Stroke = stroke,
                        StrokeThickness = sw
                    };
                    Canvas.SetLeft(kb, 1.8);
                    Canvas.SetTop(kb, 4.8);
                    canvas.Children.Add(kb);
                    canvas.Children.Add(MakeLine(5, 8.4, 5.8, 8.4, stroke, sw));
                    canvas.Children.Add(MakeLine(8.6, 8.4, 9.4, 8.4, stroke, sw));
                    canvas.Children.Add(MakeLine(12.2, 8.4, 13, 8.4, stroke, sw));
                    canvas.Children.Add(MakeLine(6.2, 12.1, 13.8, 12.1, stroke, sw));
                    break;

                case DeviceKind.Headset:
                    var band = new Path
                    {
                        Data = Geometry.Parse("M 3,11 A 7,7 0 0 1 17,11"),
                        Stroke = stroke,
                        StrokeThickness = sw,
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round
                    };
                    canvas.Children.Add(band);
                    var leftCup = new Rectangle { Width = 4, Height = 6, RadiusX = 1.8, RadiusY = 1.8, Stroke = stroke, StrokeThickness = sw };
                    Canvas.SetLeft(leftCup, 2.4);
                    Canvas.SetTop(leftCup, 11);
                    var rightCup = new Rectangle { Width = 4, Height = 6, RadiusX = 1.8, RadiusY = 1.8, Stroke = stroke, StrokeThickness = sw };
                    Canvas.SetLeft(rightCup, 13.6);
                    Canvas.SetTop(rightCup, 11);
                    canvas.Children.Add(leftCup);
                    canvas.Children.Add(rightCup);
                    break;

                case DeviceKind.Gamepad:
                    var pad = new Rectangle { Width = 16, Height = 9.4, RadiusX = 4.2, RadiusY = 4.2, Stroke = stroke, StrokeThickness = sw };
                    Canvas.SetLeft(pad, 2);
                    Canvas.SetTop(pad, 5.3);
                    canvas.Children.Add(pad);
                    canvas.Children.Add(MakeLine(5.4, 10, 8.4, 10, stroke, sw));
                    canvas.Children.Add(MakeLine(6.9, 8.5, 6.9, 11.5, stroke, sw));
                    canvas.Children.Add(MakeDot(13.2, 8.9, 1.5, stroke));
                    canvas.Children.Add(MakeDot(14.8, 10.9, 1.5, stroke));
                    break;

                case DeviceKind.Laptop:
                    var screen = new Rectangle { Width = 14, Height = 9.2, RadiusX = 1.6, RadiusY = 1.6, Stroke = stroke, StrokeThickness = sw };
                    Canvas.SetLeft(screen, 3);
                    Canvas.SetTop(screen, 3.8);
                    canvas.Children.Add(screen);
                    canvas.Children.Add(MakeLine(1.5, 15.5, 18.5, 15.5, stroke, sw));
                    break;

                default:
                    var cell = new Rectangle { Width = 14, Height = 9, RadiusX = 2, RadiusY = 2, Stroke = stroke, StrokeThickness = sw };
                    Canvas.SetLeft(cell, 2.2);
                    Canvas.SetTop(cell, 5.5);
                    canvas.Children.Add(cell);
                    canvas.Children.Add(MakeLine(17.8, 8.3, 17.8, 11.7, stroke, sw));
                    break;
            }

            return new Viewbox
            {
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Child = canvas
            };
        }

        public static FrameworkElement CreateBatteryRing(
            int? percent,
            bool isCharging,
            double size,
            double strokeWidth,
            ThemePalette palette,
            UIElement? centerContent = null)
        {
            var grid = new Grid
            {
                Width = size,
                Height = size
            };

            double radius = (size - strokeWidth) / 2.0;
            double cx = size / 2.0;
            double cy = size / 2.0;

            var track = new Ellipse
            {
                Width = size - strokeWidth,
                Height = size - strokeWidth,
                Stroke = palette.TrackBackground,
                StrokeThickness = strokeWidth,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(track);

            int clamped = percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : 0;
            Brush accentBrush = palette.GetBatteryBrush(percent, isCharging);

            if (clamped >= 100)
            {
                var fullRing = new Ellipse
                {
                    Width = size - strokeWidth,
                    Height = size - strokeWidth,
                    Stroke = accentBrush,
                    StrokeThickness = strokeWidth,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                grid.Children.Add(fullRing);
            }
            else if (clamped > 0)
            {
                double sweepDeg = 360.0 * clamped / 100.0;
                double startRad = -Math.PI / 2.0;
                double endRad = startRad + sweepDeg * Math.PI / 180.0;

                var startPt = new Point(cx + radius * Math.Cos(startRad), cy + radius * Math.Sin(startRad));
                var endPt = new Point(cx + radius * Math.Cos(endRad), cy + radius * Math.Sin(endRad));

                var figure = new PathFigure { StartPoint = startPt, IsClosed = false };
                figure.Segments.Add(new ArcSegment
                {
                    Point = endPt,
                    Size = new Size(radius, radius),
                    IsLargeArc = sweepDeg > 180.0,
                    SweepDirection = SweepDirection.Clockwise
                });

                var geom = new PathGeometry();
                geom.Figures.Add(figure);
                geom.Freeze();

                var arcPath = new Path
                {
                    Data = geom,
                    Stroke = accentBrush,
                    StrokeThickness = strokeWidth,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                grid.Children.Add(arcPath);
            }

            if (centerContent != null)
            {
                if (centerContent is FrameworkElement fe)
                {
                    fe.HorizontalAlignment = HorizontalAlignment.Center;
                    fe.VerticalAlignment = VerticalAlignment.Center;
                }
                grid.Children.Add(centerContent);
            }

            return grid;
        }

        public static FrameworkElement CreateLedBar(
            int? percent,
            bool isCharging,
            int segmentCount,
            double height,
            ThemePalette palette)
        {
            int pct = percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : 0;
            int filled = pct > 0 ? Math.Max(1, (int)Math.Round(pct / 100.0 * segmentCount)) : 0;
            Color accent = palette.GetBatteryColor(percent, isCharging);
            Brush activeBrush = palette.GetBatteryBrush(percent, isCharging);

            var glow = new DropShadowEffect
            {
                Color = accent,
                BlurRadius = 6,
                ShadowDepth = 0,
                Opacity = 0.45
            };
            glow.Freeze();

            var grid = new UniformGrid
            {
                Rows = 1,
                Columns = segmentCount,
                Height = height
            };

            for (int i = 0; i < segmentCount; i++)
            {
                bool on = i < filled;
                var seg = new Border
                {
                    CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(i == 0 ? 0 : 1.5, 0, i == segmentCount - 1 ? 0 : 1.5, 0),
                    Background = on ? activeBrush : palette.TrackBackground,
                    Effect = on ? glow : null
                };
                grid.Children.Add(seg);
            }

            return grid;
        }

        public static FrameworkElement CreateSmoothBar(
            int? percent,
            bool isCharging,
            double height,
            ThemePalette palette)
        {
            int pct = percent.HasValue ? Math.Clamp(percent.Value, 0, 100) : 0;
            var track = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(height / 2.0),
                Background = palette.TrackBackground,
                ClipToBounds = true
            };

            if (pct > 0)
            {
                var split = new Grid();
                split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(pct, GridUnitType.Star) });
                split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 100 - pct), GridUnitType.Star) });

                var fill = new Border
                {
                    CornerRadius = new CornerRadius(height / 2.0),
                    Background = palette.GetBatteryBrush(percent, isCharging)
                };
                Grid.SetColumn(fill, 0);
                split.Children.Add(fill);
                track.Child = split;
            }

            return track;
        }

        public static Button CreatePillButton(
            string text,
            ThemePalette palette,
            bool activeOrPrimary,
            Action onClick,
            double fontSize = 12,
            Thickness? padding = null,
            double? cornerRadius = null,
            bool useMono = false,
            Brush? customBg = null,
            Brush? customHoverBg = null,
            Brush? customFg = null,
            Brush? customBorder = null)
        {
            Brush normalBg = customBg ?? (activeOrPrimary ? palette.PrimaryButtonBackground : palette.ButtonBackground);
            Brush hoverBg = customHoverBg ?? (activeOrPrimary ? palette.PrimaryButtonHoverBackground : palette.ButtonHoverBackground);
            Brush fg = customFg ?? (activeOrPrimary ? palette.PrimaryButtonText : palette.ButtonText);
            Brush border = customBorder ?? (activeOrPrimary ? Brushes.Transparent : palette.ButtonBorder);
            double radius = cornerRadius ?? palette.ControlRadius;

            var btn = new Button
            {
                Content = text,
                FontFamily = useMono ? palette.MonoFont : palette.UiFont,
                FontSize = fontSize,
                FontWeight = activeOrPrimary ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = fg,
                Background = normalBg,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = padding ?? new Thickness(11, 5, 11, 5),
                Cursor = Cursors.Hand,
                FocusVisualStyle = null,
                Template = CreateRoundedButtonTemplate(radius, hoverBg)
            };
            btn.Click += (_, _) => onClick();
            return btn;
        }

        public static Border CreateToggleSwitch(bool isChecked, ThemePalette palette, Action<bool> onChanged)
        {
            var outer = new Border
            {
                Width = 40,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = isChecked ? palette.ToggleOnBackground : palette.ToggleOffBackground,
                Padding = new Thickness(2),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };

            var knobShadow = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 4,
                ShadowDepth = 1,
                Opacity = 0.25
            };
            knobShadow.Freeze();

            var knob = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                HorizontalAlignment = isChecked ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Effect = knobShadow
            };
            outer.Child = knob;

            bool current = isChecked;
            outer.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                current = !current;
                outer.Background = current ? palette.ToggleOnBackground : palette.ToggleOffBackground;
                knob.HorizontalAlignment = current ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                onChanged(current);
            };

            return outer;
        }

        private const string ScrollThumbBrushKey = "VoltDockScrollThumbBrush";

        public static ScrollViewer CreateThinScrollViewer(UIElement? content, ThemePalette palette)
        {
            var sv = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly
            };

            UpdateThinScrollViewerTheme(sv, palette);

            const string xaml = @"
<Style xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
       xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
       TargetType=""ScrollBar"">
  <Setter Property=""Width"" Value=""8""/>
  <Setter Property=""Background"" Value=""Transparent""/>
  <Setter Property=""Template"">
    <Setter.Value>
      <ControlTemplate TargetType=""ScrollBar"">
        <Grid Background=""Transparent"">
          <Track x:Name=""PART_Track"" IsDirectionReversed=""True"">
            <Track.DecreaseRepeatButton>
              <RepeatButton Command=""ScrollBar.PageUpCommand"" Opacity=""0"" Focusable=""False""/>
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType=""Thumb"">
                    <Border Background=""{DynamicResource VoltDockScrollThumbBrush}"" CornerRadius=""3"" Margin=""2,2,2,2""/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command=""ScrollBar.PageDownCommand"" Opacity=""0"" Focusable=""False""/>
            </Track.IncreaseRepeatButton>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

            if (System.Windows.Markup.XamlReader.Parse(xaml) is Style sbStyle)
            {
                sv.Resources[typeof(ScrollBar)] = sbStyle;
            }

            return sv;
        }

        public static void UpdateThinScrollViewerTheme(ScrollViewer sv, ThemePalette palette)
        {
            sv.Resources[ScrollThumbBrushKey] = palette.ScrollThumbBrush;
        }

        private static ControlTemplate CreateRoundedButtonTemplate(double radius, Brush hoverBg)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BtnBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(cp);

            template.VisualTree = border;

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "BtnBorder"));
            template.Triggers.Add(hoverTrigger);

            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabledTrigger);

            return template;
        }

        private static Line MakeLine(double x1, double y1, double x2, double y2, Brush stroke, double thickness)
        {
            return new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = stroke,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
        }

        private static Ellipse MakeDot(double cx, double cy, double diameter, Brush fill)
        {
            var e = new Ellipse { Width = diameter, Height = diameter, Fill = fill };
            Canvas.SetLeft(e, cx - diameter / 2.0);
            Canvas.SetTop(e, cy - diameter / 2.0);
            return e;
        }
    }
}
