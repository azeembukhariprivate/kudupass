// The KUDUPASS logo, drawn in code: the mark on its own, and the app tile.
// lang.py: only Lang.T texts
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Kudupass.Controls
{
    /// <summary>The KUDUPASS mark: a padlock with a keyhole. Uses the text colour.</summary>
    public class LogoMark : Viewbox
    {
        /// <summary>The mark, size pixels wide.</summary>
        public LogoMark(double size = 40)
        {
            Width = size;
            Height = size;
            Focusable = false;
            IsHitTestVisible = false;

            var canvas = new Canvas { Width = 64, Height = 64 };
            var shackle = new Path
            {
                Data = Geometry.Parse("M22,29 V22 A10,10 0 0 1 42,22 V29"),
                StrokeThickness = 5.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            Bind(shackle, Shape.StrokeProperty);
            canvas.Children.Add(shackle);
            // The body, with the keyhole cut out of it (F0: the hole stays empty).
            var body = new Path
            {
                Data = Geometry.Parse("F0 M17,28 H47 A3,3 0 0 1 50,31 V50 A4,4 0 0 1 46,54 H18 A4,4 0 0 1 14,50 V31 A3,3 0 0 1 17,28 Z " +
                                      "M32,34.5 A4,4 0 0 0 30,42 L29,48 H35 L34,42 A4,4 0 0 0 32,34.5 Z")
            };
            Bind(body, Shape.FillProperty);
            canvas.Children.Add(body);
            Child = canvas;
        }

        /// <summary>Gives the shape the theme's text colour, following theme changes.</summary>
        private void Bind(Shape shape, DependencyProperty property) =>
            shape.SetBinding(property, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), Source = this });
    }

    /// <summary>The app tile: the mark in white on an indigo rounded square.</summary>
    public static class LogoTile
    {
        /// <summary>The app tile, size pixels wide.</summary>
        public static Border Create(double size)
        {
            var mark = new LogoMark(size);
            mark.SetValue(TextElement.ForegroundProperty, Brushes.White);
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.234),
                Background = new SolidColorBrush(Color.FromRgb(0x4C, 0x3F, 0xC2)),
                Child = mark
            };
        }
    }
}
