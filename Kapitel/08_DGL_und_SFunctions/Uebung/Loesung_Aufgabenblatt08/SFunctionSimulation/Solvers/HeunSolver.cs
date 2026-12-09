using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Solvers
{
    /// <summary>
    /// Verfahren von Heun (explizites Trapezverfahren, Runge-Kutta 2. Ordnung, RK2).
    ///   k1 = f(t_k,     x_k,          u_k)
    ///   k2 = f(t_k + h, x_k + h * k1, u_k)
    ///   x_{k+1} = x_k + h/2 * (k1 + k2)
    /// Konvergenzordnung: lokal O(h^3), global O(h^2).
    /// Stabilitätsfunktion: R(z) = 1 + z + z^2/2  (reelle Grenze: h*|lambda| &lt;= 2).
    /// </summary>
    public static class HeunSolver
    {
        /// <summary>
        /// Führt einen einzelnen Heun-Schritt von t nach t + h aus.
        /// Der übergebene Zustandsvektor x wird NICHT verändert (seiteneffektfrei).
        /// </summary>
        public static double[] Step(ISFunction system, double t, double[] x, double[] u, double h)
        {
            int n = system.StateDimension;

            // k1 = f(t, x, u)
            double[] k1 = system.ComputeDerivatives(t, x, u);

            // Prädiktor (Euler-Schritt): x_pred = x + h * k1
            double[] xPred = new double[n];
            for (int i = 0; i < n; i++)
            {
                xPred[i] = x[i] + h * k1[i];
            }

            // k2 = f(t + h, x_pred, u)
            double[] k2 = system.ComputeDerivatives(t + h, xPred, u);

            // Korrektor (Trapezregel): x_{k+1} = x + h/2 * (k1 + k2)
            double[] xNext = new double[n];
            double hHalf = 0.5 * h;
            for (int i = 0; i < n; i++)
            {
                xNext[i] = x[i] + hHalf * (k1[i] + k2[i]);
            }
            return xNext;
        }
    }
}
