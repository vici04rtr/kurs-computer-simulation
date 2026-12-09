using System;
using System.Collections.Generic;
using System.Linq;
using ScottPlot;
using SFunctionSimulation.Simulation;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Visualization
{
    /// <summary>
    /// Baut alle ScottPlot-5-Diagramme auf. Arbeitet ausschließlich auf <see cref="Plot"/>-Objekten
    /// (nicht auf WPF-Controls) und ist dadurch auch ohne Oberfläche testbar bzw. als PNG exportierbar.
    /// </summary>
    public static class PlotBuilder
    {
        // Farbkonvention: Blau durchgezogen = MIT Clamping, Rot gestrichelt = OHNE Anti-Windup
        public static readonly Color ColorAw = Color.FromHex("#1A5FB4");
        public static readonly Color ColorNoAw = Color.FromHex("#C01C28");
        public static readonly Color ColorSetpoint = Color.FromHex("#5E5C64");
        public static readonly Color ColorIntegrator = Color.FromHex("#0F8A8A");
        public static readonly Color ColorIntegratorNoAw = Color.FromHex("#C64600");
        public static readonly Color ColorTemp = Color.FromHex("#E66100");
        public static readonly Color ColorLimit = Color.FromHex("#9141AC");
        public static readonly Color ColorLoad = Color.FromHex("#26A269");
        public static readonly Color ColorSpan = Color.FromHex("#F6D32D").WithAlpha(0.18);

        public static readonly Dictionary<SolverMethod, Color> SolverColors = new()
        {
            [SolverMethod.EulerRK1] = Color.FromHex("#C01C28"),
            [SolverMethod.HeunRK2] = Color.FromHex("#E66100"),
            [SolverMethod.RungeKuttaRK4] = Color.FromHex("#1A5FB4"),
        };

        private static ScottPlot.Plottables.Scatter AddLine(Plot plot, double[] xs, double[] ys, string label,
            Color color, float width = 2f, LinePattern? pattern = null)
        {
            var sp = plot.Add.Scatter(xs, ys);
            sp.LegendText = label;
            sp.Color = color;
            sp.LineWidth = width;
            sp.MarkerSize = 0;
            sp.LinePattern = pattern ?? LinePattern.Solid;
            return sp;
        }

        /// <summary>Waagrechte Referenzlinie über den Zeitbereich [t0, t1] mit Legendeneintrag.</summary>
        private static void AddLevel(Plot plot, double t0, double t1, double y, string label, Color color)
        {
            AddLine(plot, new[] { t0, t1 }, new[] { y, y }, label, color, 1.5f, LinePattern.Dotted);
        }

        private static void Setup(Plot plot, string title, string yLabel, string xLabel = "Zeit t [s]")
        {
            plot.Clear();
            plot.Axes.Right.Label.Text = string.Empty;
            plot.Title(title);
            plot.Axes.Left.Label.Text = yLabel;
            plot.Axes.Bottom.Label.Text = xLabel;
        }

        private static void ShadeLoadStages(Plot plot, LoadProfile profile, double tEnd)
        {
            foreach (var s in profile.Stages)
            {
                if (s.Torque == 0.0) continue;
                var span = plot.Add.HorizontalSpan(s.TStart, Math.Min(s.TEnd, tEnd));
                span.FillStyle.Color = ColorSpan;
                span.LineStyle.Width = 0;
            }
        }

        private static string Suffix(SimulationResult r)
            => r.Diverged ? $"  [DIVERGIERT bei t = {r.DivergenceTime:F3} s]" : string.Empty;

        // ------------------------------------------------------------------ Stufe 1

        /// <summary>Aufgabe 1.3: Drehwinkel MIT (blau) und OHNE (rot gestrichelt) Anti-Windup im selben Diagramm.</summary>
        public static void Stage1Position(Plot plot, SimulationResult aw, SimulationResult noAw,
                                          double wTarget, LoadProfile profile)
        {
            Setup(plot, $"Drehwinkel θ(t): MIT vs. OHNE Anti-Windup ({OdeSolver.DisplayName(aw.Method)}, h = {aw.StepSize * 1000:0.###} ms)",
                  "Winkel θ [rad]");
            double tEnd = aw.Time[^1];
            ShadeLoadStages(plot, profile, Math.Max(tEnd, noAw.Time[^1]));

            AddLine(plot, aw.Time, aw.Input(0), "Sollwert w(t)", ColorSetpoint, 2f, LinePattern.Dotted);
            AddLine(plot, aw.Time, aw.Output(0), "θ(t) MIT Clamping" + Suffix(aw), ColorAw, 2.5f);
            AddLine(plot, noAw.Time, noAw.Output(0), "θ(t) OHNE Anti-Windup" + Suffix(noAw), ColorNoAw, 2f, LinePattern.Dashed);

            plot.ShowLegend(Alignment.UpperLeft);
            plot.Axes.AutoScale();
        }

        /// <summary>Stellgröße u_A (linke Achse) und Integrator x_i (rechte Achse) beider Varianten.</summary>
        public static void Stage1Actuator(Plot plot, SimulationResult aw, SimulationResult noAw)
        {
            Setup(plot, "Stellspannung u_A(t) (links) & Integrator x_i(t) (rechts)", "Spannung u_A [V]");

            AddLine(plot, aw.Time, aw.Output(3), "u_A MIT Clamping", ColorAw, 2f);
            AddLine(plot, noAw.Time, noAw.Output(3), "u_A OHNE Anti-Windup", ColorNoAw, 1.5f, LinePattern.Dashed);

            var xiAw = AddLine(plot, aw.Time, aw.Output(5), "x_i MIT Clamping", ColorIntegrator, 2.5f);
            var xiNo = AddLine(plot, noAw.Time, noAw.Output(5), "x_i OHNE Anti-Windup", ColorIntegratorNoAw, 2f, LinePattern.Dashed);
            xiAw.Axes.YAxis = plot.Axes.Right;
            xiNo.Axes.YAxis = plot.Axes.Right;
            plot.Axes.Right.Label.Text = "Integrator x_i [rad·s]";

            plot.ShowLegend(Alignment.UpperLeft);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsY(-30, 30, plot.Axes.Left);
        }

        // ------------------------------------------------------------------ Track A (thermisch)

        public static void ThermalAngle(Plot plot, SimulationResult main, SimulationResult noAw, LoadProfile profile)
        {
            Setup(plot, "Drehwinkel θ(t)", "θ [rad]");
            ShadeLoadStages(plot, profile, main.Time[^1]);
            AddLine(plot, main.Time, main.Input(0), "Sollwert w", ColorSetpoint, 2f, LinePattern.Dotted);
            AddLine(plot, main.Time, main.Output(0), "θ MIT Clamping" + Suffix(main), ColorAw, 2.5f);
            AddLine(plot, noAw.Time, noAw.Output(0), "θ OHNE Anti-Windup" + Suffix(noAw), ColorNoAw, 1.8f, LinePattern.Dashed);
            plot.ShowLegend(Alignment.LowerLeft);
            plot.Axes.AutoScale();
        }

        public static void ThermalVoltage(Plot plot, SimulationResult main)
        {
            Setup(plot, "Stellspannung u_A(t) & Derating-Grenze ±u_max(T_Cu)", "Spannung [V]");
            double[] uMax = main.Output(7);
            AddLine(plot, main.Time, uMax, "+u_max(T_Cu)", ColorLimit, 2f, LinePattern.Dashed);
            AddLine(plot, main.Time, uMax.Select(v => -v).ToArray(), "−u_max(T_Cu)", ColorLimit, 2f, LinePattern.Dashed);
            AddLine(plot, main.Time, main.Output(3), "u_A (gesättigt)", ColorAw, 2f);
            plot.ShowLegend(Alignment.LowerRight);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsY(-28, 28);
        }

        public static void ThermalCurrent(Plot plot, SimulationResult main)
        {
            Setup(plot, "Ankerstrom i_A(t) (links) & Lastmoment M_Last(t) (rechts)", "Strom i_A [A]");
            AddLine(plot, main.Time, main.Output(2), "i_A", ColorAw, 2f);
            var load = AddLine(plot, main.Time, main.Input(1), "M_Last", ColorLoad, 2f, LinePattern.Dashed);
            load.Axes.YAxis = plot.Axes.Right;
            plot.Axes.Right.Label.Text = "M_Last [N·m]";
            plot.ShowLegend(Alignment.UpperRight);
            plot.Axes.AutoScale();
        }

        public static void ThermalTemperature(Plot plot, SimulationResult main, SimulationResult noDerating,
                                              double tWarn, double tCrit)
        {
            Setup(plot, "Wicklungstemperatur T_Cu(t)", "T_Cu [°C]");
            double tEnd = main.Time[^1];
            AddLevel(plot, 0, tEnd, tWarn, $"T_warn = {tWarn:0} °C (Derating-Beginn)", ColorLimit);
            AddLevel(plot, 0, tEnd, tCrit, $"T_crit = {tCrit:0} °C (u_max = 12 V)", ColorNoAw);
            AddLine(plot, noDerating.Time, noDerating.Output(6), "T_Cu OHNE Derating", ColorSetpoint, 1.8f, LinePattern.Dashed);
            AddLine(plot, main.Time, main.Output(6), "T_Cu (aktuelle Konfiguration)", ColorTemp, 2.5f);
            plot.ShowLegend(Alignment.UpperLeft);
            plot.Axes.AutoScale();
        }

        // ------------------------------------------------------------------ Solver-Vergleich

        /// <summary>Doppelt-logarithmisches Konvergenzdiagramm ||θ_h − θ_ref||∞ über h inkl. Steigungsdreiecken.</summary>
        public static void Convergence(Plot plot, IReadOnlyList<BenchmarkRow> rows, string scenarioName)
        {
            Setup(plot, $"Konvergenz: max. Winkelfehler vs. Schrittweite ({scenarioName})",
                  "||θ_h − θ_ref||∞ [rad]", "Schrittweite h [ms]");

            foreach (var group in rows.GroupBy(r => r.Method))
            {
                var valid = group.Where(r => double.IsFinite(r.MaxAngleError) && r.MaxAngleError > 0).ToArray();
                if (valid.Length == 0) continue;
                double[] xs = valid.Select(r => Math.Log10(r.StepSize * 1000)).ToArray();
                double[] ys = valid.Select(r => Math.Log10(r.MaxAngleError)).ToArray();
                var sp = plot.Add.Scatter(xs, ys);
                sp.LegendText = $"{OdeSolver.DisplayName(group.Key)} (p_theor = {OdeSolver.Order(group.Key)})";
                sp.Color = SolverColors[group.Key];
                sp.LineWidth = 2;
                sp.MarkerSize = 8;

                // Referenzsteigung h^p durch den ersten Punkt
                int p = OdeSolver.Order(group.Key);
                double[] refY = xs.Select(x => ys[0] + p * (x - xs[0])).ToArray();
                var slope = plot.Add.Scatter(xs, refY);
                slope.LegendText = $"Steigung O(h{(p == 1 ? "¹" : p == 2 ? "²" : "⁴")})";
                slope.Color = SolverColors[group.Key].WithAlpha(0.45);
                slope.LinePattern = LinePattern.Dotted;
                slope.LineWidth = 1.5f;
                slope.MarkerSize = 0;
            }

            ApplyLogTicks(plot.Axes.Bottom);
            ApplyLogTicks(plot.Axes.Left);
            plot.ShowLegend(Alignment.UpperLeft);
            plot.Axes.AutoScale();
        }

        private static void ApplyLogTicks(IAxis axis)
        {
            axis.TickGenerator = new ScottPlot.TickGenerators.NumericAutomatic
            {
                MinorTickGenerator = new ScottPlot.TickGenerators.LogMinorTickGenerator(),
                IntegerTicksOnly = true,
                LabelFormatter = v => Math.Pow(10, v).ToString("0.###E+0")
            };
        }

        /// <summary>
        /// Aufgabe 1.1: Leerlauf-Sprungantwort ω(t) des ungeregelten Motors (24 V) mit Euler/Heun/RK4 bei
        /// gleicher Schrittweite. Die y-Achse ist fest skaliert, damit die Euler-Oszillation sichtbar bleibt.
        /// </summary>
        public static void Stability(Plot plot, IEnumerable<SimulationResult> runs, double omegaInf)
        {
            var list = runs.ToList();
            double h = list.Count > 0 ? list[0].StepSize : double.NaN;
            Setup(plot, $"Stabilitätstest Leerlauf-Sprung 24 V: ω(t) bei h = {h * 1000:0.###} ms  (Euler-Grenze h ≈ 51,3 ms)",
                  "ω [rad/s]");
            double tEnd = list.Count > 0 ? list.Max(r => r.Time[^1]) : 1.0;
            AddLevel(plot, 0, tEnd, omegaInf, $"ω∞ = {omegaInf:0} rad/s (analytisch)", ColorSetpoint);

            foreach (var r in list)
            {
                var sp = AddLine(plot, r.Time, r.State(1), OdeSolver.DisplayName(r.Method) + Suffix(r),
                                 SolverColors[r.Method], r.Method == SolverMethod.RungeKuttaRK4 ? 2.5f : 1.8f,
                                 r.Method == SolverMethod.EulerRK1 ? LinePattern.Solid : LinePattern.Dashed);
                sp.MarkerSize = h >= 0.02 ? 4 : 0;
            }
            plot.ShowLegend(Alignment.LowerRight);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsY(-100, 400);
        }
    }
}
