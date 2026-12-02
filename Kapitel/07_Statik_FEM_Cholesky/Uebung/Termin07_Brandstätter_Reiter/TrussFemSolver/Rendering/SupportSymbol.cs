using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrussFemSolver.Rendering
{
    /// <summary>
    /// Auflager-Symbole für den Canvas:
    ///  - X und Y gesperrt  -> Festlager: volles Dreieck + Bodenschraffur
    ///  - nur Y gesperrt    -> Loselager: Dreieck + horizontale Rollenspur
    ///  - nur X gesperrt    -> Horizontalführung: um 90° gedrehtes Dreieck + vertikale Rollenspur
    /// </summary>
    public static class SupportSymbol
    {
        private static readonly Brush Stroke = Brushes.DimGray;
        private static readonly Brush FixedFill = new SolidColorBrush(Color.FromRgb(0xB0, 0xBE, 0xC5));

        public static void Draw(Canvas canvas, Point node, bool fixedX, bool fixedY, double size = 20.0)
        {
            if (fixedX && fixedY) DrawPinned(canvas, node, size);
            else if (fixedY) DrawRollerY(canvas, node, size);
            else if (fixedX) DrawRollerX(canvas, node, size);
        }

        // Festlager: Dreieck mit Spitze im Knoten, Basis darunter
        private static void DrawPinned(Canvas c, Point p, double s)
        {
            double h = s, w = s * 1.4;
            AddTriangle(c, p, new Point(p.X - w / 2, p.Y + h), new Point(p.X + w / 2, p.Y + h), FixedFill);
            DrawGroundHorizontal(c, p.X, p.Y + h, w * 1.3);
        }

        // Loselager: Dreieck + Rollen (Kreise) + Boden
        private static void DrawRollerY(Canvas c, Point p, double s)
        {
            double h = s * 0.8, w = s * 1.4, r = s * 0.17;
            AddTriangle(c, p, new Point(p.X - w / 2, p.Y + h), new Point(p.X + w / 2, p.Y + h), Brushes.White);
            double cy = p.Y + h + r;
            foreach (double dx in new[] { -w / 3, 0.0, w / 3 })
            {
                var e = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = Brushes.White, Stroke = Stroke, StrokeThickness = 1.5 };
                Canvas.SetLeft(e, p.X + dx - r);
                Canvas.SetTop(e, cy - r);
                c.Children.Add(e);
            }
            DrawGroundHorizontal(c, p.X, cy + r, w * 1.3);
        }

        // Horizontalführung (nur u_x gesperrt): Dreieck zeigt nach rechts, Rollen links davon
        private static void DrawRollerX(Canvas c, Point p, double s)
        {
            double h = s * 0.8, w = s * 1.4, r = s * 0.17;
            AddTriangle(c, p, new Point(p.X - h, p.Y - w / 2), new Point(p.X - h, p.Y + w / 2), Brushes.White);
            double cx = p.X - h - r;
            foreach (double dy in new[] { -w / 3, 0.0, w / 3 })
            {
                var e = new Ellipse { Width = 2 * r, Height = 2 * r, Fill = Brushes.White, Stroke = Stroke, StrokeThickness = 1.5 };
                Canvas.SetLeft(e, cx - r);
                Canvas.SetTop(e, p.Y + dy - r);
                c.Children.Add(e);
            }
            double gx = cx - r;
            double len = w * 1.3;
            AddLine(c, gx, p.Y - len / 2, gx, p.Y + len / 2, 2);
            for (double t = -len / 2; t <= len / 2; t += 6)
                AddLine(c, gx, p.Y + t, gx - 6, p.Y + t + 6, 1);
        }

        private static void DrawGroundHorizontal(Canvas c, double cx, double y, double len)
        {
            AddLine(c, cx - len / 2, y, cx + len / 2, y, 2);
            for (double t = -len / 2; t < len / 2; t += 6)
                AddLine(c, cx + t + 6, y, cx + t, y + 6, 1);
        }

        private static void AddTriangle(Canvas c, Point a, Point b, Point d, Brush fill)
        {
            c.Children.Add(new Polygon
            {
                Points = new PointCollection { a, b, d },
                Fill = fill,
                Stroke = Stroke,
                StrokeThickness = 2
            });
        }

        private static void AddLine(Canvas c, double x1, double y1, double x2, double y2, double th)
        {
            c.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = Stroke, StrokeThickness = th });
        }
    }
}
