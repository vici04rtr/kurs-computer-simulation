using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using TrussFemSolver.Fem;
using TrussFemSolver.Rendering;

namespace TrussFemSolver
{
    public partial class MainWindow : Window
    {
        private enum ViewMode { Triangle, Cantilever, Crane }

        private const double TimerIntervalSeconds = 0.04;

        private GlobalStiffnessMatrix? _currentModel;
        private FemSolution? _currentSolution;

        // Stufe 2 / Track A
        private GlobalStiffnessMatrix? _craneModel;
        private CraneStepResult? _craneStep;
        private double _trolleyX;
        private bool _isPlaying;
        private int _blinkCounter;
        private double _maxEquilibriumError;   // laufendes Maximum seit Start der Fahrt
        private readonly DispatcherTimer _timer;

        private bool _suppressEvents;
        private string? _solverError;

        public MainWindow()
        {
            InitializeComponent();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(TimerIntervalSeconds) };
            _timer.Tick += Timer_Tick;

            Loaded += (s, e) =>
            {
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
                Foreground = Brushes.Crimson,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Width = Math.Max(300, TrussCanvas.ActualWidth - 60)
            };
            Canvas.SetLeft(text, 30);
            Canvas.SetTop(text, 30);
            TrussCanvas.Children.Add(text);

            DispStatus.Text = "Max. Verschiebung: -";
            ReactionStatus.Text = "Auflagerkräfte: -";
            StressStatus.Text = "Max. Spannung: -";
            EquilibriumStatus.Text = "Cholesky fehlgeschlagen (Mechanismus)";
            EquilibriumStatus.Foreground = Brushes.Red;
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

            // Gleichgewicht
            if (_currentSolution.IsEquilibriumSatisfied)
            {
                EquilibriumStatus.Text = $"Gleichgewicht OK (|ΣFx|={Math.Abs(_currentSolution.SumFx):E1}, |ΣFy|={Math.Abs(_currentSolution.SumFy):E1} N)";
                EquilibriumStatus.Foreground = Brushes.ForestGreen;
            }
            else
            {
                EquilibriumStatus.Text = $"Ungleichgewicht: dFx={_currentSolution.SumFx:E2}, dFy={_currentSolution.SumFy:E2}";
                EquilibriumStatus.Foreground = Brushes.Red;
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
                CraneStatus.Foreground = _craneStep.BucklingIds.Count == 0 ? Brushes.Black : Brushes.DarkOrange;
            }
            else
            {
                CraneStatus.Visibility = Visibility.Collapsed;
            }
        }

        // ------------------------------------------------------------------
        // Zeichnen
        // ------------------------------------------------------------------

