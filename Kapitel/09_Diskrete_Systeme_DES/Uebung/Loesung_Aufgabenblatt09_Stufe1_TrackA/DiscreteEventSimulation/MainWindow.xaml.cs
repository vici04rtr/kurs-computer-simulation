using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DiscreteEventSimulation.Models;
using DiscreteEventSimulation.Plotting;
using ScottPlot;

namespace DiscreteEventSimulation
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            FitToWorkArea();
            Loaded += (_, _) =>
            {
                RunSingleSimulation();
                RunMonteCarloSimulation();
                RunTrackASingle();
                RunTrackAMonteCarlo();
            };
        }

        // ====================================================================
        // Fensterdarstellung: an Bildschirm anpassen & dunkle Titelleiste
        // ====================================================================

        /// <summary>
        /// Begrenzt die Startgröße auf den verfügbaren Arbeitsbereich (Bildschirm ohne Taskleiste,
        /// in geräteunabhängigen Pixeln, d. h. Windows-Skalierung 125 %/150 % ist berücksichtigt).
        /// Zusammen mit WindowStartupLocation="CenterScreen" ist das Fenster beim Start immer vollständig sichtbar.
        /// </summary>
        private void FitToWorkArea()
        {
            Rect workArea = SystemParameters.WorkArea;
            const double margin = 24.0;

            double maxWidth = Math.Max(400.0, workArea.Width - margin);
            double maxHeight = Math.Max(300.0, workArea.Height - margin);

            MinWidth = Math.Min(MinWidth, maxWidth);
            MinHeight = Math.Min(MinHeight, maxHeight);
            Width = Math.Min(Width, maxWidth);
            Height = Math.Min(Height, maxHeight);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        /// <summary>
        /// Dunkle Windows-Titelleiste (Windows 10 ab 20H1 / Windows 11). Auf älteren Systemen wird der Aufruf ignoriert.
        /// </summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int enabled = 1;
                const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
                const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
                if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref enabled, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref enabled, sizeof(int));
                }
            }
            catch (Exception)
            {
                // Rein kosmetisch – bei fehlender dwmapi-Unterstützung bleibt die Standard-Titelleiste.
            }
        }

        private void BtnRunSingle_Click(object sender, RoutedEventArgs e)
        {
            RunSingleSimulation();
        }

        private void BtnRunMonteCarlo_Click(object sender, RoutedEventArgs e)
        {
            RunMonteCarloSimulation();
        }

        private (double lambda, double mu, int servers, int capacity, double tMax, double? logNormalStd) ReadParameters()
        {
            double lambda = ParseDouble(TxtLambda.Text, 4.0);
            double mu = ParseDouble(TxtMu.Text, 5.0);
            int servers = Math.Max(1, (int)ParseDouble(TxtServers.Text, 1));
            int rawCap = (int)ParseDouble(TxtCapacity.Text, 0);
            int capacity = rawCap <= 0 ? int.MaxValue : rawCap;
            double tMax = Math.Max(100.0, ParseDouble(TxtTMax.Text, 20000.0));

            double? logNormalStd = null;
            if (ChkUseLogNormal.IsChecked == true)
            {
                logNormalStd = Math.Max(1e-4, ParseDouble(TxtLogNormalStd.Text, 0.40));
            }

            return (lambda, mu, servers, capacity, tMax, logNormalStd);
        }

        private void RunSingleSimulation()
        {
            var (lambda, mu, servers, capacity, tMax, logNormalStd) = ReadParameters();

            var qs = new QueueSystem(lambda, mu, servers, capacity, logNormalStd);
            var res = qs.Simulate(tMax, seed: 42);

            double pBlock = res.TotalArrivals > 0 ? (double)res.BlockedCustomers / res.TotalArrivals : 0.0;

            // Vergleich: Little's Gesetz mit lambda_eff vs. naivem Brutto-lambda (Stufe 1 - Aufgabe 1.1)
            double naivePredictedL = lambda * res.MeanSystemTimeW;
            double naiveErrorL = res.MeanSystemCustomersL > 0
                ? Math.Abs(res.MeanSystemCustomersL - naivePredictedL) / res.MeanSystemCustomersL
                : 0.0;

            // Analytische Referenzwerte (Stufe 1):
            //  - M/M/1 (K = ∞)          -> Erlang-Formeln
            //  - M/M/1/(1+K)            -> Aufgabe 1.1 (Puffer K, Systemkapazität 1 + K)
            //  - M/G/1 Log-Normal       -> Aufgabe 1.2 (Pollaczek-Khinchine)
            string anaText = "n/a (c > 1)";
            if (servers == 1 && logNormalStd.HasValue && capacity == int.MaxValue && lambda < mu)
            {
                var (pkLq, pkWq, pkW, pkL) = QueueSystem.ComputeAnalyticalMG1(lambda, 1.0 / mu, logNormalStd.Value);
                anaText = $"M/G/1 (P-K): L_q={pkLq:F2}, L={pkL:F2}, W_q={pkWq:F2}m, W={pkW:F2}m";
            }
            else if (servers == 1 && !logNormalStd.HasValue && capacity == int.MaxValue && lambda < mu)
            {
                var (_, anaLq, anaL, anaWq, anaW) = QueueSystem.ComputeAnalyticalMM1(lambda, mu);
                anaText = $"M/M/1: L_q={anaLq:F2}, L={anaL:F2}, W_q={anaWq:F2}m, W={anaW:F2}m";
            }
            else if (servers == 1 && !logNormalStd.HasValue && capacity != int.MaxValue)
            {
                var k = QueueSystem.ComputeAnalyticalMM1K(lambda, mu, capacity);
                anaText = $"M/M/1/{capacity + 1}: P_Block={k.PBlock * 100.0:F2} %, L_q={k.Lq:F2}, L={k.L:F2}, W={k.W:F3}m";
            }
            else if (servers == 1 && logNormalStd.HasValue)
            {
                anaText = "n/a (M/G/1 mit K < ∞)";
            }

            double lambdaEffFromPBlock = lambda * (1.0 - pBlock);

            TxtKpiSummary.Text =
                $"Ankünfte gesamt:   {res.TotalArrivals,10:N0}\n" +
                $"Bediente Einheiten:{res.TotalDepartures,10:N0}\n" +
                $"Abgewiesen (Block):{res.BlockedCustomers,10:N0} ({pBlock * 100.0:F2} %)\n" +
                $"Auslastung ρ:      {res.UtilizationRho * 100.0,9:F1} %\n" +
                $"--------------------------------------\n" +
                $"Analytisch: {anaText}\n" +
                $"Mittlere Queue L_q:{res.MeanQueueLengthLq,10:F3}\n" +
                $"Mittlerer Best. L: {res.MeanSystemCustomersL,10:F3}\n" +
                $"Wartezeit W_q:     {res.MeanWaitTimeWq,10:F3} min\n" +
                $"Verweilzeit W:     {res.MeanSystemTimeW,10:F3} min\n" +
                $"λ_eff = N_served/T:{res.EffectiveArrivalRate,10:F3} /min\n" +
                $"λ·(1 − P_Block):   {lambdaEffFromPBlock,10:F3} /min\n" +
                $"--------------------------------------\n" +
                $"Little's Gesetz (mit λ_eff):\n" +
                $"  L_sim = {res.MeanSystemCustomersL:F3} vs. λ_eff·W = {res.EffectiveArrivalRate * res.MeanSystemTimeW:F3}\n" +
                $"  Rel. Fehler (λ_eff): {res.LittlesLawRelErrorSystem * 100.0:F3} %\n" +
                $"  L_sim = {res.MeanSystemCustomersL:F3} vs. λ·W (naiv)  = {naivePredictedL:F3}\n" +
                $"  Rel. Fehler (naiv λ):{naiveErrorL * 100.0:F3} %  (≈ P_Block)";

            RenderSystemTimeHistogram(res);
        }

        private void RenderSystemTimeHistogram(QueueSimulationResult res)
        {
            PlotHistogram.Plot.Clear();
            PlotTheme.ApplyDark(PlotHistogram.Plot);

            var times = res.SystemTimes;
            if (times != null && times.Count > 10)
            {
                int binCount = 40;
                double maxVal = Math.Max(0.1, times.Max() * 0.98);
                double binWidth = maxVal / binCount;

                double[] xs = new double[binCount];
                double[] counts = new double[binCount];

                foreach (double v in times)
                {
                    int bin = (int)(v / binWidth);
                    if (bin >= 0 && bin < binCount)
                    {
                        counts[bin]++;
                    }
                }

                for (int i = 0; i < binCount; i++)
                {
                    xs[i] = (i + 0.5) * binWidth;
                }

                var bars = PlotHistogram.Plot.Add.Bars(xs, counts);
                foreach (var bar in bars.Bars)
                {
                    bar.Size = binWidth * 0.85;
                    bar.FillColor = PlotTheme.Blue;
                    bar.LineWidth = 0;
                }

                var vLine = PlotHistogram.Plot.Add.VerticalLine(res.MeanSystemTimeW);
                vLine.Color = PlotTheme.Peach;
                vLine.LineWidth = 2;
                vLine.LegendText = $"Mittelwert W = {res.MeanSystemTimeW:F3} min";
            }

            PlotHistogram.Plot.Title("Histogramm der Durchlaufzeiten W = t_out - t_in (Einzellauf)");
            PlotHistogram.Plot.XLabel("Verweilzeit im System W [min]");
            PlotHistogram.Plot.YLabel("Häufigkeit (Kunden)");
            PlotHistogram.Plot.ShowLegend();
            PlotHistogram.Plot.Axes.AutoScale();
            PlotHistogram.Refresh();
        }

        private void RunMonteCarloSimulation()
        {
            var (lambda, mu, servers, capacity, _, logNormalStd) = ReadParameters();
            double tMaxReplication = 10_000.0;

            // [Stufe 1 - Aufgabe 1.3] GELÖST:
            // R = 100 unabhängige Replikationen, parallelisiert mit TPL Parallel.For.
            // Thread-Sicherheit: jede Replikation erzeugt ihr EIGENES QueueSystem inkl. eigener
            // System.Random-Instanzen (deterministischer Prime-Stride-Seed 42 + r · 104729) und
            // schreibt nur in ihren eigenen Array-Slot [r] -> keine Locks, keine Race Conditions,
            // reproduzierbare Ergebnisse unabhängig von der Thread-Reihenfolge.
            int replications = 100;
            double[] meanWPerRun = new double[replications];
            double[] meanLqPerRun = new double[replications];

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            Parallel.For(0, replications, r =>
            {
                int seed = 42 + r * 104729;
                var qs = new QueueSystem(lambda, mu, servers, capacity, logNormalStd);
                var runRes = qs.Simulate(tMaxReplication, seed);
                meanWPerRun[r] = runRes.MeanSystemTimeW;
                meanLqPerRun[r] = runRes.MeanQueueLengthLq;
            });
            stopwatch.Stop();

            // Mittelwert, Stichprobenstandardabweichung s_W und 95%-Konfidenzintervall berechnen
            double sampleMeanW = meanWPerRun.Average();
            double sampleMeanLq = meanLqPerRun.Average();

            double sumSqDiff = 0.0;
            for (int r = 0; r < replications; r++)
            {
                double diff = meanWPerRun[r] - sampleMeanW;
                sumSqDiff += diff * diff;
            }

            double stdDevW = replications > 1 ? Math.Sqrt(sumSqDiff / (replications - 1)) : 0.0;
            double standardErrorW = replications > 0 ? stdDevW / Math.Sqrt(replications) : 0.0;
            double ciHalfWidth = 1.96 * standardErrorW;

            TxtMonteCarloSummary.Text =
                $"Replikationen R:   {replications,10}\n" +
                $"Dauer je Lauf:     {tMaxReplication,10:N0} min\n" +
                $"Mittelwert L_q:    {sampleMeanLq,10:F4}\n" +
                $"Mittelwert W:      {sampleMeanW,10:F4} min\n" +
                $"Std.-Abweichung s: {stdDevW,10:F4} min\n" +
                $"Standardfehler SE: {standardErrorW,10:F4} min\n" +
                $"95%-CI für E[W]:   [{sampleMeanW - ciHalfWidth:F4}, {sampleMeanW + ciHalfWidth:F4}] min\n" +
                $"                   (± {ciHalfWidth:F4} min)\n" +
                $"Rechenzeit:        {stopwatch.Elapsed.TotalMilliseconds,10:F0} ms (Parallel.For)";

            PlotMonteCarlo.Plot.Clear();
            PlotTheme.ApplyDark(PlotMonteCarlo.Plot);
            double[] runIndices = Enumerable.Range(1, replications).Select(i => (double)i).ToArray();

            var scatter = PlotMonteCarlo.Plot.Add.Scatter(runIndices, meanWPerRun);
            scatter.Color = PlotTheme.Green;
            scatter.LegendText = "Replikations-Mittelwert W_r";

            var meanLine = PlotMonteCarlo.Plot.Add.HorizontalLine(sampleMeanW);
            meanLine.Color = PlotTheme.Yellow;
            meanLine.LineWidth = 2;
            meanLine.LegendText = $"Gesamtmittel W = {sampleMeanW:F4} min";

            var ciUpper = PlotMonteCarlo.Plot.Add.HorizontalLine(sampleMeanW + ciHalfWidth);
            ciUpper.Color = PlotTheme.Red;
            ciUpper.LinePattern = LinePattern.Dashed;
            ciUpper.LegendText = "95%-Konfidenzintervall (±1.96·SE)";

            var ciLower = PlotMonteCarlo.Plot.Add.HorizontalLine(sampleMeanW - ciHalfWidth);
            ciLower.Color = PlotTheme.Red;
            ciLower.LinePattern = LinePattern.Dashed;

            // Theoretischer Referenzwert (nur M/M/1 mit K = ∞): W = 1 / (mu - lambda)
            if (servers == 1 && capacity == int.MaxValue && !logNormalStd.HasValue && lambda < mu)
            {
                var theory = PlotMonteCarlo.Plot.Add.HorizontalLine(1.0 / (mu - lambda));
                theory.Color = PlotTheme.Gray;
                theory.LinePattern = LinePattern.Dotted;
                theory.LegendText = $"Theorie M/M/1: W = {1.0 / (mu - lambda):F3} min";
            }

            PlotMonteCarlo.Plot.Title($"Monte-Carlo Replikationen (R = {replications}) & 95%-Konfidenzintervall");
            PlotMonteCarlo.Plot.XLabel("Replikation Nr. r");
            PlotMonteCarlo.Plot.YLabel("Mittlere Verweilzeit W_r [min]");
            PlotMonteCarlo.Plot.ShowLegend();
            PlotMonteCarlo.Plot.Axes.AutoScale();
            PlotMonteCarlo.Refresh();
        }

        // ====================================================================
        // STUFE 2 – TRACK A: Automobil-Lackierstraße (M/M/3/25, Non-preemptive Priority)
        // ====================================================================

        private void BtnTrackASingle_Click(object sender, RoutedEventArgs e) => RunTrackASingle();

        private void BtnTrackAMonteCarlo_Click(object sender, RoutedEventArgs e) => RunTrackAMonteCarlo();

        private PaintShopSystem ReadTrackAParameters()
        {
            double lambda = Math.Max(1e-6, ParseDouble(TxtA_Lambda.Text, 4.0));
            double mu = Math.Max(1e-6, ParseDouble(TxtA_Mu.Text, 1.5));
            int cabins = Math.Max(1, (int)ParseDouble(TxtA_Cabins.Text, 3));
            int buffer = Math.Max(0, (int)ParseDouble(TxtA_Buffer.Text, 25));
            double express = Math.Clamp(ParseDouble(TxtA_ExpressShare.Text, 0.20), 0.0, 1.0);
            return new PaintShopSystem(lambda, mu, cabins, buffer, express);
        }

        private void RunTrackASingle()
        {
            var system = ReadTrackAParameters();
            double tMax = Math.Max(100.0, ParseDouble(TxtA_TMax.Text, 50_000.0));

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = system.Simulate(tMax, seed: 42);
            sw.Stop();

            var ana = MmcKAnalytics.Compute(system.ArrivalRate, system.ServiceRate, system.Cabins, system.BufferCapacity);
            var (cobE, cobS) = MmcKAnalytics.PriorityWaitApprox(
                system.ArrivalRate * system.ExpressShare, system.ArrivalRate * (1.0 - system.ExpressShare),
                system.ServiceRate, system.Cabins);

            var t = res.Total;
            var ex = res.Express;
            var st = res.Standard;

            TxtTrackAKpi.Text =
                $"M/M/{system.Cabins}/{system.BufferCapacity} (N = c+K = {system.Cabins + system.BufferCapacity}), ρ = {system.Rho:F3}\n" +
                $"T_max = {tMax:N0} h, {res.ProcessedEvents:N0} Events in {sw.Elapsed.TotalMilliseconds:F0} ms\n" +
                $"--------------------------------------------\n" +
                $"                 Gesamt   Express  Standard\n" +
                $"N_total      {t.Arrivals,10:N0}{ex.Arrivals,10:N0}{st.Arrivals,10:N0}\n" +
                $"N_rejected   {t.Blocked,10:N0}{ex.Blocked,10:N0}{st.Blocked,10:N0}\n" +
                $"N_served     {t.Served,10:N0}{ex.Served,10:N0}{st.Served,10:N0}\n" +
                $"P_Block [%]  {t.PBlock * 100,10:F3}{ex.PBlock * 100,10:F3}{st.PBlock * 100,10:F3}\n" +
                $"λ_eff [1/h]  {t.LambdaEff,10:F4}{ex.LambdaEff,10:F4}{st.LambdaEff,10:F4}\n" +
                $"W   [h]      {t.MeanW,10:F4}{ex.MeanW,10:F4}{st.MeanW,10:F4}\n" +
                $"W_q [h]      {t.MeanWq,10:F4}{ex.MeanWq,10:F4}{st.MeanWq,10:F4}\n" +
                $"max W_q [h]  {t.MaxWq,10:F3}{ex.MaxWq,10:F3}{st.MaxWq,10:F3}\n" +
                $"L  (∫L dt/T) {t.MeanL,10:F4}{ex.MeanL,10:F4}{st.MeanL,10:F4}\n" +
                $"L_q(∫Lq/T)   {t.MeanLq,10:F4}{ex.MeanLq,10:F4}{st.MeanLq,10:F4}\n" +
                $"--------------------------------------------\n" +
                $"Little's Gesetz L = λ_eff · W:\n" +
                $"  L = {t.MeanL:F4}  vs.  λ_eff·W = {t.LambdaEff * t.MeanW:F4}\n" +
                $"  Rel. Fehler (λ_eff): {t.LittleErrorL * 100:F4} %  {(t.LittleErrorL < 0.01 ? "✔ < 1 %" : "✘ ≥ 1 %")}\n" +
                $"  L_q-Fehler (λ_eff):  {t.LittleErrorLq * 100:F4} %\n" +
                $"  je Klasse: Express {ex.LittleErrorL * 100:F4} %, Standard {st.LittleErrorL * 100:F4} %\n" +
                $"  λ·(1−P_Block) = {res.LambdaEffFromPBlock:F4} /h  (≈ N_served/T)\n" +
                $"  NAIV λ·W = {system.ArrivalRate * t.MeanW:F4} -> Fehler {res.NaiveLittleErrorL * 100:F3} %\n" +
                $"--------------------------------------------\n" +
                $"Analytisch M/M/{system.Cabins}/{system.Cabins + system.BufferCapacity} (ohne Klassen):\n" +
                $"  P_Block={ana.PBlock * 100:F3} %, L={ana.L:F4}, L_q={ana.Lq:F4}\n" +
                $"  W={ana.W:F4} h, W_q={ana.Wq:F4} h\n" +
                $"Cobham-Näherung (K=∞): W_q,E={cobE:F3} h, W_q,S={cobS:F3} h\n" +
                $"Kabinenauslastung (gemessen): {res.CabinUtilization * 100:F2} %\n" +
                $"Max. Pufferbelegung: {res.MaxBufferOccupancy}, Express-Überholungen: {res.OvertakeCount:N0}";

            PaintShopCharts.SystemTimeHistogram(PlotTrackAHistogram.Plot,
                res.SystemTimesExpress ?? Array.Empty<double>(),
                res.SystemTimesStandard ?? Array.Empty<double>(),
                $"Einzellauf T = {tMax:N0} h");
            PlotTrackAHistogram.Refresh();
        }

        private void RunTrackAMonteCarlo()
        {
            var system = ReadTrackAParameters();
            int replications = Math.Max(2, (int)ParseDouble(TxtA_Replications.Text, 100));
            double tRep = Math.Max(100.0, ParseDouble(TxtA_TRep.Text, 5000.0));

            // A.4: 100 Replikationen via Parallel.For (Seed 42 + r · 104729), siehe PaintShopMonteCarlo.Run
            var mc = PaintShopMonteCarlo.Run(system, replications, tRep);

            string Row(string name, ConfidenceInterval ci, string unit) =>
                $"{name,-12}{ci.Mean,9:F4} ±{ci.HalfWidth,7:F4}  [{ci.Lower:F4}; {ci.Upper:F4}] {unit}\n";

            TxtTrackAMonteCarlo.Text =
                $"R = {mc.Replications} × {mc.DurationPerRun:N0} h, Rechenzeit {mc.ElapsedMilliseconds:F0} ms\n" +
                $"CI = x̄ ± 1.96 · s/√R\n" +
                $"--------------------------------------------\n" +
                Row("W gesamt", mc.W, "h") +
                Row("W Express", mc.WExpress, "h") +
                Row("W Standard", mc.WStandard, "h") +
                Row("W_q Express", mc.WqExpress, "h") +
                Row("W_q Standard", mc.WqStandard, "h") +
                Row("L gesamt", mc.L, "") +
                $"P_Block     {mc.PBlock.Mean * 100,9:F3} ±{mc.PBlock.HalfWidth * 100,7:F3}  %\n" +
                $"Little-Fehler{mc.LittleError.Mean * 100,8:F4} ±{mc.LittleError.HalfWidth * 100,7:F4}  %\n" +
                $"s_W = {mc.W.StdDev:F4} h, SE = {mc.W.StandardError:F4} h";

            // Histogramm: alle Verweilzeiten der R Replikationen gepoolt
            var express = mc.Runs.SelectMany(r => r.SystemTimesExpress ?? Array.Empty<double>()).ToArray();
            var standard = mc.Runs.SelectMany(r => r.SystemTimesStandard ?? Array.Empty<double>()).ToArray();
            PaintShopCharts.SystemTimeHistogram(PlotTrackAHistogram.Plot, express, standard,
                $"{mc.Replications} Replikationen à {mc.DurationPerRun:N0} h gepoolt");
            PlotTrackAHistogram.Refresh();

            PaintShopCharts.MonteCarloReplications(PlotTrackAMonteCarlo.Plot, mc);
            PlotTrackAMonteCarlo.Refresh();
        }

        private static double ParseDouble(string text, double fallback)
        {
            if (double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                return val;
            }
            return fallback;
        }
    }
}
