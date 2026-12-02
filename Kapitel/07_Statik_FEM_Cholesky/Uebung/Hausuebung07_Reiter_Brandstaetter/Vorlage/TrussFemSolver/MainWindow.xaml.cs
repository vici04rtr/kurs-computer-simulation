using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using TrussFemSolver.Fem;
using TrussFemSolver.Geometry;

namespace TrussFemSolver
{
    public partial class MainWindow : Window
    {
        private enum ViewMode { Triangle, Cantilever, Crane }

        // ---- Darstellung (Farben auf dunklem T03-Hintergrund) ----
        private static SolidColorBrush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static readonly SolidColorBrush TensionBrush = Frozen(60, 160, 255);   // Zug: blau
        private static readonly SolidColorBrush CompressionBrush = Frozen(255, 80, 80); // Druck: rot
        private static readonly SolidColorBrush BuckleBrushA = Frozen(255, 165, 0);     // Knicken: orange
        private static readonly SolidColorBrush BuckleBrushB = Frozen(255, 235, 59);    // Knicken: gelb
        private static readonly SolidColorBrush LoadBrush = Frozen(255, 32, 32);        // äußere Last: rot
        private static readonly SolidColorBrush ReactionBrush = Frozen(50, 205, 50);    // Lagerreaktion: grün
        private static readonly SolidColorBrush NodeBrush = Frozen(0, 210, 255);        // Knoten wie in T03

        private const double ArrowMinPx = 30.0;      // kürzester Kraftpfeil
        private const double ArrowMaxPx = 48.0;      // längster Kraftpfeil
        private const double ArrowGapPx = 9.0;       // Abstand Pfeilspitze/-ende zum Knoten
        private const double BlockCos = 0.906;       // cos(25°): Stab in dieser Richtung blockiert die Pfeilseite
        private const double DimOffsetPx = 115.0;    // Abstand der Bemaßungslinien vom Tragwerk
        private const double CanvasMarginX = 175.0;  // seitlicher Rand: Pfeile, Lager, Bemaßung samt Maßzahl
        private const double CanvasMarginY = 135.0;  // vertikaler Rand: Pfeile, Lager, Bemaßung
        private const double TrolleyHeightPx = 28.0; // Platz der Laufkatze über dem Lastangriffsknoten

        private const double TimerIntervalSeconds = 0.04;

        private readonly Transform2D _transform = new();   // aus Termin 03

        private GlobalStiffnessMatrix? _currentModel;
        private FemSolution? _currentSolution;

        // Stufe 2 / Track A
        private GlobalStiffnessMatrix? _craneModel;
        private CraneStepResult? _craneStep;
        private double _trolleyX;
        private bool _isPlaying;
        private bool _draggingTrolley;
        private int _blinkCounter;
        private double _maxEquilibriumError;   // laufendes Maximum seit Start der Fahrt
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTickSeconds;

        private bool _suppressEvents;
        private string? _solverError;

        public MainWindow()
        {
            InitializeComponent();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TimerIntervalSeconds) };
            _timer.Tick += Timer_Tick;