        private void RenderCanvas()
        {
            if (_currentModel == null || _currentSolution == null) return;
            TrussCanvas.Children.Clear();

            double width = TrussCanvas.ActualWidth;
            double height = TrussCanvas.ActualHeight;
            if (width < 10 || height < 10) return;

            bool isCrane = CurrentMode == ViewMode.Crane;

            // Bounding Box der Geometrie ermitteln
            double minX = _currentModel.Nodes.Min(n => n.X);
            double maxX = _currentModel.Nodes.Max(n => n.X);
            double minY = _currentModel.Nodes.Min(n => n.Y);
            double maxY = _currentModel.Nodes.Max(n => n.Y);

            double spanX = Math.Max(maxX - minX, 1.0);
            double spanY = Math.Max(maxY - minY, 1.0);

            double padding = 80.0;
            double scaleX = (width - 2 * padding) / spanX;
            double scaleY = (height - 2 * padding) / spanY;
            double scale = Math.Min(scaleX, scaleY);

            // Koordinatentransformation: Physik (x, y) -> Canvas (ScreenX, ScreenY), Y-Achse nach oben
            Point ToScreen(double px, double py)
            {
                double sx = padding + (px - minX) * scale + (width - 2 * padding - spanX * scale) / 2.0;
                double sy = height - (padding + (py - minY) * scale + (height - 2 * padding - spanY * scale) / 2.0);
                return new Point(sx, sy);
            }

            double deformScale = DeformScaleSlider.Value;
            var u = _currentSolution.Displacements;

            Point DeformedPos(Node n) => ToScreen(n.X + u[n.DofX] * deformScale, n.Y + u[n.DofY] * deformScale);

            // 1. Unverformtes System (grau gestrichelt)
            foreach (var elem in _currentModel.Elements)
            {
                var p1 = ToScreen(elem.Node1.X, elem.Node1.Y);
                var p2 = ToScreen(elem.Node2.X, elem.Node2.Y);

                TrussCanvas.Children.Add(new Line
                {
                    X1 = p1.X, Y1 = p1.Y,
                    X2 = p2.X, Y2 = p2.Y,
                    Stroke = Brushes.LightGray,
                    StrokeThickness = 2,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                });
            }

            // 2. Auflager-Symbole (Aufgabe 1.1) an den verformten Knotenpositionen
            foreach (var node in _currentModel.Nodes)
            {
                bool fx = _currentModel.FixedDofs.Contains(node.DofX);
                bool fy = _currentModel.FixedDofs.Contains(node.DofY);
                if (fx || fy) SupportSymbol.Draw(TrussCanvas, DeformedPos(node), fx, fy);
            }

            // 3. Verformtes System: blau = Zug, rot = Druck, Strichstärke w = 2 + 3 |N| / N_max
            double nMax = Math.Max(_currentSolution.ElementForces.Values.Select(Math.Abs).DefaultIfEmpty(0.0).Max(), 1e-9);
            bool blinkOn = (_blinkCounter / 6) % 2 == 0;

            foreach (var elem in _currentModel.Elements)
            {
                var p1 = DeformedPos(elem.Node1);
                var p2 = DeformedPos(elem.Node2);

                double force = _currentSolution.ElementForces.GetValueOrDefault(elem.Id, 0.0);
                bool buckled = elem.IsBuckling(force);

                Brush color = force >= 0.0 ? Brushes.SteelBlue : Brushes.Crimson;
                double thickness = 2.0 + 3.0 * Math.Abs(force) / nMax;

                if (buckled)
                {
                    // Warnanzeige: blinkt gelb/orange
                    color = blinkOn ? Brushes.Orange : Brushes.Gold;
                    thickness = 7;
                }

                TrussCanvas.Children.Add(new Line
                {
                    X1 = p1.X, Y1 = p1.Y,
                    X2 = p2.X, Y2 = p2.Y,
                    Stroke = color,
                    StrokeThickness = thickness
                });

                // Kraftbeschriftung: bei kleinen Modellen an jedem Stab, beim Kran nur bei Knickgefahr
                if (!isCrane || buckled)
                {
                    var mid = new Point((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);
                    string label = buckled
                        ? $"S{elem.Id}: {force / 1000.0:F1} kN ≥ N_knick {elem.ComputeEulerBucklingLoad() / 1000.0:F1} kN"
                        : $"S{elem.Id}: {force / 1000.0:F1} kN";
                    var text = new TextBlock
                    {
                        Text = label,
                        FontSize = 11,
                        FontWeight = FontWeights.Bold,
                        Foreground = buckled ? Brushes.DarkOrange : color,
                        Background = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))
                    };
                    Canvas.SetLeft(text, mid.X - 25);
                    Canvas.SetTop(text, mid.Y - 15);
                    TrussCanvas.Children.Add(text);
                }
            }

