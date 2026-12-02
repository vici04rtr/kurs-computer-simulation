using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrussFemSolver.Rendering
{
    /// <summary>
    /// Vektorpfeil auf dem WPF-Canvas (Schaft als Line + Pfeilspitze als Polygon), aus dem Termin-03-Frontend.
    /// Alle Koordinaten sind Bildschirmkoordinaten.
    /// </summary>
    public static class VectorArrow
    {
        public static void Draw(Canvas canvas, Point tail, Point head, Brush brush,
                                double thickness = 2.5, double headLength = 11.0, double headWidth = 9.0)
        {
            Vector dir = head - tail;
            double len = dir.Length;
            if (len < 1e-6) return;
            dir /= len;
            var normal = new Vector(-dir.Y, dir.X);

            Point headBase = head - dir * headLength;

            canvas.Children.Add(new Line
            {
                X1 = tail.X, Y1 = tail.Y,
                X2 = headBase.X, Y2 = headBase.Y,
                Stroke = brush,
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round
            });

            canvas.Children.Add(new Polygon
            {
                Points = new PointCollection
                {
                    head,
                    headBase + normal * (headWidth / 2.0),
                    headBase - normal * (headWidth / 2.0)
                },
                Fill = brush
            });
        }
    }
}
