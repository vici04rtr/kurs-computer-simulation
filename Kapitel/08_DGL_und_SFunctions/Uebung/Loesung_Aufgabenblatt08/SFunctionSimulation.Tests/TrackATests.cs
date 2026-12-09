using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SFunctionSimulation.Models;
using SFunctionSimulation.Simulation;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Tests
{
    /// <summary>
    /// Track A: Verfahrensvergleich (Euler/Heun/RK4) und elektro-thermisches 5-Zustands-Modell.
    /// </summary>
    [TestClass]
    public class TrackATests
    {
        public TestContext TestContext { get; set; } = null!;

        // ------------------------------------------------------------- A.1 / A.4: Verfahren

        [TestMethod]
        public void TestHeunSolverSingleStepMatchesFormula()
        {
            // dx/dt = -2x  (lineare Testgleichung): Heun liefert R(z) = 1 + z + z^2/2 exakt
            var sys = new LinearScalar(-2.0);
            double h = 0.1, z = -0.2;
            double[] x1 = HeunSolver.Step(sys, 0.0, new[] { 1.0 }, Array.Empty<double>(), h);
            Assert.AreEqual(1 + z + z * z / 2, x1[0], 1e-15);

            double[] xE = EulerExplicitSolver.Step(sys, 0.0, new[] { 1.0 }, Array.Empty<double>(), h);
            Assert.AreEqual(1 + z, xE[0], 1e-15);

            double[] xR = RungeKutta4Solver.Step(sys, 0.0, new[] { 1.0 }, Array.Empty<double>(), h);
            Assert.AreEqual(1 + z + z * z / 2 + z * z * z / 6 + z * z * z * z / 24, xR[0], 1e-15);
        }

        [TestMethod]
        public void TestSolversHaveNoSideEffectsOnInputState()
        {
            var motor = new ThermalServoMotor();
            double[] x = { 1.0, 2.0, 3.0, 0.1, 50.0 };
            double[] copy = (double[])x.Clone();
            double[] u = { 5.0, 0.2 };
            foreach (var m in Enum.GetValues<SolverMethod>())
            {
                double[] next = OdeSolver.Step(m, motor, 0.0, x, u, 0.001);
                CollectionAssert.AreEqual(copy, x, $"{m} hat den Eingangszustand verändert");
                Assert.AreNotSame(x, next);
            }
        }

        /// <summary>
        /// A.4: Experimentelle Konvergenzordnung p ∈ {1, 2, 4} bei h ∈ {0,5; 2; 10} ms gegen RK4-Referenz
        /// (h_ref = 0,05 ms) im glatten Szenario (keine Sättigung, kein Derating).
        /// </summary>
        [TestMethod]
        public void TestExperimentalConvergenceOrders()
        {
            double[] hs = { 0.0005, 0.002, 0.010 };
            var rows = SolverBenchmark.Run(
                (m, h) => Scenarios.RunThermal(0.5, new LoadProfile(), true, true, m, h),
                Enum.GetValues<SolverMethod>(), hs);
            TestContext.WriteLine(SolverBenchmark.FormatTable(rows));

            foreach (var m in Enum.GetValues<SolverMethod>())
            {
                var r = rows.Where(x => x.Method == m).ToArray();
                double pTheory = OdeSolver.Order(m);
                // Gesamtordnung über den Bereich 0,5 ms -> 10 ms
                double pGlobal = Math.Log(r[2].MaxAngleError / r[0].MaxAngleError) / Math.Log(hs[2] / hs[0]);
                Assert.AreEqual(pTheory, pGlobal, 0.2, $"{m}: p_exp = {pGlobal:F2}");
                Assert.IsTrue(r.All(x => !x.Diverged));
            }

            // Genauigkeitsrangfolge bei gleicher Schrittweite: RK4 < Heun < Euler
            foreach (double h in hs)
            {
                double eE = rows.Single(x => x.Method == SolverMethod.EulerRK1 && x.StepSize == h).MaxAngleError;
                double eH = rows.Single(x => x.Method == SolverMethod.HeunRK2 && x.StepSize == h).MaxAngleError;
                double eR = rows.Single(x => x.Method == SolverMethod.RungeKuttaRK4 && x.StepSize == h).MaxAngleError;
                Assert.IsTrue(eR < eH && eH < eE, $"h = {h}: {eE:E2} / {eH:E2} / {eR:E2}");
            }
        }

        // ------------------------------------------------------------- A.2: Thermisches Modell

        [TestMethod]
        public void TestArmatureResistanceAndDeratingCurve()
        {
            var m = new ThermalServoMotor();
            Assert.AreEqual(2.0, m.ArmatureResistance(20.0), 1e-12);
            Assert.AreEqual(2.0 * (1 + 0.00393 * 100.0), m.ArmatureResistance(120.0), 1e-12);

            Assert.AreEqual(24.0, m.MaxVoltage(20.0), 1e-12);
            Assert.AreEqual(24.0, m.MaxVoltage(80.0), 1e-12);
            Assert.AreEqual(18.0, m.MaxVoltage(100.0), 1e-12);
            Assert.AreEqual(12.0, m.MaxVoltage(120.0), 1e-12);
            Assert.AreEqual(12.0, m.MaxVoltage(200.0), 1e-12);

            m.DeratingEnabled = false;
            Assert.AreEqual(24.0, m.MaxVoltage(200.0), 1e-12);
        }

        /// <summary>
        /// Thermische Validierung gegen die analytische Lösung: Ohne Strom kühlt die Wicklung exponentiell
        /// mit tau = R_th * C_th = 3 s ab: T(t) = T_Amb + (T0 - T_Amb) * exp(-t / tau).
        /// </summary>
        [TestMethod]
        public void TestThermalCoolingMatchesAnalyticSolution()
        {
            var m = new ThermalServoMotor();
            m.Pid.Kp = 0; m.Pid.Ki = 0; m.Pid.Kd = 0;   // u_A = 0 -> i_A = 0
            var r = SimulationRunner.Run(m, new double[] { 0, 0, 0, 0, 100.0 },
                                         t => new[] { 0.0, 0.0 }, SolverMethod.RungeKuttaRK4, 0.001, 4.0);
            double tau = m.Rth * m.Cth;
            for (int k = 0; k < r.Count; k += 500)
            {
                double analytic = 20.0 + 80.0 * Math.Exp(-r.Time[k] / tau);
                Assert.AreEqual(analytic, r.Output(6)[k], 1e-9, $"t = {r.Time[k]}");
            }
        }

        [TestMethod]
        public void TestSteadyStateTemperatureFormula()
        {
            // Fixpunkt der thermischen DGL für konstanten Strom: dT/dt = 0
            var m = new ThermalServoMotor();
            foreach (double i in new[] { 0.0, 2.0, 4.0, 6.0 })
            {
                double tInf = m.SteadyStateTemperature(i);
                double pV = m.ArmatureResistance(tInf) * i * i;
                double pCool = (tInf - m.TAmb) / m.Rth;
                Assert.AreEqual(pV, pCool, 1e-9, $"i = {i} A");
            }
        }

        // ------------------------------------------------------------- A.3/A.4: Derating unter Dauerlast

        /// <summary>
        /// A.4: Unter Dauerlast steigt T_Cu über 80 °C, das Derating senkt u_max, die Stellspannung bleibt
        /// zu jedem Zeitpunkt innerhalb ±u_max(T_Cu), und das Clamping begrenzt den Integrator.
        /// </summary>
        [TestMethod]
        public void TestThermalDeratingUnderContinuousLoad()
        {
            var load = LoadProfile.Constant(0.5); // Dauerlast 0,5 Nm (i_A ≈ 5 A)
            var aw = Scenarios.RunThermal(5.0, load, antiWindup: true, derating: true, SolverMethod.RungeKuttaRK4, 0.0005);
            var noAw = Scenarios.RunThermal(5.0, load, antiWindup: false, derating: true, SolverMethod.RungeKuttaRK4, 0.0005);
            var noDer = Scenarios.RunThermal(5.0, load, antiWindup: true, derating: false, SolverMethod.RungeKuttaRK4, 0.0005);

            double[] tCu = aw.Output(6), uA = aw.Output(3), uRaw = aw.Output(4), uMax = aw.Output(7);
            var motor = new ThermalServoMotor();

            // 1) Erwärmung über T_warn
            Assert.IsTrue(tCu.Max() > 80.0, $"T_Cu,max = {tCu.Max():F1} °C");
            Assert.AreEqual(20.0, tCu[0], 1e-12);

            // 2) Derating aktiv: u_max sinkt deutlich unter 24 V
            Assert.IsTrue(uMax.Min() < 20.0, $"min u_max = {uMax.Min():F2} V");

            // 3) |u_A(t)| <= u_max(T_Cu(t)) für alle Zeitpunkte und u_max passt zur Derating-Kennlinie
            int saturatedDerated = 0;
            for (int k = 0; k < aw.Count; k++)
            {
                Assert.IsTrue(Math.Abs(uA[k]) <= uMax[k] + 1e-12, $"t = {aw.Time[k]}: |u_A| = {Math.Abs(uA[k])} > {uMax[k]}");
                Assert.AreEqual(motor.MaxVoltage(tCu[k]), uMax[k], 1e-12);

                // 4) Clamping reagiert auf die REDUZIERTE Grenze: dort ist dx_i/dt = 0
                if (uMax[k] < 24.0 && Math.Abs(uRaw[k]) > uMax[k] && (aw.Inputs[k][0] - aw.States[k][2]) * uRaw[k] > 0)
                {
                    double[] d = motor.ComputeDerivatives(aw.Time[k], aw.States[k], aw.Inputs[k]);
                    Assert.AreEqual(0.0, d[3]);
                    saturatedDerated++;
                }
            }
            Assert.IsTrue(saturatedDerated > 0, "Es muss Phasen geben, in denen an der reduzierten Grenze gesättigt wird");

            // 5) Integratorbegrenzung: mit Clamping deutlich kleiner als ohne
            double xiAw = aw.Output(5).Select(Math.Abs).Max();
            double xiNoAw = noAw.Output(5).Select(Math.Abs).Max();
            Assert.IsTrue(xiNoAw > 3.0 * xiAw, $"x_i: MIT {xiAw:F3}, OHNE {xiNoAw:F3}");

            // 6) Derating senkt die Spitzentemperatur gegenüber dem ungeschützten Motor
            Assert.IsTrue(noDer.Output(6).Max() > tCu.Max(), "Derating muss die Spitzentemperatur senken");

            TestContext.WriteLine($"T_max = {tCu.Max():F1} °C (ohne Derating {noDer.Output(6).Max():F1} °C), " +
                                  $"min u_max = {uMax.Min():F2} V, x_i MIT = {xiAw:F3}, OHNE = {xiNoAw:F3}");
        }

        /// <summary>
        /// Integratorbegrenzung bei Dauersättigung an der gederateten Grenze (unerreichbarer Sollwert):
        /// mit Clamping bleibt x_i beschränkt, ohne Clamping wächst x_i linear mit e*t.
        /// </summary>
        [TestMethod]
        public void TestIntegratorBoundedUnderPermanentDeratedSaturation()
        {
            var load = LoadProfile.Constant(0.3);
            var aw = Scenarios.RunThermal(1000.0, load, true, true, SolverMethod.RungeKuttaRK4, 0.001);
            var noAw = Scenarios.RunThermal(1000.0, load, false, true, SolverMethod.RungeKuttaRK4, 0.001);

            Assert.IsTrue(aw.Output(7).Min() < 24.0, "Derating muss eingreifen");
            double xiAw = Math.Abs(aw.Output(5)[^1]);
            double xiNoAw = Math.Abs(noAw.Output(5)[^1]);
            Assert.IsTrue(xiAw < 1e-9, $"x_i mit Clamping = {xiAw}");
            Assert.IsTrue(xiNoAw > 1000.0, $"x_i ohne Clamping = {xiNoAw}");
        }

        [TestMethod]
        public void TestThermalModelMatchesStage1ModelAtConstantTemperature()
        {
            // Bei T_Cu = 20 °C sind die ersten 4 Ableitungen identisch zum 4-Zustands-Modell der Stufe 1
            var thermal = new ThermalServoMotor();
            var stage1 = new DCMotorWithAntiWindup();
            var rng = new Random(7);
            for (int n = 0; n < 500; n++)
            {
                double[] x4 = { rng.NextDouble() * 20 - 10, rng.NextDouble() * 200 - 100, rng.NextDouble() * 20 - 10, rng.NextDouble() - 0.5 };
                double[] x5 = { x4[0], x4[1], x4[2], x4[3], 20.0 };
                double[] u = { rng.NextDouble() * 20 - 10, rng.NextDouble() - 0.5 };
                double[] d4 = stage1.ComputeDerivatives(0, x4, u);
                double[] d5 = thermal.ComputeDerivatives(0, x5, u);
                for (int i = 0; i < 4; i++) Assert.AreEqual(d4[i], d5[i], 1e-9 * (1 + Math.Abs(d4[i])));
            }
        }

        /// <summary>Euler-Stabilitätsgrenze verschiebt sich mit der Temperatur: R_A(T) steigt -> |lambda_el| steigt.</summary>
        [TestMethod]
        public void TestEulerStabilityLimitShrinksWithTemperature()
        {
            var hot = new DCMotorOpenLoop { RA = new ThermalServoMotor().ArmatureResistance(120.0) };
            var cold = new DCMotorOpenLoop();
            double hMaxCold = 2.0 / Math.Abs(cold.Eigenvalues().Fast);
            double hMaxHot = 2.0 / Math.Abs(hot.Eigenvalues().Fast);
            Assert.IsTrue(hMaxHot < hMaxCold);
            Assert.IsTrue(hMaxHot < 0.040, $"h_max(120 °C) = {hMaxHot * 1000:F1} ms");
        }

        private sealed class LinearScalar : SFunctionSimulation.Core.ISFunction
        {
            private readonly double _a;
            public LinearScalar(double a) => _a = a;
            public int StateDimension => 1;
            public int InputDimension => 0;
            public int OutputDimension => 1;
            public double[] ComputeDerivatives(double t, double[] x, double[] u) => new[] { _a * x[0] };
            public double[] ComputeOutputs(double t, double[] x, double[] u) => (double[])x.Clone();
        }
    }
}