            Loaded += (s, e) =>
            {
                _lastTickSeconds = _clock.Elapsed.TotalSeconds;
                _timer.Start();
                RunSimulation();
            };
        }

        private ViewMode CurrentMode
        {
            get
            {
                if (StageSelector.SelectedIndex == 1) return ViewMode.Crane;
                return Stage1ModelSelector.SelectedIndex == 1 ? ViewMode.Cantilever : ViewMode.Triangle;
            }
        }

        // ------------------------------------------------------------------
        // Berechnung
        // ------------------------------------------------------------------

        private void RunSimulation()
        {
            double loadN = LoadSlider.Value * 1000.0;
            var mode = CurrentMode;
            bool singular = SingularityCheck.IsChecked == true;

            _solverError = null;
            _craneStep = null;

            try
            {
                switch (mode)
                {
                    case ViewMode.Triangle:
                        _currentModel = CholeskySolver.CreateStage1Model(loadFy: loadN, singularityTest: singular);
                        _currentSolution = CholeskySolver.Solve(_currentModel);
                        break;

                    case ViewMode.Cantilever:
                        _currentModel = CholeskySolver.CreateCantileverStage1Model(loadFy: loadN, singularityTest: singular);
                        _currentSolution = CholeskySolver.Solve(_currentModel);
                        break;

                    default: // Track A: Portalkran mit Wanderlast
                        _craneModel ??= PortalCraneModel.Create();
                        _craneStep = PortalCraneModel.AnalyseStep(_craneModel, _trolleyX, loadN);
                        _currentModel = _craneModel;
                        _currentSolution = _craneStep.Solution;
                        _maxEquilibriumError = Math.Max(_maxEquilibriumError,
                            Math.Max(Math.Abs(_currentSolution.SumFx), Math.Abs(_currentSolution.SumFy)));
                        break;
                }

                UpdateTelemetry();
                RenderCanvas();
            }
            catch (InvalidOperationException ex)
            {
                // Mechanismus / singuläre K_ff: sauber abfangen statt abstürzen
                _solverError = ex.Message;
                _currentModel = null;
                _currentSolution = null;
                SetPlaying(false);
                ShowSolverError(ex);
            }
        }

        private void ShowSolverError(InvalidOperationException ex)
        {
            TrussCanvas.Children.Clear();
            var text = new TextBlock
            {
                Text = "FEM-Berechnung nicht möglich:\n" + ex.Message +
                       "\n\nK_ff ist nicht symmetrisch positiv definit (Eigenwert 0 = Starrkörperbewegung).\n" +
                       "Lagerung prüfen bzw. Haken bei 'Singularitätstest' entfernen.",
                Foreground = Brushes.OrangeRed,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Width = Math.Max(300.0, TrussCanvas.ActualWidth - 60.0)
            };
            Canvas.SetLeft(text, 30);
            Canvas.SetTop(text, 30);
            TrussCanvas.Children.Add(text);

            DispStatus.Text = "Max. Verschiebung: -";
            ReactionStatus.Text = "Auflagerkräfte: -";
            StressStatus.Text = "Max. Spannung: -";
            EquilibriumStatus.Text = "Cholesky fehlgeschlagen (Mechanismus)";
            EquilibriumStatus.Foreground = Brushes.OrangeRed;
            CraneStatus.Visibility = Visibility.Collapsed;
        }

        private void UpdateTelemetry()
        {
            if (_currentSolution == null || _currentModel == null) return;

            // Maximale Verschiebung
            double maxDisp = _currentSolution.Displacements.Select(Math.Abs).Max();
            DispStatus.Text = $"Max. Verschiebung: {maxDisp * 1000.0:F3} mm";

            // Auflagerkräfte
            var reacY = _currentSolution.ReactionForces.Where(kv => kv.Key % 2 == 1).Select(kv => kv.Value).ToList();
            if (reacY.Count == 2)
            {
                ReactionStatus.Text = $"F_y1: {reacY[0] / 1000.0:F2} kN | F_y2: {reacY[1] / 1000.0:F2} kN";
            }
            else
            {
                ReactionStatus.Text = "Auflager: " + string.Join(" | ", _currentSolution.ReactionForces.Select(kv =>
                    $"F{(kv.Key % 2 == 0 ? "x" : "y")}{kv.Key / 2 + 1}: {kv.Value / 1000.0:F2} kN"));
            }

            // Max. Spannung
            if (_currentSolution.ElementStresses.Count > 0)
            {
                double maxStress = _currentSolution.ElementStresses.Values.Select(Math.Abs).Max();
                StressStatus.Text = $"Max. |sigma|: {maxStress / 1e6:F2} MPa";
            }

            // Gleichgewicht (Invariante)
            if (_currentSolution.IsEquilibriumSatisfied)
            {
                EquilibriumStatus.Text =
                    $"Gleichgewicht OK (|ΣFx| = {Math.Abs(_currentSolution.SumFx):E1} N, |ΣFy| = {Math.Abs(_currentSolution.SumFy):E1} N)";
                EquilibriumStatus.Foreground = Brushes.LimeGreen;
            }
            else
            {
                EquilibriumStatus.Text = $"Ungleichgewicht: dFx={_currentSolution.SumFx:E2}, dFy={_currentSolution.SumFy:E2}";
                EquilibriumStatus.Foreground = Brushes.OrangeRed;
            }

            // Track A: Zusatzzeile
            if (_craneStep != null)
            {
                CraneStatus.Visibility = Visibility.Visible;
                string buckling = _craneStep.BucklingIds.Count == 0
                    ? $"Knicknachweis OK (max. Ausnutzung {_craneStep.MaxUtilization * 100.0:F0} % in S{_craneStep.MaxUtilizationId})"
                    : "KNICKEN: Stab " + string.Join(", ", _craneStep.BucklingIds.Select(i => "S" + i));
                CraneStatus.Text =
                    $"Laufkatze x = {_craneStep.X:F2} m | max. Zug {_craneStep.MaxTension / 1000.0:F1} kN (S{_craneStep.MaxTensionId}) | " +
                    $"max. Druck {_craneStep.MaxCompression / 1000.0:F1} kN (S{_craneStep.MaxCompressionId}) | {buckling} | " +
                    $"max. Gleichgewichtsfehler seit Start: {_maxEquilibriumError:E2} N";
                CraneStatus.Foreground = _craneStep.BucklingIds.Count == 0 ? Brushes.LightGray : Brushes.Orange;
            }
            else
            {
                CraneStatus.Visibility = Visibility.Collapsed;
            }
        }

        // ------------------------------------------------------------------
        // Zeichnen (T03-Frontend: Transform2D, VectorArrow, Auflagersymbole, Bemaßung)
        // ------------------------------------------------------------------

        private void RenderCanvas()
        {
            if (_currentModel == null || _currentSolution == null) return;

            double width = TrussCanvas.ActualWidth;
            double height = TrussCanvas.ActualHeight;
            if (width < 10 || height < 10) return;

            TrussCanvas.Children.Clear();

            var model = _currentModel;
            var sol = _currentSolution;
            bool isCrane = CurrentMode == ViewMode.Crane;

            // 1. Welt -> Bildschirm (Transform2D aus T03, Y-Achse nach oben).
            //    Bounding Box der UNVERFORMTEN Geometrie, damit die Ansicht bei Laständerung nicht springt.
            _transform.MarginX = CanvasMarginX;
            _transform.MarginY = CanvasMarginY;
            _transform.Update(
                model.Nodes.Min(n => n.X), model.Nodes.Max(n => n.X),
                model.Nodes.Min(n => n.Y), model.Nodes.Max(n => n.Y),
                width, height);

            double deformScale = DeformScaleSlider.Value;
            var u = sol.Displacements;

            Point DeformedPos(Node n) =>
                _transform.WorldToScreen(n.X + u[n.DofX] * deformScale, n.Y + u[n.DofY] * deformScale);

            // 2. Bemaßungsketten nach DIN 406 (aus T03) – zuerst zeichnen, damit Pfeile darüber liegen
            if (ChkDims.IsChecked == true) DrawDimensions(model);

            // 3. Unverformtes System (grau gestrichelt)
            if (ChkUndeformed.IsChecked == true)
            {
                foreach (var elem in model.Elements)
                {
                    var p1 = _transform.WorldToScreen(elem.Node1.X, elem.Node1.Y);
                    var p2 = _transform.WorldToScreen(elem.Node2.X, elem.Node2.Y);

                    TrussCanvas.Children.Add(new Line
                    {
                        X1 = p1.X, Y1 = p1.Y,
                        X2 = p2.X, Y2 = p2.Y,
                        Stroke = new SolidColorBrush(Color.FromRgb(110, 110, 110)),
                        StrokeThickness = 2,
                        StrokeDashArray = new DoubleCollection { 4, 3 }
                    });
                }
            }

            // 4. Auflager-Symbole (Aufgabe 1.1) an den verformten Knotenpositionen
            foreach (var node in model.Nodes)
            {
                bool fx = model.FixedDofs.Contains(node.DofX);
                bool fy = model.FixedDofs.Contains(node.DofY);
                if (fx || fy) SupportSymbol.Draw(TrussCanvas, DeformedPos(node), fx, fy);
            }

            // 5. Verformtes System: blau = Zug, rot = Druck, Strichstärke w = 2 + 3 * |N| / N_max
            double nMax = Math.Max(sol.ElementForces.Values.Select(Math.Abs).DefaultIfEmpty(0.0).Max(), 1e-9);
            bool blinkOn = (_blinkCounter / 6) % 2 == 0;

            foreach (var elem in model.Elements)
            {
                var p1 = DeformedPos(elem.Node1);
                var p2 = DeformedPos(elem.Node2);

                double force = sol.ElementForces.GetValueOrDefault(elem.Id, 0.0);
                bool buckled = elem.IsBuckling(force);

                Brush color = force >= 0.0 ? TensionBrush : CompressionBrush;
                double thickness = 2.0 + 3.0 * Math.Abs(force) / nMax;

                if (buckled)
                {
                    // Warnanzeige (A.4): Stab blinkt gelb/orange
                    color = blinkOn ? BuckleBrushA : BuckleBrushB;
                    thickness = 7.0;
                }

                TrussCanvas.Children.Add(new Line
                {
                    X1 = p1.X, Y1 = p1.Y,
                    X2 = p2.X, Y2 = p2.Y,
                    Stroke = color,
                    StrokeThickness = thickness,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                });

                // Kraftbeschriftung in Stabmitte (T03-Labelstil); beim Kran nur bei Knickgefahr
                if (!isCrane || buckled)
                {
                    string text = buckled
                        ? $"S{elem.Id}: {force / 1000.0:F0} kN\n(≥ N_knick {elem.ComputeEulerBucklingLoad() / 1000.0:F0} kN)"
                        : $"S{elem.Id}: {force / 1000.0:F1} kN";
                    // Benachbarte Knickstäbe: Labels abwechselnd höher setzen, damit sie sich nicht überdecken
                    double yShift = buckled ? 26.0 + (elem.Id % 2) * 32.0 : 12.0;

                    var label = new TextBlock
                    {
                        Text = text,
                        Foreground = buckled ? BuckleBrushA : color,
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        TextAlignment = TextAlignment.Center,
                        Background = new SolidColorBrush(Color.FromArgb(160, 20, 20, 20))
                    };
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    var mid = new Point((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);
                    Canvas.SetLeft(label, mid.X - label.DesiredSize.Width / 2.0);
                    Canvas.SetTop(label, mid.Y - label.DesiredSize.Height / 2.0 - yShift);
                    TrussCanvas.Children.Add(label);
                }
            }

            // 6. Laufkatze (Track A)
            if (isCrane && _craneStep != null)
            {
                var (left, right, xi) = PortalCraneModel.LocateTrolley(_craneStep.X);
                var pl = DeformedPos(model.Nodes[left]);
                var pr = DeformedPos(model.Nodes[right]);
                var pt = new Point(pl.X + (pr.X - pl.X) * xi, pl.Y + (pr.Y - pl.Y) * xi);

                var body = new Rectangle
                {
                    Width = 30, Height = 14,
                    Fill = Brushes.Gainsboro, Stroke = Brushes.White, StrokeThickness = 1
                };
                Canvas.SetLeft(body, pt.X - 15);
                Canvas.SetTop(body, pt.Y - 26);
                TrussCanvas.Children.Add(body);

                foreach (double dx in new[] { -9.0, 9.0 })
                {
                    var wheel = new Ellipse { Width = 8, Height = 8, Fill = Brushes.DimGray, Stroke = Brushes.White, StrokeThickness = 1 };
                    Canvas.SetLeft(wheel, pt.X + dx - 4);
                    Canvas.SetTop(wheel, pt.Y - 12);
                    TrussCanvas.Children.Add(wheel);
                }
            }

            // 7. Knoten (Optik wie T03: cyanfarbene Kreise, hellgrüne Labels)
            foreach (var node in model.Nodes)
            {
                var p = DeformedPos(node);
                double r = isCrane ? 5.0 : 7.0;

                var circle = new Ellipse
                {
                    Width = r * 2,
                    Height = r * 2,
                    Fill = NodeBrush,
                    Stroke = Brushes.White,
                    StrokeThickness = 1.5,
                    Tag = node
                };
                Canvas.SetLeft(circle, p.X - r);
                Canvas.SetTop(circle, p.Y - r);
                TrussCanvas.Children.Add(circle);

                if (!isCrane)
                {
                    var nodeLabel = new TextBlock
                    {
                        Text = $"K{node.Id + 1} ({node.X:F2}; {node.Y:F2})",
                        Foreground = Brushes.LightGreen,
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold
                    };
                    Canvas.SetLeft(nodeLabel, p.X + 10);
                    Canvas.SetTop(nodeLabel, p.Y - 28);
                    TrussCanvas.Children.Add(nodeLabel);
                }
            }

            // 8. Kraftpfeile (Aufgabe 1.1): rot = äußere Lasten, grün = Auflagerreaktionen
            DrawForceArrows(DeformedPos);
        }

        /// <summary>Gesamtlänge und Gesamthöhe als DIN-406-Bemaßungsketten (VectorArrow aus T03).</summary>
        private void DrawDimensions(GlobalStiffnessMatrix model)
        {
            double minX = model.Nodes.Min(n => n.X);
            double maxX = model.Nodes.Max(n => n.X);
            double minY = model.Nodes.Min(n => n.Y);
            double maxY = model.Nodes.Max(n => n.Y);

            Point pLeft = _transform.WorldToScreen(minX, minY);
            Point pRight = _transform.WorldToScreen(maxX, minY);
            VectorArrow.AddHorizontalDimensionLine(
                TrussCanvas, pLeft, pRight, pLeft.Y + DimOffsetPx, $"{maxX - minX:F2} m");

            Point pBottom = _transform.WorldToScreen(minX, minY);
            Point pTop = _transform.WorldToScreen(minX, maxY);
            VectorArrow.AddVerticalDimensionLine(
                TrussCanvas, pBottom, pTop, pBottom.X - DimOffsetPx, $"{maxY - minY:F2} m");
        }

        private void DrawForceArrows(Func<Node, Point> deformedPos)
        {
            if (_currentModel == null || _currentSolution == null) return;
            var model = _currentModel;
            var sol = _currentSolution;

            // Größte Kraftkomponente -> Pfeillängen normieren
            double fMax = 0.0;
            for (int dof = 0; dof < model.TotalDofs; dof++)
            {
                fMax = Math.Max(fMax, Math.Abs(model.ExternalForces[dof]));
            }
            foreach (var kv in sol.ReactionForces) fMax = Math.Max(fMax, Math.Abs(kv.Value));
            if (fMax < 1e-9) return;

            double threshold = 1e-6 * fMax; // Rundungsrauschen (z. B. 1e-12 N) nicht zeichnen

            void Arrow(int dof, double force, Brush brush)
            {
                if (Math.Abs(force) < threshold) return;

                var node = model.Nodes[dof / 2];
                bool horizontal = dof % 2 == 0;
                Point p = deformedPos(node);

                // Bildschirmrichtung der Kraft (Y-Achse zeigt am Bildschirm nach unten)
                Vector dir = horizontal
                    ? new Vector(Math.Sign(force), 0.0)
                    : new Vector(0.0, -Math.Sign(force));

                // Bevorzugt kommt der Pfeil von außen auf den Knoten zu (Spitze am Knoten).
                // Ist diese Seite durch einen Stab belegt, beginnt der Pfeil am Knoten und zeigt in Kraftrichtung.
                Vector side = -dir;
                bool towardNode = !IsSideBlocked(node, side, deformedPos);
                if (!towardNode) side = dir;

                double gap = ArrowGapPx;
                if (SideHasSupport(node, side)) gap += SupportSymbol.Clearance; // hinter dem Lagersymbol beginnen
                if (CurrentMode == ViewMode.Crane && ReferenceEquals(brush, LoadBrush)) gap += TrolleyHeightPx; // über der Laufkatze

                Point anchor = new Point(p.X + side.X * gap, p.Y + side.Y * gap);
                double len = ArrowMinPx + (ArrowMaxPx - ArrowMinPx) * Math.Abs(force) / fMax;

                VectorArrow.AddArrow(TrussCanvas, anchor, side, len, brush,
                    $"{Math.Abs(force) / 1000.0:F2} kN", towardNode);
            }

            for (int dof = 0; dof < model.TotalDofs; dof++)
            {
                Arrow(dof, model.ExternalForces[dof], LoadBrush);
            }
            foreach (var kv in sol.ReactionForces)
            {
                Arrow(kv.Key, kv.Value, ReactionBrush);
            }
        }

        /// <summary>Liegt in Richtung <paramref name="side"/> ab dem Knoten (±25°) ein Stab?</summary>
        private bool IsSideBlocked(Node node, Vector side, Func<Node, Point> deformedPos)
        {
            Point p = deformedPos(node);
            foreach (var elem in _currentModel!.Elements)
            {
                Node? other = ReferenceEquals(elem.Node1, node) ? elem.Node2
                            : ReferenceEquals(elem.Node2, node) ? elem.Node1
                            : null;
                if (other == null) continue;

                Vector v = deformedPos(other) - p;
                if (v.Length < 1e-9) continue;
                v.Normalize();
                if (Vector.Multiply(v, side) > BlockCos) return true;
            }
            return false;
        }

        /// <summary>Befindet sich auf der Seite <paramref name="side"/> des Knotens ein Lagersymbol?</summary>
        private bool SideHasSupport(Node node, Vector side)
        {
            var fixedDofs = _currentModel!.FixedDofs;
            bool fx = fixedDofs.Contains(node.DofX);
            bool fy = fixedDofs.Contains(node.DofY);

            // Dreieck-Lager (Y gesperrt) liegt unter dem Knoten, Horizontalführung (nur X gesperrt) links davon
            if (fy && side.Y > 0.7) return true;
            if (fx && !fy && side.X < -0.7) return true;
            return false;
        }

        // ------------------------------------------------------------------
        // Wanderlast-Animation und Maus (Track A)
        // ------------------------------------------------------------------

        private void Timer_Tick(object? sender, EventArgs e)
        {
            _blinkCounter++;

            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Min(now - _lastTickSeconds, 0.2);
            _lastTickSeconds = now;

            if (CurrentMode != ViewMode.Crane) return;

            if (_isPlaying)
            {
                _trolleyX += SpeedSlider.Value * dt;
                if (_trolleyX > PortalCraneModel.Span)
                {
                    _trolleyX = 0.0;
                    _maxEquilibriumError = 0.0;   // neue Fahrt -> Statistik zurücksetzen
                }
                SetPositionSlider(_trolleyX);
                RunSimulation();
            }
            else if (_craneStep is { BucklingIds.Count: > 0 })
            {
                RenderCanvas(); // nur für das Blinken der Warnanzeige
            }
        }

        private void SetPositionSlider(double x)
        {
            _suppressEvents = true;
            PositionSlider.Value = x;
            PositionText.Text = $"{x:F2} m";
            _suppressEvents = false;
        }

        private void SetPlaying(bool playing)
        {
            _isPlaying = playing;
            PlayButton.Content = playing ? "⏸ Pause" : "▶ Start";
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isPlaying && _trolleyX >= PortalCraneModel.Span - 1e-9)
            {
                _trolleyX = 0.0;
                _maxEquilibriumError = 0.0;
            }
            SetPlaying(!_isPlaying);
        }

        private void PositionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressEvents) return;
            _trolleyX = PositionSlider.Value;
            PositionText.Text = $"{_trolleyX:F2} m";
            RunSimulation();
        }

        private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SpeedText != null) SpeedText.Text = $"{SpeedSlider.Value:F1} m/s";
        }

        // Laufkatze per Maus: Rücktransformation Bildschirm -> Welt (Transform2D.ScreenToWorld aus T03)
        private void TrussCanvas_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (CurrentMode != ViewMode.Crane || e.LeftButton != MouseButtonState.Pressed) return;
            _draggingTrolley = true;
            TrussCanvas.CaptureMouse();
            MoveTrolleyToMouse(e.GetPosition(TrussCanvas));
        }

        private void TrussCanvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_draggingTrolley) return;
            MoveTrolleyToMouse(e.GetPosition(TrussCanvas));
        }

        private void TrussCanvas_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_draggingTrolley) return;
            _draggingTrolley = false;
            TrussCanvas.ReleaseMouseCapture();
        }

        private void MoveTrolleyToMouse(Point mouse)
        {
            var (xWorld, _) = _transform.ScreenToWorld(mouse.X, mouse.Y);
            SetPlaying(false);
            _trolleyX = Math.Clamp(xWorld, 0.0, PortalCraneModel.Span);
            SetPositionSlider(_trolleyX);
            RunSimulation();
        }

        // ------------------------------------------------------------------
        // Bericht (Markdown) für Track A
        // ------------------------------------------------------------------

        private void ExportReport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Track-A-Bericht speichern",
                Filter = "Markdown (*.md)|*.md",
                FileName = "Bericht_TrackA_Messwerte.md"
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                string md = CraneReport.BuildMarkdown(LoadSlider.Value * 1000.0, 0.5, out double worst);
                File.WriteAllText(dlg.FileName, md, new UTF8Encoding(false));
                MessageBox.Show(this,
                    $"Bericht gespeichert:\n{dlg.FileName}\n\nGrößter Gleichgewichtsfehler: {worst:E2} N",
                    "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                MessageBox.Show(this, "Export fehlgeschlagen: " + ex.Message, "Export", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ------------------------------------------------------------------
        // UI-Ereignisse
        // ------------------------------------------------------------------

        private void ApplyStageDefaults()
        {
            bool crane = CurrentMode == ViewMode.Crane;

            Stage1Panel.Visibility = crane ? Visibility.Collapsed : Visibility.Visible;
            CranePanel.Visibility = crane ? Visibility.Visible : Visibility.Collapsed;

            _suppressEvents = true;
            if (crane)
            {
                LoadLabel.Text = "Laufkatze F [kN]:";
                LoadSlider.Value = -50;                 // F_Last = 50 kN laut Aufgabenblatt
                DeformScaleSlider.Value = 100;          // Überhöhung 100x
                SingularityCheck.IsChecked = false;
                PositionSlider.Value = _trolleyX;
                PositionText.Text = $"{_trolleyX:F2} m";
            }
            else
            {
                LoadLabel.Text = "Punktlast F_y [kN]:";
                LoadSlider.Value = -10;
                DeformScaleSlider.Value = CurrentMode == ViewMode.Cantilever ? 30 : 1000;
                SetPlaying(false);
            }
            LoadText.Text = $"{LoadSlider.Value:F1} kN";
            ScaleText.Text = $"{(int)DeformScaleSlider.Value}x";
            _suppressEvents = false;

            _maxEquilibriumError = 0.0;
        }

        private void StageSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            SetPlaying(false);
            ApplyStageDefaults();
            RunSimulation();
        }

        private void Stage1ModelSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;
            ApplyStageDefaults();
            RunSimulation();
        }

        private void SingularityCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) RunSimulation();
        }

        private void DisplayOption_Changed(object sender, RoutedEventArgs e)
        {
            if (IsLoaded) RenderCanvas();
        }

        private void LoadSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (LoadText != null)
            {
                LoadText.Text = $"{LoadSlider.Value:F1} kN";
            }
            if (IsLoaded && !_suppressEvents)
            {
                _maxEquilibriumError = 0.0;
                RunSimulation();
            }
        }

        private void DeformScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (ScaleText != null)
            {
                ScaleText.Text = $"{(int)DeformScaleSlider.Value}x";
            }
            if (IsLoaded && !_suppressEvents) RenderCanvas();
        }

        private void Recalculate_Click(object sender, RoutedEventArgs e)
        {
            _maxEquilibriumError = 0.0;
            RunSimulation();
        }

        private void TrussCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_solverError == null) RenderCanvas();
        }
    }
}
