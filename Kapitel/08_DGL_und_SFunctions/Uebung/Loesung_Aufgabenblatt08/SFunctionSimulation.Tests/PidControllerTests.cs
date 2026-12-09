using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SFunctionSimulation.Models;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Tests
{
    /// <summary>
    /// Aufgabe 1.2: Tests der eigenständigen PidController-Klasse (Conditional Integration).
    /// </summary>
    [TestClass]
    public class PidControllerTests
    {
        private static PidController NewPid(bool antiWindup = true) => new()
        {
            Kp = 15.0, Ki = 25.0, Kd = 1.2, UMin = -24.0, UMax = 24.0, AntiWindupEnabled = antiWindup
        };

        [TestMethod]
        public void TestComputeControlSaturatesOutput()
        {
            var pid = NewPid();
            pid.ComputeControl(e: 10.0, eDot: 0.0, xi: 0.0, out double uSat, out double uRaw);
            Assert.AreEqual(150.0, uRaw, 1e-12);
            Assert.AreEqual(24.0, uSat, 1e-12);

            pid.ComputeControl(e: -10.0, eDot: 0.0, xi: 0.0, out uSat, out uRaw);
            Assert.AreEqual(-150.0, uRaw, 1e-12);
            Assert.AreEqual(-24.0, uSat, 1e-12);

            pid.ComputeControl(e: 0.5, eDot: -1.0, xi: 0.1, out uSat, out uRaw);
            Assert.AreEqual(15.0 * 0.5 + 25.0 * 0.1 - 1.2, uRaw, 1e-12);
            Assert.AreEqual(uRaw, uSat, 1e-12, "Im linearen Bereich gilt u = u_raw");
        }

        [TestMethod]
        public void TestClampingFreezesOnlyWhenSaturatedAndSameSign()
        {
            var pid = NewPid();

            // gesättigt (oben) UND e*u_raw > 0 -> einfrieren
            Assert.AreEqual(0.0, pid.ComputeIntegratorDerivative(e: 2.0, uRaw: 40.0));
            // gesättigt (unten) UND e*u_raw > 0 -> einfrieren
            Assert.AreEqual(0.0, pid.ComputeIntegratorDerivative(e: -2.0, uRaw: -40.0));

            // Reversibilität: gesättigt, aber Fehler zeigt aus der Sättigung heraus -> normal integrieren
            Assert.AreEqual(-2.0, pid.ComputeIntegratorDerivative(e: -2.0, uRaw: 40.0));
            Assert.AreEqual(2.0, pid.ComputeIntegratorDerivative(e: 2.0, uRaw: -40.0));

            // nicht gesättigt -> normal integrieren
            Assert.AreEqual(2.0, pid.ComputeIntegratorDerivative(e: 2.0, uRaw: 10.0));

            // genau an der Grenze ist noch nicht gesättigt
            Assert.AreEqual(2.0, pid.ComputeIntegratorDerivative(e: 2.0, uRaw: 24.0));
        }

        [TestMethod]
        public void TestWithoutAntiWindupAlwaysIntegrates()
        {
            var pid = NewPid(antiWindup: false);
            Assert.AreEqual(2.0, pid.ComputeIntegratorDerivative(e: 2.0, uRaw: 40.0));
            Assert.AreEqual(-2.0, pid.ComputeIntegratorDerivative(e: -2.0, uRaw: -40.0));
        }

        [TestMethod]
        public void TestExplicitLimitsOverrideNominalLimits()
        {
            // Derating: Grenze 12 V statt 24 V -> u_raw = 18 V ist bereits gesättigt
            var pid = NewPid();
            pid.ComputeControl(e: 1.2, eDot: 0.0, xi: 0.0, -12.0, 12.0, out double uSat, out double uRaw);
            Assert.AreEqual(18.0, uRaw, 1e-12);
            Assert.AreEqual(12.0, uSat, 1e-12);
            Assert.AreEqual(0.0, pid.ComputeIntegratorDerivative(1.2, uRaw, -12.0, 12.0));
            Assert.AreEqual(1.2, pid.ComputeIntegratorDerivative(1.2, uRaw), "Mit nominalen 24 V nicht gesättigt");
            Assert.AreEqual(24.0, pid.UMax, "Nominale Grenze darf nicht verändert werden (seiteneffektfrei)");
        }

        /// <summary>
        /// Regressionstest der Extraktion: Das refaktorierte Modell liefert bit-identisch dieselben
        /// Ableitungen wie das ursprünglich inline codierte Regelgesetz der Vorlage.
        /// </summary>
        [TestMethod]
        public void TestRefactoredMotorMatchesOriginalInlineLaw()
        {
            var rng = new Random(42);
            foreach (bool aw in new[] { true, false })
            {
                var motor = new DCMotorWithAntiWindup { AntiWindupEnabled = aw };
                for (int n = 0; n < 2000; n++)
                {
                    double[] x = { rng.NextDouble() * 40 - 20, rng.NextDouble() * 400 - 200, rng.NextDouble() * 40 - 20, rng.NextDouble() * 4 - 2 };
                    double[] u = { rng.NextDouble() * 40 - 20, rng.NextDouble() * 4 - 2 };

                    double[] expected = OriginalDerivatives(motor, x, u, aw);
                    double[] actual = motor.ComputeDerivatives(0.0, x, u);
                    CollectionAssert.AreEqual(expected, actual);
                }
            }
        }

        /// <summary>Wörtliche Kopie des Regelgesetzes aus der Vorlage (vor Aufgabe 1.2).</summary>
        private static double[] OriginalDerivatives(DCMotorWithAntiWindup m, double[] x, double[] u, bool antiWindup)
        {
            double iA = x[0], wMotor = x[1], theta = x[2], xi = x[3];
            double e = u[0] - theta;
            double eDot = -wMotor;
            double uRaw = m.Kp * e + m.Ki * xi + m.Kd * eDot;
            double uA = Math.Clamp(uRaw, m.UMin, m.UMax);
            bool isSaturated = (uRaw > m.UMax) || (uRaw < m.UMin);
            bool sameSign = (e * uRaw) > 0.0;
            double dxi = (antiWindup && isSaturated && sameSign) ? 0.0 : e;
            return new[]
            {
                (uA - m.RA * iA - m.Ke * wMotor) / m.LA,
                (m.Km * iA - m.D * wMotor - u[1]) / m.J,
                wMotor,
                dxi
            };
        }

        /// <summary>
        /// Leitfrage 2 (Reversibilität): Nach Wegfall der Sättigung integriert der Regler sofort weiter.
        /// </summary>
        [TestMethod]
        public void TestIntegratorResumesImmediatelyAfterSaturation()
        {
            var motor = new DCMotorWithAntiWindup { AntiWindupEnabled = true };
            double[] x = new double[4];
            double[] u = { 10.0, 0.0 };
            double h = 0.0005;
            bool sawFrozen = false, sawResumeAfterFrozen = false;
            for (int k = 0; k < 4000; k++)
            {
                double[] d = motor.ComputeDerivatives(k * h, x, u);
                double[] y = motor.ComputeOutputs(k * h, x, u);
                bool saturated = PidController.IsSaturated(y[4], motor.UMin, motor.UMax);
                double e = u[0] - x[2];
                if (saturated && e * y[4] > 0) { Assert.AreEqual(0.0, d[3]); sawFrozen = true; }
                else { Assert.AreEqual(e, d[3], 1e-15); if (sawFrozen && Math.Abs(e) > 1e-3) sawResumeAfterFrozen = true; }
                x = RungeKutta4Solver.Step(motor, k * h, x, u, h);
            }
            Assert.IsTrue(sawFrozen, "Sättigungsphase mit eingefrorenem Integrator erwartet");
            Assert.IsTrue(sawResumeAfterFrozen, "Integrator muss nach der Sättigung wieder integrieren");
        }
    }
}
