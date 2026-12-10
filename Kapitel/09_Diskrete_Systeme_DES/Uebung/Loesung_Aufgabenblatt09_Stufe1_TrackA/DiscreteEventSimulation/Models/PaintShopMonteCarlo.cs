using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DiscreteEventSimulation.Models
{
    /// <summary>
    /// 95%-Konfidenzintervall nach CLT: CI = x̄ ± 1.96 · s / sqrt(R).
    /// </summary>
    public readonly record struct ConfidenceInterval(double Mean, double StdDev, double StandardError, int N)
    {
        public double HalfWidth => 1.96 * StandardError;
        public double Lower => Mean - HalfWidth;
        public double Upper => Mean + HalfWidth;

        public static ConfidenceInterval From(IReadOnlyList<double> values)
        {
            int n = values.Count;
            if (n == 0) return new ConfidenceInterval(0, 0, 0, 0);
            double mean = values.Average();
            double ss = 0.0;
            foreach (double v in values) ss += (v - mean) * (v - mean);
            double s = n > 1 ? Math.Sqrt(ss / (n - 1)) : 0.0;   // Stichproben-Standardabweichung
            return new ConfidenceInterval(mean, s, s / Math.Sqrt(n), n);
        }

        public override string ToString() => $"{Mean:F4} ± {HalfWidth:F4}  [{Lower:F4}, {Upper:F4}]";
    }

    public sealed record PaintShopMonteCarloResult(
        int Replications,
        double DurationPerRun,
        PaintShopResult[] Runs,
        ConfidenceInterval W,
        ConfidenceInterval WExpress,
        ConfidenceInterval WStandard,
        ConfidenceInterval WqExpress,
        ConfidenceInterval WqStandard,
        ConfidenceInterval L,
        ConfidenceInterval PBlock,
        ConfidenceInterval LittleError,
        double ElapsedMilliseconds);

    /// <summary>
    /// Arbeitspaket A.4: R unabhängige Replikationen parallel über TPL Parallel.For.
    /// Seed je Replikation: 42 + r · 104729 (Prime-Stride, deterministisch und reproduzierbar).
    /// </summary>
    public static class PaintShopMonteCarlo
    {
        public const int BaseSeed = 42;
        public const int PrimeStride = 104729;

        public static PaintShopMonteCarloResult Run(PaintShopSystem system, int replications = 100, double durationPerRun = 5000.0, bool collectSamples = true)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var runs = new PaintShopResult[replications];

            // Jede Replikation schreibt ausschließlich in ihren eigenen Array-Slot -> keine Locks nötig.
            // Jede Replikation erzeugt eigene Random-Instanzen -> thread-sicher.
            Parallel.For(0, replications, r =>
            {
                int seed = BaseSeed + r * PrimeStride;
                runs[r] = system.Simulate(durationPerRun, seed, collectSamples);
            });

            sw.Stop();

            ConfidenceInterval Ci(Func<PaintShopResult, double> selector) => ConfidenceInterval.From(runs.Select(selector).ToArray());

            return new PaintShopMonteCarloResult(
                replications,
                durationPerRun,
                runs,
                W: Ci(r => r.Total.MeanW),
                WExpress: Ci(r => r.Express.MeanW),
                WStandard: Ci(r => r.Standard.MeanW),
                WqExpress: Ci(r => r.Express.MeanWq),
                WqStandard: Ci(r => r.Standard.MeanWq),
                L: Ci(r => r.Total.MeanL),
                PBlock: Ci(r => r.Total.PBlock),
                LittleError: Ci(r => r.Total.LittleErrorL),
                ElapsedMilliseconds: sw.Elapsed.TotalMilliseconds);
        }
    }
}
