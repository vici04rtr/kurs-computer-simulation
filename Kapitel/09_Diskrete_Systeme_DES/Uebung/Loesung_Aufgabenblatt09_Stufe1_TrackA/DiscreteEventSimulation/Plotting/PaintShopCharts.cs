using System;
using System.Collections.Generic;
using System.Linq;
using DiscreteEventSimulation.Models;
using ScottPlot;

namespace DiscreteEventSimulation.Plotting
{
    /// <summary>
    /// ScottPlot-5-Diagramme für Stufe 2 – Track A (Lackierstraße).
    /// Die Methoden arbeiten direkt auf einem <see cref="Plot"/>-Objekt, damit sie sowohl im
    /// WPF-Control (WpfPlot.Plot) als auch für PNG-Exporte (Bericht) verwendet werden können.
    /// </summary>
    public static class PaintShopCharts
    {
        public static readonly Color ExpressColor = PlotTheme.Red;
        public static readonly Color StandardColor = PlotTheme.Blue;
        public static readonly Color TotalColor = PlotTheme.Green;

        /// <summary>
        /// Histogramm der Verweilzeiten W = t_out - t_in getrennt nach Express und Standard.
        /// Y-Achse: relative Häufigkeit je Klasse in %, damit die 20%-Express-Klasse vergleichbar bleibt.
        /// </summary>
        public static void SystemTimeHistogram(Plot plot, IReadOnlyList<double> express, IReadOnlyList<double> standard, string source, int binCount = 50)
        {
            plot.Clear();
            PlotTheme.ApplyDark(plot);

            if (express.Count + standard.Count < 10)
            {
                plot.Title("Keine Daten");
                return;
            }

            // Obere Grenze = 99.5%-Quantil, damit der lange rechte Ausläufer die Darstellung nicht staucht
            var all = express.Concat(standard).OrderBy(v => v).ToArray();
            double xMax = Math.Max(0.1, all[(int)(0.995 * (all.Length - 1))]);
            double binWidth = xMax / binCount;

            AddHistogramBars(plot, express, binWidth, binCount, ExpressColor, $"Express (Prio 0), n = {express.Count:N0}", offsetFraction: -0.22);
            AddHistogramBars(plot, standard, binWidth, binCount, StandardColor, $"Standard (Prio 1), n = {standard.Count:N0}", offsetFraction: +0.22);

            if (express.Count > 0)
            {
                var vE = plot.Add.VerticalLine(express.Average());
                vE.Color = ExpressColor;
                vE.LineWidth = 2;
                vE.LinePattern = LinePattern.Dashed;
                vE.LegendText = $"Mittel W Express = {express.Average():F3} h";
            }
            if (standard.Count > 0)
            {
                var vS = plot.Add.VerticalLine(standard.Average());
                vS.Color = StandardColor;
                vS.LineWidth = 2;
                vS.LinePattern = LinePattern.Dashed;
                vS.LegendText = $"Mittel W Standard = {standard.Average():F3} h";
            }

            plot.Title($"Verteilung der Verweilzeiten W = t_out − t_in ({source})");
            plot.XLabel("Verweilzeit W [h]");
            plot.YLabel("Relative Häufigkeit je Klasse [%]");
            plot.ShowLegend(Alignment.UpperRight);
            plot.Axes.AutoScale();
            plot.Axes.SetLimitsX(0, xMax);
            plot.Axes.SetLimitsY(0, plot.Axes.GetLimits().Top);
        }

        private static void AddHistogramBars(Plot plot, IReadOnlyList<double> values, double binWidth, int binCount, Color color, string label, double offsetFraction)
        {
            if (values.Count == 0) return;

            double[] counts = new double[binCount];
            foreach (double v in values)
            {
                int bin = (int)(v / binWidth);
                if (bin >= 0 && bin < binCount) counts[bin]++;
            }

            double[] xs = new double[binCount];
            double[] pct = new double[binCount];
            for (int i = 0; i < binCount; i++)
            {
                xs[i] = (i + 0.5 + offsetFraction) * binWidth;
                pct[i] = 100.0 * counts[i] / values.Count;
            }

            var bars = plot.Add.Bars(xs, pct);
            foreach (var bar in bars.Bars)
            {
                bar.Size = binWidth * 0.42;
                bar.FillColor = color.WithAlpha(0.9);
                bar.LineWidth = 0;
            }
            bars.LegendText = label;
        }

        /// <summary>
        /// Replikations-Mittelwerte W_r (Gesamt / Express / Standard) mit Gesamtmittel und 95%-Konfidenzband.
        /// </summary>
        public static void MonteCarloReplications(Plot plot, PaintShopMonteCarloResult mc)
        {
            plot.Clear();
            PlotTheme.ApplyDark(plot);
            double[] idx = Enumerable.Range(1, mc.Replications).Select(i => (double)i).ToArray();

            AddSeries(plot, idx, mc.Runs.Select(r => r.Standard.MeanW).ToArray(), mc.WStandard, StandardColor, "Standard");
            AddSeries(plot, idx, mc.Runs.Select(r => r.Total.MeanW).ToArray(), mc.W, TotalColor, "Gesamt");
            AddSeries(plot, idx, mc.Runs.Select(r => r.Express.MeanW).ToArray(), mc.WExpress, ExpressColor, "Express");

            plot.Title($"Monte-Carlo: R = {mc.Replications} parallele Replikationen à {mc.DurationPerRun:N0} h (Parallel.For) – 95%-CI");
            plot.XLabel("Replikation r");
            plot.YLabel("Mittlere Verweilzeit W_r [h]");
            plot.ShowLegend(Alignment.LowerRight);
            plot.Axes.AutoScale();
            var lim = plot.Axes.GetLimits();
            plot.Axes.SetLimitsY(0, lim.Top * 1.05);
        }

        private static void AddSeries(Plot plot, double[] xs, double[] ys, ConfidenceInterval ci, Color color, string name)
        {
            var sc = plot.Add.Scatter(xs, ys);
            sc.Color = color.WithAlpha(0.55);
            sc.LineWidth = 0;
            sc.MarkerSize = 5;
            sc.LegendText = $"W_r {name}";

            var mean = plot.Add.HorizontalLine(ci.Mean);
            mean.Color = color;
            mean.LineWidth = 2;
            mean.LegendText = $"{name}: {ci.Mean:F3} ± {ci.HalfWidth:F3} h";

            foreach (double y in new[] { ci.Lower, ci.Upper })
            {
                var l = plot.Add.HorizontalLine(y);
                l.Color = color;
                l.LineWidth = 1;
                l.LinePattern = LinePattern.Dashed;
            }
        }
    }
}
