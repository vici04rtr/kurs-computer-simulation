using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using SFunctionSimulation.Models;
using SFunctionSimulation.Simulation;
using SFunctionSimulation.Solvers;
using SFunctionSimulation.Visualization;

namespace SFunctionSimulation
{
    public partial class MainWindow : Window
    {
        /// <summary>Wählbare Schrittweiten (Reihenfolge wie in StepSizeCombo).</summary>
        private static readonly double[] StepSizes = { 0.0005, 0.001, 0.002, 0.005, 0.01, 0.025, 0.040, 0.050, 0.055 };

        /// <summary>Schrittweiten des Verfahrensvergleichs (A.1/A.4), alle Vielfache von h_ref = 0,05 ms.</summary>
        private static readonly double[] BenchmarkSteps = { 0.0005, 0.001, 0.002, 0.005, 0.010 };

        public MainWindow()
        {
            InitializeComponent();
            Loaded += (s, e) =>
            {
                RunSimulation();
                RunBenchmark();
            };
        }

        private void StartSimulation_Click(object sender, RoutedEventArgs e) => RunSimulation();

        private void RunBenchmark_Click(object sender, RoutedEventArgs e) => RunBenchmark();

        // ------------------------------------------------------------------ Eingaben

        /// <summary>
        /// Kulturunabhängiges Parsen: akzeptiert "10,0" und "10.0".
        /// (double.TryParse mit de-AT würde "10.0" als 100 interpretieren!)
        /// </summary>
        private static double ParseDouble(string text, double fallback)
        {
            string s = text.Trim().Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v)
                ? v
                : fallback;
        }

        private SolverMethod SelectedSolver => SolverCombo.SelectedIndex switch
        {
            0 => SolverMethod.EulerRK1,
            1 => SolverMethod.HeunRK2,
            _ => SolverMethod.RungeKuttaRK4
        };

        private double SelectedStepSize =>
            StepSizes[Math.Clamp(StepSizeCombo.SelectedIndex, 0, StepSizes.Length - 1)];

        // ------------------------------------------------------------------ Simulation

        private void RunSimulation()
        {
            var sw = Stopwatch.StartNew();
            var method = SelectedSolver;
            double h = SelectedStepSize;

            RunStage1(method, h);
            RunThermal(method, h);
            RunStability(h);

            sw.Stop();
            StatusBarText.Text = $"Simulation mit {OdeSolver.DisplayName(method)}, h = {h * 1000:0.###} ms abgeschlossen " +
                                 $"({sw.Elapsed.TotalMilliseconds:F0} ms Rechenzeit inkl. RK4-Referenzläufen).";
        }