            // 4. Laufkatze (Track A)
            if (isCrane && _craneStep != null)
            {
                var (left, right, xi) = PortalCraneModel.LocateTrolley(_craneStep.X);
                var pl = DeformedPos(_currentModel.Nodes[left]);
                var pr = DeformedPos(_currentModel.Nodes[right]);
                var pt = new Point(pl.X + (pr.X - pl.X) * xi, pl.Y + (pr.Y - pl.Y) * xi);

                var body = new Rectangle { Width = 28, Height = 14, Fill = Brushes.DimGray, Stroke = Brushes.Black, StrokeThickness = 1 };
                Canvas.SetLeft(body, pt.X - 14);
                Canvas.SetTop(body, pt.Y - 24);
                TrussCanvas.Children.Add(body);
                foreach (double dx in new[] { -8.0, 8.0 })
                {
                    var wheel = new Ellipse { Width = 8, Height = 8, Fill = Brushes.Black };
                    Canvas.SetLeft(wheel, pt.X + dx - 4);
                    Canvas.SetTop(wheel, pt.Y - 10);
                    TrussCanvas.Children.Add(wheel);
                }
            }

            // 5. Knoten einzeichnen
            foreach (var node in _currentModel.Nodes)
            {
                var p = DeformedPos(node);
                double r = isCrane ? 4 : 6;

                var circle = new Ellipse
                {
                    Width = 2 * r,
                    Height = 2 * r,
                    Fill = Brushes.DarkSlateGray,
                    Stroke = Brushes.White,
                    StrokeThickness = isCrane ? 1 : 2
                };
                Canvas.SetLeft(circle, p.X - r);
                Canvas.SetTop(circle, p.Y - r);
                TrussCanvas.Children.Add(circle);

                if (!isCrane)
                {
                    var nodeLabel = new TextBlock
                    {
                        Text = $"K{node.Id + 1}",
                        FontSize = 10,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.Black
                    };
                    Canvas.SetLeft(nodeLabel, p.X + 8);
                    Canvas.SetTop(nodeLabel, p.Y - 15);
                    TrussCanvas.Children.Add(nodeLabel);
                }
            }

