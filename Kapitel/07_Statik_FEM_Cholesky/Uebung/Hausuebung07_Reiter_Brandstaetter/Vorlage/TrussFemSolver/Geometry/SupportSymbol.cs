using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrussFemSolver.Geometry;

/// <summary>
/// Auflager-Symbole für den Canvas (Stufe 1, Aufgabe 1.1).
/// Optik und Maße stammen aus der Methode <c>DrawSupportSymbol</c> des Termin-03-Projekts
/// (orange Kontur, halbtransparente Füllung, Rollenspur als Linie), hier als wiederverwendbare Klasse:
///  - X und Y gesperrt -> Festlager:  volles Dreieck unter dem Knoten
///  - nur Y gesperrt   -> Loselager:  Dreieck + horizontale Rollenspur
///  - nur X gesperrt   -> Horizontalführung (z. B. Wandlager): um 90° gedrehtes Dreieck + vertikale Rollenspur
/// </summary>
public static class SupportSymbol
{
    /// <summary>Höhe des Dreiecks in Pixeln (T03: 18).</summary>
    public const double Height = 18.0;

    /// <summary>Breite der Dreiecksbasis in Pixeln (T03: 14).</summary>
    public const double Width = 14.0;

    /// <summary>Platzbedarf des Symbols vom Knoten aus gemessen (Dreieck + Rollenspur) in Pixeln.</summary>
    public const double Clearance = Height + 6.0;

    private static readonly Brush StrokeBrush = Brushes.Orange;
    private static readonly Brush FillBrush = new SolidColorBrush(Color.FromArgb(80, 255, 165, 0));

    /// <summary>
    /// Zeichnet das passende Symbol für den Knoten an der Bildschirmposition <paramref name="pos"/>.
    /// </summary>
    public static void Draw(Canvas canvas, Point pos, bool fixedX, bool fixedY)
    {
        if (fixedX && fixedY) DrawTriangleBelow(canvas, pos, withRoller: false);
        else if (fixedY) DrawTriangleBelow(canvas, pos, withRoller: true);
        else if (fixedX) DrawGuideLeft(canvas, pos);
    }

    // Festlager / Loselager: Spitze im Knoten, Basis darunter
    private static void DrawTriangleBelow(Canvas canvas, Point pos, bool withRoller)
    {
        double h = Height;
        double w = Width;

        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection
            {
                pos,
                new Point(pos.X - w / 2, pos.Y + h),
                new Point(pos.X + w / 2, pos.Y + h)
            },
            Stroke = StrokeBrush,
            Fill = FillBrush,
            StrokeThickness = 1.5
        });

        if (withRoller)
        {
            canvas.Children.Add(new Line
            {
                X1 = pos.X - w / 2 - 2, Y1 = pos.Y + h + 3,
                X2 = pos.X + w / 2 + 2, Y2 = pos.Y + h + 3,
                Stroke = StrokeBrush,
                StrokeThickness = 1.5
            });
        }
    }

    // Horizontalführung: Spitze im Knoten, Basis links davon (senkrecht), Rollenspur als senkrechte Linie
    private static void DrawGuideLeft(Canvas canvas, Point pos)
    {
        double h = Height;
        double w = Width;

        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection
            {
                pos,
                new Point(pos.X - h, pos.Y - w / 2),
                new Point(pos.X - h, pos.Y + w / 2)
            },
            Stroke = StrokeBrush,
            Fill = FillBrush,
            StrokeThickness = 1.5
        });

        canvas.Children.Add(new Line
        {
            X1 = pos.X - h - 3, Y1 = pos.Y - w / 2 - 2,
            X2 = pos.X - h - 3, Y2 = pos.Y + w / 2 + 2,
            Stroke = StrokeBrush,
            StrokeThickness = 1.5
        });
    }
}