        /// <summary>
        /// Stufe 1 (Aufgaben 1.1 &amp; 1.3): Beide Konfigurationen MIT/OHNE Anti-Windup werden berechnet
        /// und übereinander dargestellt.
        /// </summary>
        private void RunStage1(SolverMethod method, double h)
        {
            double wTarget = ParseDouble(TargetAngleBox.Text, 10.0);
            double mLoad = ParseDouble(LoadTorqueBox.Text, 2.5);
            double tEnd = Math.Clamp(ParseDouble(DurationBox.Text, 6.0), 0.5, 60.0);
            var profile = LoadProfile.Stage1(mLoad);

            var aw = Scenarios.RunStage1(wTarget, mLoad, antiWindup: true, method, h, tEnd);
            var noAw = Scenarios.RunStage1(wTarget, mLoad, antiWindup: false, method, h, tEnd);
            var reference = Scenarios.RunStage1(wTarget, mLoad, antiWindup: true,
                                                SolverMethod.RungeKuttaRK4, SolverBenchmark.ReferenceStep, tEnd);

            // Kennwerte (Überschwingen nach Lastwegfall, Integrator, Einschwingzeit)
            double tLoadEnd = profile.Stages[0].TEnd;
            double OvershootAfterLoad(SimulationResult r)
            {
                double[] th = r.Output(0);
                double max = double.NegativeInfinity;
                for (int k = 0; k < r.Count; k++)
                    if (r.Time[k] >= tLoadEnd) max = Math.Max(max, th[k]);
                if (double.IsNegativeInfinity(max) || wTarget == 0) return double.NaN;
                return Math.Max(0.0, (max - wTarget) / Math.Abs(wTarget) * 100.0);
            }
            double SettlingTime(SimulationResult r)
            {
                // letzter Zeitpunkt außerhalb des ±2-%-Bands (mind. 0,05 rad)
                double band = Math.Max(0.02 * Math.Abs(wTarget), 0.05);
                double[] th = r.Output(0);
                double last = 0.0;
                for (int k = 0; k < r.Count; k++)
                    if (Math.Abs(th[k] - wTarget) > band) last = r.Time[k];
                return last;
            }

            double xiAw = aw.Output(5).Select(Math.Abs).Max();
            double xiNo = noAw.Output(5).Select(Math.Abs).Max();
            double tsAw = SettlingTime(aw), tsNo = SettlingTime(noAw);
            double tSim = aw.Time[^1];

            OvershootText.Text = $"Überschwingen nach Last: MIT {OvershootAfterLoad(aw):F1} % │ OHNE {OvershootAfterLoad(noAw):F1} %";
            MaxXiText.Text = $"Max. |x_i|: MIT {xiAw:F2} │ OHNE {xiNo:F2}";
            SettlingText.Text = $"Letzter Austritt ±2 %-Band: MIT {FormatSettling(tsAw, tSim)} │ OHNE {FormatSettling(tsNo, noAw.Time[^1])}";
            double err = SolverBenchmark.MaxAngleError(aw, reference);
            Stage1ErrorText.Text = double.IsFinite(err)
                ? $"||θ_h − θ_ref||∞ = {err:E2} rad"
                : "||θ_h − θ_ref||∞ = ∞ (divergiert)";

            if (aw.Diverged || noAw.Diverged)
            {
                StatusNote.Text = $"NUMERISCH INSTABIL: {OdeSolver.DisplayName(method)} divergiert bei h = {h * 1000:0.###} ms!";
                StatusNote.Foreground = Brushes.Crimson;
            }
            else
            {
                StatusNote.Text = "Stabil – Clamping friert x_i bei Sättigung ein";
                StatusNote.Foreground = Brushes.ForestGreen;
            }

            PlotBuilder.Stage1Position(PlotPosition.Plot, aw, noAw, wTarget, profile);
            PlotPosition.Refresh();
            PlotBuilder.Stage1Actuator(PlotActuator.Plot, aw, noAw);
            PlotActuator.Refresh();
        }

        private static string FormatSettling(double ts, double tSim)
            => ts >= tSim - 1e-9 ? $"> {tSim:F1} s (nicht eingeschwungen)" : $"{ts:F2} s";