            // 6. Kraftpfeile (Aufgabe 1.1): rot = äußere Lasten, grün = Auflagerreaktionen
            DrawForceArrows(DeformedPos);
        }

        private void DrawForceArrows(Func<Node, Point> deformedPos)
        {
            if (_currentModel == null || _currentSolution == null) return;

            // Größte Kraftkomponente -> Pfeillängen normieren (36..80 px)
            double fMax = 0.0;
            for (int dof = 0; dof < _currentModel.TotalDofs; dof++)
            {
                fMax = Math.Max(fMax, Math.Abs(_currentModel.ExternalForces[dof]));
            }
            foreach (var kv in _currentSolution.ReactionForces) fMax = Math.Max(fMax, Math.Abs(kv.Value));
            if (fMax < 1e-9) return;

            double threshold = 1e-6 * fMax; // Rundungsrauschen (z. B. 1e-12 N) nicht zeichnen

            void Arrow(int dof, double force, Brush brush)
            {
                if (Math.Abs(force) < threshold) return;

                var node = _currentModel!.Nodes[dof / 2];
                bool horizontal = dof % 2 == 0;
                var p = deformedPos(node);

                // Bildschirmrichtung der Kraft (Y-Achse zeigt am Bildschirm nach unten)
                var dir = horizontal
                    ? new Vector(Math.Sign(force), 0.0)
                    : new Vector(0.0, -Math.Sign(force));

                double len = 36.0 + 44.0 * Math.Abs(force) / fMax;
                Point head = p - dir * 9.0;       // Spitze knapp am Knoten
                Point tail = head - dir * len;

                VectorArrow.Draw(TrussCanvas, tail, head, brush, 2.5);

                var label = new TextBlock
                {
                    Text = $"{Math.Abs(force) / 1000.0:F2} kN",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = brush,
                    Background = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255))
                };
                Canvas.SetLeft(label, tail.X + (horizontal ? -14 : 6));
                Canvas.SetTop(label, tail.Y + (horizontal ? -18 : -8));
                TrussCanvas.Children.Add(label);
            }

            for (int dof = 0; dof < _currentModel.TotalDofs; dof++)
            {
                Arrow(dof, _currentModel.ExternalForces[dof], Brushes.Red);
            }
            foreach (var kv in _currentSolution.ReactionForces)
            {
                Arrow(kv.Key, kv.Value, Brushes.ForestGreen);
            }
        }

        // ------------------------------------------------------------------
        // Wanderlast-Animation (Track A)
        // ------------------------------------------------------------------

        private void Timer_Tick(object? sender, EventArgs e)
        {
            _blinkCounter++;

            if (CurrentMode != ViewMode.Crane) return;

            if (_isPlaying)
            {
                _trolleyX += SpeedSlider.Value * TimerIntervalSeconds;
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
                string md = BuildCraneReport(LoadSlider.Value * 1000.0, 0.5);
                File.WriteAllText(dlg.FileName, md, new UTF8Encoding(false));
                MessageBox.Show(this, "Bericht gespeichert:\n" + dlg.FileName, "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                MessageBox.Show(this, "Export fehlgeschlagen: " + ex.Message, "Export", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Fährt die Laufkatze in Schritten dx von 0 bis 24 m ab, löst in jedem Schritt via Cholesky
        /// und protokolliert Kräfte, Knicknachweis und die Gleichgewichtsinvariante.
        /// </summary>
        private static string BuildCraneReport(double fy, double dx)
        {
            var model = PortalCraneModel.Create();
            var sb = new StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;

            sb.AppendLine("# Track A – Messprotokoll Wanderlast (automatisch erzeugt)");
            sb.AppendLine();
            sb.AppendLine($"- Datum: {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"- Last: F = {fy / 1000.0:F1} kN (negativ = nach unten), Schrittweite {dx:F2} m");
            sb.AppendLine($"- Knoten: {model.Nodes.Count}, Stäbe: {model.Elements.Count}");
            sb.AppendLine($"- Rohr D = {PortalCraneModel.OuterDiameter * 1000:F0} mm, t = {PortalCraneModel.WallThickness * 1000:F0} mm, " +
                          $"A = {PortalCraneModel.Area * 1e4:F3} cm², I = {PortalCraneModel.Inertia * 1e8:F2} cm⁴");
            sb.AppendLine();
            sb.AppendLine("| x [m] | u_max [mm] | N_max Zug [kN] (Stab) | N_min Druck [kN] (Stab) | max N/N_knick | Knicken | ΣFx [N] | ΣFy [N] |");
            sb.AppendLine("|---:|---:|---:|---:|---:|:---:|---:|---:|");

            double worst = 0.0;
            int steps = (int)Math.Round(PortalCraneModel.Span / dx);
            for (int i = 0; i <= steps; i++)
            {
                double x = i * dx;
                var r = PortalCraneModel.AnalyseStep(model, x, fy);
                worst = Math.Max(worst, Math.Max(Math.Abs(r.Solution.SumFx), Math.Abs(r.Solution.SumFy)));
                sb.AppendLine(string.Format(inv,
                    "| {0:F2} | {1:F3} | {2:F2} (S{3}) | {4:F2} (S{5}) | {6:F3} | {7} | {8:E2} | {9:E2} |",
                    x, r.MaxDeflection * 1000.0,
                    r.MaxTension / 1000.0, r.MaxTensionId,
                    r.MaxCompression / 1000.0, r.MaxCompressionId,
                    r.MaxUtilization,
                    r.BucklingIds.Count == 0 ? "–" : string.Join(",", r.BucklingIds.Select(id => "S" + id)),
                    r.Solution.SumFx, r.Solution.SumFy));
            }

            sb.AppendLine();
            sb.AppendLine(string.Format(inv, "**Größter Gleichgewichtsfehler über alle {0} Laststellungen: {1:E3} N** ({2})",
                steps + 1, worst, worst < 1e-9 ? "< 1e-9 N, Invariante erfüllt" : "ACHTUNG: > 1e-9 N"));
            return sb.ToString();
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
            }
            else
            {
                LoadLabel.Text = "Punktlast F_y [kN]:";
                LoadSlider.Value = -10;
                DeformScaleSlider.Value = CurrentMode == ViewMode.Cantilever ? 100 : 1000;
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
