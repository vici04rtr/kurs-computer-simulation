using System;
using System.Collections.Generic;
using SFunctionSimulation.Core;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Simulation
{
    /// <summary>
    /// Ergebnis eines Simulationslaufs: Zeitgitter, Zustände und Ausgänge an jedem Gitterpunkt.
    /// </summary>
    public sealed class SimulationResult
    {
        public required double[] Time { get; init; }
        public required double[][] States { get; init; }
        public required double[][] Outputs { get; init; }
        public required double[][] Inputs { get; init; }
        public required SolverMethod Method { get; init; }
        public required double StepSize { get; init; }

        /// <summary>True, wenn der Lauf wegen numerischer Instabilität abgebrochen wurde.</summary>
        public bool Diverged { get; init; }

        /// <summary>Zeitpunkt des Abbruchs (NaN, wenn nicht divergiert).</summary>
        public double DivergenceTime { get; init; } = double.NaN;

        public int Count => Time.Length;

        /// <summary>Zeitreihe eines Ausgangs y[index].</summary>
        public double[] Output(int index)
        {
            var r = new double[Count];
            for (int k = 0; k < Count; k++) r[k] = Outputs[k][index];
            return r;
        }

        /// <summary>Zeitreihe eines Zustands x[index].</summary>
        public double[] State(int index)
        {
            var r = new double[Count];
            for (int k = 0; k < Count; k++) r[k] = States[k][index];
            return r;
        }

        /// <summary>Zeitreihe eines Eingangs u[index].</summary>
        public double[] Input(int index)
        {
            var r = new double[Count];
            for (int k = 0; k < Count; k++) r[k] = Inputs[k][index];
            return r;
        }
    }

    /// <summary>
    /// Fester-Schrittweiten-Simulator für S-Function-Blöcke. Eingänge werden über einen Schritt
    /// konstant gehalten (Zero-Order-Hold, wie ein abtastendes Steuergerät bzw. Simulink-Fixed-Step).
    /// </summary>
    public static class SimulationRunner
    {
        /// <summary>
        /// Simuliert das System von t = 0 bis tEnd mit fester Schrittweite h.
        /// </summary>
        /// <param name="inputs">Eingangsfunktion u(t), ausgewertet an den Gitterpunkten t_k = k*h.</param>
        /// <param name="divergenceLimit">Betragsgrenze, ab der der Lauf als divergiert abgebrochen wird.</param>
        public static SimulationResult Run(ISFunction system, double[] x0, Func<double, double[]> inputs,
                                           SolverMethod method, double h, double tEnd,
                                           double divergenceLimit = 1e6)
        {
            if (h <= 0) throw new ArgumentOutOfRangeException(nameof(h));
            int steps = (int)Math.Round(tEnd / h);

            var time = new List<double>(steps + 1);
            var states = new List<double[]>(steps + 1);
            var outputs = new List<double[]>(steps + 1);
            var ins = new List<double[]>(steps + 1);

            double[] x = (double[])x0.Clone();
            bool diverged = false;
            double tDiv = double.NaN;

            for (int k = 0; k <= steps; k++)
            {
                double t = k * h;   // Gitterzeit ohne Akkumulation von Rundungsfehlern
                double[] u = inputs(t);

                time.Add(t);
                states.Add(x);
                outputs.Add(system.ComputeOutputs(t, x, u));
                ins.Add(u);

                if (k == steps) break;

                double[] xNext = OdeSolver.Step(method, system, t, x, u, h);
                if (!IsFinite(xNext, divergenceLimit))
                {
                    diverged = true;
                    tDiv = t + h;
                    break;
                }
                x = xNext;
            }

            return new SimulationResult
            {
                Time = time.ToArray(),
                States = states.ToArray(),
                Outputs = outputs.ToArray(),
                Inputs = ins.ToArray(),
                Method = method,
                StepSize = h,
                Diverged = diverged,
                DivergenceTime = tDiv
            };
        }

        private static bool IsFinite(double[] x, double limit)
        {
            foreach (double v in x)
            {
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > limit) return false;
            }
            return true;
        }
    }
}
