using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Solvers
{
    /// <summary>
    /// Auswahl des expliziten Einschrittverfahrens.
    /// </summary>
    public enum SolverMethod
    {
        /// <summary>Expliziter Euler, 1 Stufe, Ordnung 1.</summary>
        EulerRK1,
        /// <summary>Verfahren von Heun, 2 Stufen, Ordnung 2.</summary>
        HeunRK2,
        /// <summary>Klassisches Runge-Kutta, 4 Stufen, Ordnung 4.</summary>
        RungeKuttaRK4
    }

    /// <summary>
    /// Einheitlicher Einstiegspunkt für alle Integratoren (Strategie-Auswahl über <see cref="SolverMethod"/>).
    /// </summary>
    public static class OdeSolver
    {
        public static double[] Step(SolverMethod method, ISFunction system, double t, double[] x, double[] u, double h)
        {
            return method switch
            {
                SolverMethod.EulerRK1 => EulerExplicitSolver.Step(system, t, x, u, h),
                SolverMethod.HeunRK2 => HeunSolver.Step(system, t, x, u, h),
                SolverMethod.RungeKuttaRK4 => RungeKutta4Solver.Step(system, t, x, u, h),
                _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unbekanntes Verfahren")
            };
        }

        /// <summary>Theoretische globale Konvergenzordnung p des Verfahrens.</summary>
        public static int Order(SolverMethod method) => method switch
        {
            SolverMethod.EulerRK1 => 1,
            SolverMethod.HeunRK2 => 2,
            SolverMethod.RungeKuttaRK4 => 4,
            _ => throw new ArgumentOutOfRangeException(nameof(method))
        };

        /// <summary>Anzahl der Funktionsauswertungen f(t,x,u) pro Schritt (Rechenaufwand).</summary>
        public static int Stages(SolverMethod method) => Order(method) switch { 1 => 1, 2 => 2, _ => 4 };

        public static string DisplayName(SolverMethod method) => method switch
        {
            SolverMethod.EulerRK1 => "Euler RK1",
            SolverMethod.HeunRK2 => "Heun RK2",
            SolverMethod.RungeKuttaRK4 => "Runge-Kutta RK4",
            _ => method.ToString()
        };
    }
}
