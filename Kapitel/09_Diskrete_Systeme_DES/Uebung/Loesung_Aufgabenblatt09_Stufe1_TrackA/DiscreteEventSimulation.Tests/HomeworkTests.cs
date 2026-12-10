using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DiscreteEventSimulation.Models;
using DiscreteEventSimulation.Random;

namespace DiscreteEventSimulation.Tests
{
    /// <summary>Tests zu Stufe 1 (Aufgaben 1.1 – 1.3).</summary>
    [TestClass]
    public class Stage1Tests
    {
        [TestMethod]
        public void Task11_BufferCapacityK10_MatchesAnalyticalMM1K_AndLittleUsesLambdaEff()
        {
            double lambda = 4.0, mu = 5.0;
            int k = 10;
            var res = new QueueSystem(lambda, mu, 1, k).Simulate(50_000, seed: 42);
            var ana = QueueSystem.ComputeAnalyticalMM1K(lambda, mu, k);

            double pBlock = (double)res.BlockedCustomers / res.TotalArrivals;
            Assert.AreEqual(ana.PBlock, pBlock, 0.003, "P_Block weicht von M/M/1/11 ab");
            Assert.IsTrue(res.LittlesLawRelErrorSystem < 0.005, $"Little mit λ_eff: {res.LittlesLawRelErrorSystem:P3}");

            double naiveError = Math.Abs(res.MeanSystemCustomersL - lambda * res.MeanSystemTimeW) / res.MeanSystemCustomersL;
            Assert.IsTrue(naiveError > 0.5 * pBlock, "Naives λ muss um ~P_Block abweichen");
        }

        [TestMethod]
        public void Task11_Overload_Lambda6_LittleWithLambdaEffHolds_NaiveFails()
        {
            var res = new QueueSystem(6.0, 5.0, 1, 10).Simulate(50_000, seed: 7);
            double naiveError = Math.Abs(res.MeanSystemCustomersL - 6.0 * res.MeanSystemTimeW) / res.MeanSystemCustomersL;

            Assert.IsTrue(res.LittlesLawRelErrorSystem < 0.005);
            Assert.IsTrue(naiveError > 0.15, $"Naiver Fehler nur {naiveError:P2}");
        }

        [TestMethod]
        public void Task12_LogNormalBoxMuller_HasRequestedMeanAndStdDev_AndIsPositive()
        {
            var ln = new LogNormalDistribution(0.20, 0.40, seed: 123);
            int n = 2_000_000;
            double[] x = new double[n];
            for (int i = 0; i < n; i++) x[i] = ln.Sample();

            double mean = x.Average();
            double std = Math.Sqrt(x.Select(v => (v - mean) * (v - mean)).Sum() / (n - 1));

            Assert.IsTrue(x.All(v => v > 0.0), "Bedienzeiten müssen strikt positiv sein");
            Assert.AreEqual(0.20, mean, 0.002);
            Assert.AreEqual(0.40, std, 0.02);
        }

        [TestMethod]
        public void Task12_PollaczekKhinchine_Reference()
        {
            Assert.AreEqual(3.20, QueueSystem.ComputeAnalyticalMG1(4.0, 0.2, 0.2).Lq, 1e-9); // exponentiell
            Assert.AreEqual(1.60, QueueSystem.ComputeAnalyticalMG1(4.0, 0.2, 0.0).Lq, 1e-9); // deterministisch
            Assert.AreEqual(8.00, QueueSystem.ComputeAnalyticalMG1(4.0, 0.2, 0.4).Lq, 1e-9); // Log-Normal σ = 0.40
        }
    }

    /// <summary>Tests zu Stufe 2 – Track A (Lackierstraße M/M/3/25 mit Priorität).</summary>
    [TestClass]
    public class TrackATests
    {
        private static readonly PaintShopSystem PaintShop = new(4.0, 1.5, 3, 25, 0.20);

        [TestMethod]
        public void A3_LittlesLaw_HoldsBelowOnePercent_WithLambdaEff()
        {
            var res = PaintShop.Simulate(50_000, seed: 42);

            Assert.IsTrue(res.Total.LittleErrorL < 0.01, $"L-Fehler {res.Total.LittleErrorL:P4}");
            Assert.IsTrue(res.Total.LittleErrorLq < 0.01, $"L_q-Fehler {res.Total.LittleErrorLq:P4}");
            Assert.IsTrue(res.Express.LittleErrorL < 0.01);
            Assert.IsTrue(res.Standard.LittleErrorL < 0.01);
            Assert.AreEqual(res.Total.Arrivals, res.Total.Blocked + res.Total.Served, 28, "Bilanz: N_total = N_rejected + N_served + Restbestand");
        }

        [TestMethod]
        public void A3_MatchesAnalyticalMMcK()
        {
            var res = PaintShop.Simulate(50_000, seed: 42);
            var ana = MmcKAnalytics.Compute(4.0, 1.5, 3, 25);

            Assert.AreEqual(ana.PBlock, res.Total.PBlock, 0.0015);
            Assert.AreEqual(ana.L, res.Total.MeanL, 0.05 * ana.L);
            Assert.AreEqual(ana.W, res.Total.MeanW, 0.05 * ana.W);
            Assert.AreEqual(4.0 / 4.5, res.CabinUtilization, 0.01);
        }

        [TestMethod]
        public void A2_ExpressOvertakesStandard_NonPreemptive()
        {
            var res = PaintShop.Simulate(50_000, seed: 42);

            Assert.IsTrue(res.Express.MeanWq < 0.25 * res.Standard.MeanWq, "Express muss deutlich kürzer warten");
            Assert.IsTrue(res.OvertakeCount > 0, "Express-Karosserien müssen Standard-Karosserien überholen");
            // Non-preemptive: Express wartet trotzdem auf das Ende einer laufenden Lackierung -> W_q,Express > 0
            Assert.IsTrue(res.Express.MeanWq > 0.0);
            // Cobham-Näherung für die (vom Blocking kaum betroffene) Express-Klasse
            var (cobE, _) = MmcKAnalytics.PriorityWaitApprox(0.8, 3.2, 1.5, 3);
            Assert.AreEqual(cobE, res.Express.MeanWq, 0.10 * cobE);
        }

        [TestMethod]
        public void A3_BufferNeverExceedsK()
        {
            var res = PaintShop.Simulate(50_000, seed: 42);
            Assert.IsTrue(res.MaxBufferOccupancy <= 25);
            Assert.IsTrue(res.Total.Blocked > 0);
        }

        [TestMethod]
        public void A4_ParallelMonteCarlo_IsReproducible_AndCiCoversAnalyticalValue()
        {
            var mc1 = PaintShopMonteCarlo.Run(PaintShop, 100, 5000, collectSamples: false);
            var mc2 = PaintShopMonteCarlo.Run(PaintShop, 100, 5000, collectSamples: false);

            Assert.AreEqual(mc1.W.Mean, mc2.W.Mean, 0.0, "Parallel.For mit festen Seeds muss deterministisch sein");
            Assert.AreEqual(100, mc1.Runs.Length);

            var ana = MmcKAnalytics.Compute(4.0, 1.5, 3, 25);
            Assert.IsTrue(ana.W >= mc1.W.Lower && ana.W <= mc1.W.Upper, $"CI {mc1.W} überdeckt W_ana = {ana.W:F4} nicht");
        }
    }
}
