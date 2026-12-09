using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Simulation
{
    /// <summary>Eine Zeile der Solver-Benchmark-Tabelle.</summary>
    public sealed record BenchmarkRow(
        SolverMethod Method,
        double StepSize,
        double MaxAngleError,        // ||theta_h - theta_ref||_inf [rad]
        double ObservedOrder,        // p = log(e_i/e_{i-1}) / log(h_i/h_{i-1}) (NaN in erster Zeile)
        long FunctionEvaluations,    // Anzahl f(t,x,u)-Aufrufe
        double RuntimeMs,
        bool Diverged);

    /// <summary>
    /// Verfahrensvergleich: maximaler globaler Winkelfehler gegenüber einer hochaufgelösten RK4-Referenz
    /// sowie experimentelle Konvergenzordnung.
    /// </summary>
    public static class SolverBenchmark
    {
        public const double ReferenceStep = 0.00005; // h_ref = 0,05 ms

        /// <summary>
        /// Führt den Vergleich durch.
        /// </summary>
        /// <param name="scenario">Liefert für (Verfahren, h) einen Simulationslauf; Ausgang y[angleOutput] = theta.</param>
        /// <param name="stepSizes">Schrittweiten (müssen ganzzahlige Vielfache von h_ref sein), aufsteigend sortiert.</param>
        public static List<BenchmarkRow> Run(Func<SolverMethod, double, SimulationResult> scenario,
                                             IEnumerable<SolverMethod> methods, double[] stepSizes,
                                             int angleOutput = 0, double hRef = ReferenceStep)
        {
            var reference = scenario(SolverMethod.RungeKuttaRK4, hRef);
            double[] thetaRef = reference.Output(angleOutput);

            var rows = new List<BenchmarkRow>();
            foreach (var method in methods)
            {
                double prevErr = double.NaN, prevH = double.NaN;
                foreach (double h in stepSizes)
                {
                    int ratio = (int)Math.Round(h / hRef);
                    if (ratio < 1 || Math.Abs(ratio * hRef - h) > 1e-12)
                        throw new ArgumentException($"h = {h} ist kein ganzzahliges Vielfaches von h_ref = {hRef}.");

                    var sw = Stopwatch.StartNew();
                    var res = scenario(method, h);
                    sw.Stop();

                    double err = MaxAngleError(res, reference, angleOutput);

                    double order = double.NaN;
                    if (!double.IsNaN(prevErr) && double.IsFinite(err) && double.IsFinite(prevErr) && err > 0 && prevErr > 0)
                    {
                        order = Math.Log(err / prevErr) / Math.Log(h / prevH);
                    }

                    long fEvals = (long)(res.Count - 1) * OdeSolver.Stages(method);
                    rows.Add(new BenchmarkRow(method, h, err, order, fEvals, sw.Elapsed.TotalMilliseconds, res.Diverged));
                    prevErr = err;
                    prevH = h;
                }
            }
            return rows;
        }

        /// <summary>Formatiert die Ergebnisse als Text-Tabelle (Monospace).</summary>
        public static string FormatTable(IEnumerable<BenchmarkRow> rows, CultureInfo? culture = null)
        {
            var c = culture ?? CultureInfo.CurrentCulture;
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(c, "{0,-16} {1,7} {2,13} {3,7} {4,9} {5,10}",
                "Verfahren", "h [ms]", "||e||inf[rad]", "p_exp", "f-Aufrufe", "Zeit [ms]"));
            sb.AppendLine(new string('-', 67));
            foreach (var r in rows)
            {
                string err = r.Diverged ? "divergiert" : r.MaxAngleError.ToString("0.000E+00", c);
                string p = double.IsNaN(r.ObservedOrder) ? "–" : r.ObservedOrder.ToString("0.00", c);
                sb.AppendLine(string.Format(c, "{0,-16} {1,7:0.0##} {2,13} {3,7} {4,9} {5,10:0.0}",
                    OdeSolver.DisplayName(r.Method), r.StepSize * 1000.0, err, p, r.FunctionEvaluations, r.RuntimeMs));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Maximaler globaler Winkelfehler ||theta_h - theta_ref||_inf auf dem gemeinsamen Zeitgitter.
        /// Die Schrittweite des Laufs muss ein ganzzahliges Vielfaches der Referenzschrittweite sein.
        /// Divergierte Läufe liefern +Unendlich.
        /// </summary>
        public static double MaxAngleError(SimulationResult result, SimulationResult reference, int angleOutput = 0)
        {
            if (result.Diverged) return double.PositiveInfinity;
            int ratio = (int)Math.Round(result.StepSize / reference.StepSize);
            if (ratio < 1 || Math.Abs(ratio * reference.StepSize - result.StepSize) > 1e-12)
                throw new ArgumentException("Schrittweite ist kein ganzzahliges Vielfaches der Referenzschrittweite.");

            double err = 0.0;
            for (int k = 0; k < result.Count; k++)
            {
                int kr = k * ratio;
                if (kr >= reference.Count) break;
                err = Math.Max(err, Math.Abs(result.Outputs[k][angleOutput] - reference.Outputs[kr][angleOutput]));
            }
            return err;
        }
    }
}
