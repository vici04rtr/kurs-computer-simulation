using System;

namespace DiscreteEventSimulation.Models
{
    /// <summary>
    /// Analytische Referenzwerte für M/M/c/(c+K)-Systeme (Erlang-Geburts-Todes-Prozess).
    /// K bezeichnet – wie im Aufgabenblatt – die reine WARTEPUFFER-Kapazität,
    /// die maximale Anzahl im System ist daher N = c + K.
    ///
    ///   p_n = p_0 · a^n / n!                     für n &lt;= c
    ///   p_n = p_0 · a^c / c! · rho^(n - c)       für c &lt; n &lt;= N,   a = lambda / mu,  rho = a / c
    ///
    /// P_Block = p_N (PASTA: Poisson-Ankünfte sehen den Zeitmittelwert),  lambda_eff = lambda (1 - p_N).
    /// </summary>
    public static class MmcKAnalytics
    {
        public static (double PBlock, double LambdaEff, double Lq, double L, double Wq, double W) Compute(
            double lambda, double mu, int servers, int bufferCapacity)
        {
            if (lambda <= 0 || mu <= 0 || servers <= 0 || bufferCapacity < 0)
                throw new ArgumentOutOfRangeException(nameof(lambda), "Ungültige Parameter für M/M/c/K.");

            int n = servers + bufferCapacity;
            double a = lambda / mu;
            double[] p = new double[n + 1];

            // Unnormierte Gewichte rekursiv (numerisch stabil, kein Fakultäten-Overflow)
            p[0] = 1.0;
            for (int k = 1; k <= n; k++)
            {
                p[k] = p[k - 1] * a / Math.Min(k, servers);
            }

            double sum = 0.0;
            for (int k = 0; k <= n; k++) sum += p[k];
            for (int k = 0; k <= n; k++) p[k] /= sum;

            double l = 0.0, lq = 0.0;
            for (int k = 0; k <= n; k++)
            {
                l += k * p[k];
                if (k > servers) lq += (k - servers) * p[k];
            }

            double pBlock = p[n];
            double lambdaEff = lambda * (1.0 - pBlock);
            return (pBlock, lambdaEff, lq, l, lq / lambdaEff, l / lambdaEff);
        }

        /// <summary>
        /// Erlang-C-Wartewahrscheinlichkeit C(c, a) für M/M/c mit unbegrenztem Puffer (rho &lt; 1).
        /// </summary>
        public static double ErlangC(int servers, double a)
        {
            double rho = a / servers;
            if (rho >= 1.0) return 1.0;

            double term = 1.0, sum = 1.0; // k = 0
            for (int k = 1; k < servers; k++)
            {
                term *= a / k;
                sum += term;
            }
            double last = term * a / servers / (1.0 - rho); // a^c / c! / (1 - rho)
            return last / (sum + last);
        }

        /// <summary>
        /// Näherung (Cobham-Formel, K = ∞) für die mittlere Wartezeit der Prioritätsklassen in einem
        /// M/M/c-System mit NICHT-präemptiver Priorität und identischer Bedienrate mu:
        ///   W_q,k = [C(c, a) / (c·mu)] / ((1 - sigma_{k-1}) (1 - sigma_k)),   sigma_k = Σ_{i&lt;=k} lambda_i / (c·mu)
        /// Für K = 25 ist dies nur eine obere Referenz, weil Blocking lange Wartezeiten abschneidet.
        /// </summary>
        public static (double WqHigh, double WqLow) PriorityWaitApprox(double lambdaHigh, double lambdaLow, double mu, int servers)
        {
            double cmu = servers * mu;
            double a = (lambdaHigh + lambdaLow) / mu;
            if (a / servers >= 1.0) return (double.PositiveInfinity, double.PositiveInfinity);

            double w0 = ErlangC(servers, a) / cmu;
            double s1 = lambdaHigh / cmu;
            double s2 = (lambdaHigh + lambdaLow) / cmu;
            return (w0 / (1.0 - s1), w0 / ((1.0 - s1) * (1.0 - s2)));
        }
    }
}
