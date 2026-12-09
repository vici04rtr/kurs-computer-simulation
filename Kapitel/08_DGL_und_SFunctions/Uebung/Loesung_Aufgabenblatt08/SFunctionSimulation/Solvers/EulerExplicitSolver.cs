using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Solvers
{
    /// <summary>
    /// Explizites Euler-Verfahren (Runge-Kutta 1. Ordnung, RK1).
    /// x_{k+1} = x_k + h * f(t_k, x_k, u_k)
    /// Konvergenzordnung: lokal O(h^2), global O(h^1).
    /// Stabilitätsgebiet: |1 + h*lambda| &lt;= 1  (Kreis mit Radius 1 um -1 in der komplexen h*lambda-Ebene),
    /// für reelle Eigenwerte also h &lt;= 2/|lambda|.
    /// </summary>
    public static class EulerExplicitSolver
    {
        /// <summary>
        /// Führt einen einzelnen expliziten Euler-Schritt von t nach t + h aus.
        /// Der übergebene Zustandsvektor x wird NICHT verändert (seiteneffektfrei).
        /// </summary>
        public static double[] Step(ISFunction system, double t, double[] x, double[] u, double h)
        {
            int n = system.StateDimension;
            double[] k1 = system.ComputeDerivatives(t, x, u);

            double[] xNext = new double[n];
            for (int i = 0; i < n; i++)
            {
                xNext[i] = x[i] + h * k1[i];
            }
            return xNext;
        }
    }
}
