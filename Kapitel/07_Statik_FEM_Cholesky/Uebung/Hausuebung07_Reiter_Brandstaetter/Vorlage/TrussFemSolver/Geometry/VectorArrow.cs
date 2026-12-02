using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TrussFemSolver.Geometry;

/// <summary>
/// [Aus Termin 03 übernommen: AddForceArrow, AddHorizontalDimensionLine, AddVerticalDimensionLine.
/// Neu für Termin 07: AddArrow (Pfeil mit frei wählbarem Anker, Länge, Farbe und Beschriftung).]
/// Vektorielle Geometrie-Hilfsklasse zur Erzeugung von Kraftpfeilen und DIN-Bemaßungsketten auf dem Canvas.
/// Berechnet analytisch geschlossene Pfeilspitzen mit konstantem Spreizwinkel.
/// </summary>
public static class VectorArrow
{
    /// <summary>
    /// Erzeugt einen Kraftpfeil mit Schaft (Line) und geschlossener Pfeilspitze (Polygon) auf dem Canvas.
    /// </summary>
    /// <param name="canvas">Zielfläche</param>
    /// <param name="startPos">Startpunkt des Pfeils am Knoten (Screen-Koordinaten)</param>
    /// <param name="fx">Kraftkomponente Fx in Weltkoordinaten [kN]</param>
    /// <param name="fy">Kraftkomponente Fy in Weltkoordinaten [kN]</param>
    /// <param name="lengthPx">Feste Länge des dargestellten Pfeils in Pixeln</param>
    /// <param name="arrowColor">Farbe des Pfeils</param>
    public static void AddForceArrow(
        Canvas canvas,
        Point startPos,
        double fx,
        double fy,
        double lengthPx = 65.0,
        Brush? arrowColor = null)
    {
        arrowColor ??= Brushes.Red;

        double norm = Math.Sqrt(fx * fx + fy * fy);
        if (norm < 1e-6)
            return;

        // Kraftrichtung auf dem Bildschirm:
        // Achtung: Invertierte Y-Achse auf dem Screen (Fy nach oben entspricht -y auf Canvas)
        double ux = fx / norm;
        double uy = -fy / norm;

        Point tipPos = new Point(startPos.X + ux * lengthPx, startPos.Y + uy * lengthPx);

        // Schaftlinie
        var shaft = new Line
        {
            X1 = startPos.X,
            Y1 = startPos.Y,
            X2 = tipPos.X,
            Y2 = tipPos.Y,
            Stroke = arrowColor,
            StrokeThickness = 2.5
        };
        canvas.Children.Add(shaft);

        // Pfeilspitze berechnen (Länge 14 px, Spreizwinkel 15° = ~0.26 rad)
        double lTip = 14.0;
        double beta = 15.0 * Math.PI / 180.0;
        double phi = Math.Atan2(uy, ux);

        Point pLeft = new Point(
            tipPos.X - lTip * Math.Cos(phi - beta),
            tipPos.Y - lTip * Math.Sin(phi - beta));

        Point pRight = new Point(
            tipPos.X - lTip * Math.Cos(phi + beta),
            tipPos.Y - lTip * Math.Sin(phi + beta));

        var head = new Polygon
        {
            Points = new PointCollection { tipPos, pLeft, pRight },
            Fill = arrowColor,
            Stroke = arrowColor,
            StrokeThickness = 1.0
        };
        canvas.Children.Add(head);

        // Kraftbeschriftung am Pfeilende
        var label = new TextBlock
        {
            Text = $"{norm:F1} kN",
            Foreground = arrowColor,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        Canvas.SetLeft(label, tipPos.X + ux * 8 - 15);
        Canvas.SetTop(label, tipPos.Y + uy * 8 - 8);
        canvas.Children.Add(label);
    }

    /// <summary>
    /// Zeichnet eine normgerechte Bemaßungskette nach DIN 406 (Maßhilfslinien, Maßlinie mit Pfeilen, Maßtext).
    /// </summary>
    public static void AddHorizontalDimensionLine(
        Canvas canvas,
        Point p1,
        Point p2,
        double yScreen,
        string dimensionText,
        Brush? strokeColor = null)
    {
        strokeColor ??= Brushes.LightGray;

        // 1. Maßhilfslinien (senkrecht von den Knoten zur Maßlinie)
        canvas.Children.Add(new Line
        {
            X1 = p1.X, Y1 = p1.Y + 4,
            X2 = p1.X, Y2 = yScreen + 6,
            Stroke = strokeColor,
            StrokeThickness = 1.0,
            StrokeDashArray = new DoubleCollection { 2, 2 }
        });

        canvas.Children.Add(new Line
        {
            X1 = p2.X, Y1 = p2.Y + 4,
            X2 = p2.X, Y2 = yScreen + 6,
            Stroke = strokeColor,
            StrokeThickness = 1.0,
            StrokeDashArray = new DoubleCollection { 2, 2 }
        });

        // 2. Horizontale Maßlinie
        canvas.Children.Add(new Line
        {
            X1 = p1.X, Y1 = yScreen,
            X2 = p2.X, Y2 = yScreen,
            Stroke = strokeColor,
            StrokeThickness = 1.2
        });

        // 3. Schlanke Maßpfeile links und rechts
        double arrowLen = 10.0;
        double arrowH = 3.0;

        // Pfeil links (zeigt nach links zu p1)
        var leftArrow = new Polygon
        {
            Points = new PointCollection
            {
                new Point(p1.X, yScreen),
                new Point(p1.X + arrowLen, yScreen - arrowH),
                new Point(p1.X + arrowLen, yScreen + arrowH)
            },
            Fill = strokeColor
        };
        canvas.Children.Add(leftArrow);

        // Pfeil rechts (zeigt nach rechts zu p2)
        var rightArrow = new Polygon
        {
            Points = new PointCollection
            {
                new Point(p2.X, yScreen),
                new Point(p2.X - arrowLen, yScreen - arrowH),
                new Point(p2.X - arrowLen, yScreen + arrowH)
            },
            Fill = strokeColor
        };
        canvas.Children.Add(rightArrow);

        // 4. Zentrierte Maßbeschriftung
        var textBlock = new TextBlock
        {
            Text = dimensionText,
            Foreground = strokeColor,
            FontSize = 11,
            FontWeight = FontWeights.Normal
        };
        textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textW = textBlock.DesiredSize.Width;

        Canvas.SetLeft(textBlock, (p1.X + p2.X) / 2.0 - textW / 2.0);
        Canvas.SetTop(textBlock, yScreen - 16.0);
        canvas.Children.Add(textBlock);
    }

    /// <summary>
    /// Zeichnet eine vertikale Bemaßungskette nach DIN 406 (Maßhilfslinien, Maßlinie mit Pfeilen, Maßtext).
    /// </summary>
    public static void AddVerticalDimensionLine(
        Canvas canvas,
        Point pBottom,
        Point pTop,
        double xScreen,
        string dimensionText,
        Brush? strokeColor = null)
    {
        strokeColor ??= Brushes.LightGray;

        // 1. Waagerechte Maßhilfslinien (vom Knoten zur vertikalen Maßlinie)
        canvas.Children.Add(new Line
        {
            X1 = pBottom.X - 4,
            Y1 = pBottom.Y,
            X2 = xScreen - 6,
            Y2 = pBottom.Y,
            Stroke = strokeColor,
            StrokeThickness = 1.0,
            StrokeDashArray = new DoubleCollection { 2, 2 }
        });

        canvas.Children.Add(new Line
        {
            X1 = pTop.X - 4,
            Y1 = pTop.Y,
            X2 = xScreen - 6,
            Y2 = pTop.Y,
            Stroke = strokeColor,
            StrokeThickness = 1.0,
            StrokeDashArray = new DoubleCollection { 2, 2 }
        });

        // 2. Senkrechte Maßlinie
        canvas.Children.Add(new Line
        {
            X1 = xScreen,
            Y1 = pBottom.Y,
            X2 = xScreen,
            Y2 = pTop.Y,
            Stroke = strokeColor,
            StrokeThickness = 1.2
        });

        // 3. Schlanke Maßpfeile oben und unten
        double arrowLen = 10.0;
        double arrowH = 3.0;

        // Pfeil unten (zeigt nach unten zu pBottom)
        var bottomArrow = new Polygon
        {
            Points = new PointCollection
            {
                new Point(xScreen, pBottom.Y),
                new Point(xScreen - arrowH, pBottom.Y - arrowLen),
                new Point(xScreen + arrowH, pBottom.Y - arrowLen)
            },
            Fill = strokeColor
        };
        canvas.Children.Add(bottomArrow);

        // Pfeil oben (zeigt nach oben zu pTop)
        var topArrow = new Polygon
        {
            Points = new PointCollection
            {
                new Point(xScreen, pTop.Y),
                new Point(xScreen - arrowH, pTop.Y + arrowLen),
                new Point(xScreen + arrowH, pTop.Y + arrowLen)
            },
            Fill = strokeColor
        };
        canvas.Children.Add(topArrow);

        // 4. Zentrierter Maßtext (rotierter Text links der Maßlinie)
        var textBlock = new TextBlock
        {
            Text = dimensionText,
            Foreground = strokeColor,
            FontSize = 11,
            FontWeight = FontWeights.Normal
        };
        textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double textW = textBlock.DesiredSize.Width;

        Canvas.SetLeft(textBlock, xScreen - textW - 6.0);
        Canvas.SetTop(textBlock, (pBottom.Y + pTop.Y) / 2.0 - 8.0);
        canvas.Children.Add(textBlock);
    }

    /// <summary>
    /// [Neu in Termin 07] Zeichnet einen Pfeil entlang der Bildschirmrichtung <paramref name="side"/> (Einheitsvektor),
    /// der am Punkt <paramref name="anchor"/> beginnt/endet. Pfeilspitze analytisch wie in AddForceArrow
    /// (Länge 14 px, Spreizwinkel 15°).
    /// </summary>
    /// <param name="anchor">Ankerpunkt (Bildschirmkoordinaten), meist knapp neben dem Knoten</param>
    /// <param name="side">Einheitsvektor vom Anker weg, auf dem der Pfeilkörper liegt</param>
    /// <param name="lengthPx">Pfeillänge in Pixeln</param>
    /// <param name="pointsTowardAnchor">true: Spitze am Anker (Pfeil zeigt zum Knoten hin, z. B. Last von oben);
    /// false: Schaftende am Anker, Spitze zeigt vom Knoten weg</param>
    /// <param name="labelText">Beschriftung am freien Ende des Pfeils (null = keine)</param>
    public static void AddArrow(
        Canvas canvas,
        Point anchor,
        Vector side,
        double lengthPx,
        Brush color,
        string? labelText,
        bool pointsTowardAnchor,
        double thickness = 2.5)
    {
        if (side.Length < 1e-9 || lengthPx < 1.0) return;
        side.Normalize();

        Point far = new Point(anchor.X + side.X * lengthPx, anchor.Y + side.Y * lengthPx);
        Point tail = pointsTowardAnchor ? far : anchor;
        Point tip = pointsTowardAnchor ? anchor : far;

        // Schaft
        canvas.Children.Add(new Line
        {
            X1 = tail.X, Y1 = tail.Y,
            X2 = tip.X, Y2 = tip.Y,
            Stroke = color,
            StrokeThickness = thickness
        });

        // Pfeilspitze (Drehmatrix wie in AddForceArrow)
        double dx = tip.X - tail.X;
        double dy = tip.Y - tail.Y;
        double phi = Math.Atan2(dy, dx);
        double lTip = 14.0;
        double beta = 15.0 * Math.PI / 180.0;

        Point pLeft = new Point(tip.X - lTip * Math.Cos(phi - beta), tip.Y - lTip * Math.Sin(phi - beta));
        Point pRight = new Point(tip.X - lTip * Math.Cos(phi + beta), tip.Y - lTip * Math.Sin(phi + beta));

        canvas.Children.Add(new Polygon
        {
            Points = new PointCollection { tip, pLeft, pRight },
            Fill = color,
            Stroke = color,
            StrokeThickness = 1.0
        });

        if (string.IsNullOrEmpty(labelText)) return;

        var label = new TextBlock
        {
            Text = labelText,
            Foreground = color,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold
        };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double lw = label.DesiredSize.Width;
        double lh = label.DesiredSize.Height;

        double lx;
        double ly;
        if (Math.Abs(side.Y) < 0.5)
        {
            // Waagerechter Pfeil: Label mittig über dem Schaft (hält die Bemaßungslinien frei)
            lx = (tail.X + tip.X) / 2.0 - lw / 2.0;
            ly = tail.Y - lh - 3.0;
        }
        else
        {
            // Senkrechter/schräger Pfeil: Label am freien Ende (dort, wo nicht der Knoten liegt)
            Point end = pointsTowardAnchor ? tail : tip;
            lx = end.X + side.X * 6.0 - (Math.Abs(side.X) < 0.5 ? lw / 2.0 : (side.X < 0 ? lw : 0.0));
            ly = end.Y + side.Y * 6.0 - (side.Y < 0 ? lh : 0.0);
        }
        Canvas.SetLeft(label, lx);
        Canvas.SetTop(label, ly);
        canvas.Children.Add(label);
    }
}
