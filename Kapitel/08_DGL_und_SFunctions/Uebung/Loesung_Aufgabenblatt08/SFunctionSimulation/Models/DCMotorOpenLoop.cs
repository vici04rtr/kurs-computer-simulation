using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Models
{
    /// <summary>
    /// Ungeregelter DC-Motor (Stufe 1, 3 Zustände) für Stabilitäts- und Referenzuntersuchungen.
    /// x = [i_A, omega, theta], u = [u_A, M_load].
    /// Eigenwerte der (i_A, omega)-Dynamik: lambda_1 ≈ -38,97 1/s (elektrisch), lambda_2 ≈ -1,23 1/s (mechanisch).
    /// </summary>
    public class DCMotorOpenLoop : ISFunction
    {
        public double RA { get; set; } = 2.0;
        public double LA { get; set; } = 0.05;
        public double Km { get; set; } = 0.1;
        public double Ke { get; set; } = 0.1;
        public double J { get; set; } = 0.005;
        public double D { get; set; } = 0.001;

        public int StateDimension => 3;
        public int InputDimension => 2;
        public int OutputDimension => 3;

        public double[] ComputeDerivatives(double t, double[] x, double[] u)
        {
            double iA = x[0], w = x[1];
            double uA = u[0], mLoad = u[1];
            return new double[]
            {
                (uA - RA * iA - Ke * w) / LA,
                (Km * iA - D * w - mLoad) / J,
                w
            };
        }

        public double[] ComputeOutputs(double t, double[] x, double[] u) => (double[])x.Clone();

        /// <summary>
        /// Eigenwerte der Systemmatrix A = [[-R/L, -Ke/L], [Km/J, -D/J]] (reell für diese Parameter).
        /// </summary>
        public (double Fast, double Slow) Eigenvalues()
        {
            double a11 = -RA / LA, a12 = -Ke / LA, a21 = Km / J, a22 = -D / J;
            double tr = a11 + a22, det = a11 * a22 - a12 * a21;
            double disc = Math.Sqrt(tr * tr / 4.0 - det);
            return (tr / 2.0 - disc, tr / 2.0 + disc);
        }
    }
}