        /// <summary>
        /// Track A (A.2/A.3): 5-Zustands-Modell mit T_Cu, temperaturabhängigem R_A und Derating.
        /// </summary>
        private void RunThermal(SolverMethod method, double h)
        {
            double wTarget = ParseDouble(ThermalTargetBox.Text, LoadProfile.TrackATargetAngle);
            double scale = ParseDouble(LoadScaleBox.Text, 1.0);
            bool antiWindup = AntiWindupCheck.IsChecked ?? true;
            bool derating = DeratingCheck.IsChecked ?? true;
            var profile = LoadProfile.TrackAMultiStage(scale);

            var main = Scenarios.RunThermal(wTarget, profile, antiWindup, derating, method, h);
            var noAw = Scenarios.RunThermal(wTarget, profile, antiWindup: false, derating, method, h);
            var noDerating = Scenarios.RunThermal(wTarget, profile, antiWindup, derating: false, method, h);
            var reference = Scenarios.RunThermal(wTarget, profile, antiWindup, derating,
                                                 SolverMethod.RungeKuttaRK4, SolverBenchmark.ReferenceStep);

            var motor = new ThermalServoMotor();
            double[] tCu = main.Output(6);
            int kMax = Array.IndexOf(tCu, tCu.Max());
            double tCuNoDer = noDerating.Output(6).Max();

            TMaxText.Text = $"T_Cu,max = {tCu[kMax]:F1} °C bei t = {main.Time[kMax]:F2} s (ohne Derating: {tCuNoDer:F1} °C)";
            UMaxMinText.Text = $"min. u_max(T_Cu) = {main.Output(7).Min():F1} V";
            ThermalXiText.Text = $"Max. |x_i|: aktuell {main.Output(5).Select(Math.Abs).Max():F2} │ OHNE AW {noAw.Output(5).Select(Math.Abs).Max():F2}";
            double err = SolverBenchmark.MaxAngleError(main, reference);
            ThermalErrorText.Text = double.IsFinite(err)
                ? $"||θ_h − θ_ref||∞ = {err:E2} rad"
                : "||θ_h − θ_ref||∞ = ∞ (divergiert)";

            if (main.Diverged)
            {
                ThermalStatus.Text = $"DIVERGIERT bei t = {main.DivergenceTime:F3} s (R_A(T) steigt ⇒ |λ_el| wächst!)";
                ThermalStatus.Foreground = Brushes.Crimson;
            }
            else if (tCu.Max() > motor.TWarn && derating)
            {
                ThermalStatus.Text = "Derating aktiv: T_Cu > 80 °C ⇒ u_max reduziert";
                ThermalStatus.Foreground = Brushes.DarkOrange;
            }
            else
            {
                ThermalStatus.Text = "Thermisch unkritisch";
                ThermalStatus.Foreground = Brushes.ForestGreen;
            }

            PlotBuilder.ThermalAngle(PlotThermalAngle.Plot, main, noAw, profile);
            PlotThermalAngle.Refresh();
            PlotBuilder.ThermalVoltage(PlotThermalVoltage.Plot, main);
            PlotThermalVoltage.Refresh();
            PlotBuilder.ThermalCurrent(PlotThermalCurrent.Plot, main);
            PlotThermalCurrent.Refresh();
            PlotBuilder.ThermalTemperature(PlotThermalTemperature.Plot, main, noDerating, motor.TWarn, motor.TCrit);
            PlotThermalTemperature.Refresh();
        }

        /// <summary>
        /// Aufgabe 1.1: Leerlauf-Spannungssprung 24 V am ungeregelten Motor mit allen drei Verfahren
        /// bei der gewählten Schrittweite (Live-Stresstest der Stabilitätsgrenze).
        /// </summary>
        private void RunStability(double h)
        {
            var motor = new DCMotorOpenLoop();
            double omegaInf = DCMotorWithAntiWindup.TheoreticalIdleSpeed(24.0, motor.RA, motor.LA, motor.Km, motor.Ke, motor.D);
            var runs = Enum.GetValues<SolverMethod>()
                .Select(m => SimulationRunner.Run(motor, new double[3], t => new[] { 24.0, 0.0 }, m, h, 8.0))
                .ToList();
            PlotBuilder.Stability(PlotStability.Plot, runs, omegaInf);
            PlotStability.Refresh();
        }

        // ------------------------------------------------------------------ Benchmark

        private void RunBenchmark()
        {
            Func<SolverMethod, double, SimulationResult> scenario;
            string name;
            switch (ScenarioCombo.SelectedIndex)
            {
                case 1:
                    scenario = (m, h) => Scenarios.RunThermal(LoadProfile.TrackATargetAngle, LoadProfile.TrackAMultiStage(),
                                                              true, true, m, h);
                    name = "Track A, Clamping + Derating";
                    break;
                case 2:
                    scenario = (m, h) => Scenarios.RunStage1(10.0, 2.5, true, m, h);
                    name = "Stufe 1, Clamping";
                    break;
                default:
                    scenario = (m, h) => Scenarios.RunThermal(0.5, new LoadProfile(), true, true, m, h);
                    name = "glatt, ohne Sättigung";
                    break;
            }

            var rows = SolverBenchmark.Run(scenario, Enum.GetValues<SolverMethod>(), BenchmarkSteps);
            BenchmarkTable.Text =
                $"Szenario: {name}\nReferenz: RK4, h_ref = {SolverBenchmark.ReferenceStep * 1000:0.##} ms, t = 0 … 4 s\n" +
                "p_exp = log(e_i / e_(i-1)) / log(h_i / h_(i-1))\n\n" +
                SolverBenchmark.FormatTable(rows);
            PlotBuilder.Convergence(PlotConvergence.Plot, rows, name);
            PlotConvergence.Refresh();
        }
    }
}
