using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SFunctionSimulation.Core;
using SFunctionSimulation.Models;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Tests
{
    /// <summary>
    /// Testmodell eines ungedämpften Feder-Masse-Schwingers zur Verifikation der Energieerhaltung mit RK4.
    /// m * x'' + c * x = 0
    /// x_1 = x (Auslenkung), x_2 = v (Geschwindigkeit)
    /// </summary>
    public class UndampedHarmonicOscillator : ISFunction
    {
        public double Mass { get; set; } = 2.0;       // [kg]
        public double Stiffness { get; set; } = 50.0;  // [N/m]

        public int StateDimension => 2;
        public int InputDimension => 0;
        public int OutputDimension => 2;

        public double[] ComputeDerivatives(double t, double[] x, double[] u)
        {
            double pos = x[0];
            double vel = x[1];

            double dpos_dt = vel;
            double dvel_dt = -(Stiffness / Mass) * pos;

            return new double[] { dpos_dt, dvel_dt };
        }

        public double[] ComputeOutputs(double t, double[] x, double[] u)
        {
            return (double[])x.Clone();
        }

        public double TotalEnergy(double[] x)
        {
            double pos = x[0];
            double vel = x[1];
            double eKin = 0.5 * Mass * vel * vel;
            double ePot = 0.5 * Stiffness * pos * pos;
            return eKin + ePot;
        }
    }

    [TestClass]
    public class SFunctionTests
    {
        [TestMethod]
        public void TestHarmonicOscillatorEnergyConservationRK4()
        {
            // Verifiziert, dass RK4 über 1000 Zeitschritte die Gesamtenergie eines Hamiltonschen Systems
            // (ungedämpfter Schwinger) mit extrem hoher Genauigkeit (< 1e-4 relativer Fehler) erhält.
            var oscillator = new UndampedHarmonicOscillator { Mass = 1.0, Stiffness = 100.0 };
            double[] x = new double[] { 1.5, 0.0 }; // Start: 1.5 m ausgelenkt, v = 0 m/s
            double[] u = Array.Empty<double>();

            double initialEnergy = oscillator.TotalEnergy(x);
            Assert.IsTrue(initialEnergy > 0.0);

            double dt = 0.01; // 10 ms
            int steps = 1000;  // 10 Sekunden Simulation

            for (int i = 0; i < steps; i++)
            {
                x = RungeKutta4Solver.Step(oscillator, i * dt, x, u, dt);
            }

            double finalEnergy = oscillator.TotalEnergy(x);
            double relError = Math.Abs(finalEnergy - initialEnergy) / initialEnergy;

            Assert.IsTrue(relError < 1e-4, 
                $"RK4 verletzt Energieerhaltung unzulässig stark: Rel. Fehler = {relError:E3}");
        }

        [TestMethod]
        public void TestDCMotorIdleSpeedStage1Verification()
        {
            // Stufe 1 (Basisaufgabe):
            // U_A = 24 V, R_A = 2 Ohm, L_A = 0.05 H, Km = 0.1, Ke = 0.1, J = 0.005, d = 0.001
            // Analytisch: omega_inf = 200.0 rad/s
            var motor = new DCMotorWithAntiWindup
            {
                // Regler ausschalten für reinen Leerlaufsprung:
                Kp = 0, Ki = 0, Kd = 0,
                AntiWindupEnabled = false
            };

            // Eigene einfache S-Function für den reinen Motor aus Stufe 1:
            double RA = motor.RA, LA = motor.LA, Km = motor.Km, Ke = motor.Ke, J = motor.J, D = motor.D;
            double uA = 24.0;
            double mLoad = 0.0;

            double expectedOmegaInf = DCMotorWithAntiWindup.TheoreticalIdleSpeed(uA, RA, LA, Km, Ke, D);
            Assert.AreEqual(200.0, expectedOmegaInf, 1e-9);

            // Simuliere mit RK4 bis stationärer Zustand erreicht ist (t = 8.0 s, ca. 10 * Tm)
            double dt = 0.001;
            int steps = 8000;
            double[] x = new double[3] { 0.0, 0.0, 0.0 }; // [iA, omega, theta]

            var stage1Model = new MotorStage1Model(RA, LA, Km, Ke, J, D);
            double[] u = new double[] { uA, mLoad };

            for (int i = 0; i < steps; i++)
            {
                x = RungeKutta4Solver.Step(stage1Model, i * dt, x, u, dt);
            }

            double simulatedOmega = x[1];
            double relDiff = Math.Abs(simulatedOmega - expectedOmegaInf) / expectedOmegaInf;

            // Stationäre Drehzahl weicht um weniger als 0.02% ab
            Assert.AreEqual(200.0, simulatedOmega, 0.1, "Stationäre Drehzahl weicht ab!");
            Assert.IsTrue(relDiff < 0.0002, $"Relativer Fehler {relDiff:P4} überschreitet Toleranz!");
        }

        [TestMethod]
        public void TestAntiWindupClampingHaltsIntegrator()
        {
            // Verifiziert, dass Anti-Windup Clamping bei blockiertem Motor (Sättigung uA = UMax)
            // das Anwachsen des I-Anteils stoppt.
            var motorClamped = new DCMotorWithAntiWindup { AntiWindupEnabled = true };
            var motorUnclamped = new DCMotorWithAntiWindup { AntiWindupEnabled = false };

            double[] xClamped = new double[4];
            double[] xUnclamped = new double[4];
            double[] u = new double[2] { 100.0, 100.0 }; // Unerreichbarer Sollwert + extremes Lastmoment => harte Dauersättigung

            double dt = 0.001;
            for (int i = 0; i < 2000; i++)
            {
                xClamped = RungeKutta4Solver.Step(motorClamped, i * dt, xClamped, u, dt);
                xUnclamped = RungeKutta4Solver.Step(motorUnclamped, i * dt, xUnclamped, u, dt);
            }

            // Mit Clamping darf xi nicht unbegrenzt explodieren
            double xiClamped = Math.Abs(xClamped[3]);
            double xiUnclamped = Math.Abs(xUnclamped[3]);

            Assert.IsTrue(xiUnclamped > xiClamped * 5.0, 
                $"Ohne Anti-Windup muss xi drastisch höher liegen: Unclamped={xiUnclamped}, Clamped={xiClamped}");
        }

        // =====================================================================================
        // Aufgabe 1.4 – Eigener Test: Expliziter Euler – Energieaufschaukelung & Stabilitätsgrenze
        // =====================================================================================

        [TestMethod]
        public void TestEulerExplicitInstabilityAndStabilityLimit()
        {
            // --- Teil 1: Ungedämpfter Oszillator (rein imaginäre Eigenwerte ±j*omega0) ---
            // Euler: |1 + j*omega0*h|^2 = 1 + (omega0*h)^2 > 1  => Energie wächst pro Schritt um Faktor 1 + (omega0*h)^2.
            var oscillator = new UndampedHarmonicOscillator { Mass = 1.0, Stiffness = 100.0 }; // omega0 = 10 rad/s
            double[] xEuler = { 1.5, 0.0 };
            double[] xRk4 = { 1.5, 0.0 };
            double[] none = Array.Empty<double>();
            double e0 = oscillator.TotalEnergy(xEuler);
            double hOsc = 0.01;
            for (int i = 0; i < 1000; i++)
            {
                xEuler = EulerExplicitSolver.Step(oscillator, i * hOsc, xEuler, none, hOsc);
                xRk4 = RungeKutta4Solver.Step(oscillator, i * hOsc, xRk4, none, hOsc);
            }
            double growthEuler = oscillator.TotalEnergy(xEuler) / e0;
            double growthRk4 = oscillator.TotalEnergy(xRk4) / e0;
            double growthTheory = Math.Pow(1.0 + 100.0 * hOsc * hOsc, 1000); // (1.01)^1000 ≈ 2,1e4

            Assert.IsTrue(growthEuler > 1000.0, $"Euler muss Energie aufschaukeln, Faktor = {growthEuler:E3}");
            Assert.AreEqual(growthTheory, growthEuler, growthTheory * 1e-9, "Energiewachstum entspricht nicht (1 + w0^2 h^2)^N");
            Assert.AreEqual(1.0, growthRk4, 1e-4, "RK4 muss die Energie erhalten");

            // --- Teil 2: Steifer Servomotor (Leerlauf-Spannungssprung 24 V) ---
            var motor = new DCMotorOpenLoop();
            var (lambdaFast, lambdaSlow) = motor.Eigenvalues();
            Assert.AreEqual(-38.968, lambdaFast, 1e-3);
            Assert.AreEqual(-1.2318, lambdaSlow, 1e-3);
            double hMaxEuler = 2.0 / Math.Abs(lambdaFast); // Dahlquist |1 + h*lambda| <= 1
            Assert.IsTrue(hMaxEuler > 0.050 && hMaxEuler < 0.055, $"h_max,Euler = {hMaxEuler * 1000:F2} ms");

            double[] u = { 24.0, 0.0 };
            const double tEnd = 8.0;

            (bool diverged, double omegaEnd) Simulate(Func<ISFunction, double, double[], double[], double, double[]> step, double h)
            {
                double[] x = new double[3];
                int n = (int)Math.Round(tEnd / h);
                for (int i = 0; i < n; i++)
                {
                    x = step(motor, i * h, x, u, h);
                    if (!double.IsFinite(x[1]) || Math.Abs(x[1]) > 1e6) return (true, x[1]);
                }
                return (false, x[1]);
            }

            // Oberhalb der Grenze (h = 55 ms): Euler divergiert, RK4 (|h*lambda| = 2,14 < 2,785) konvergiert
            var euler55 = Simulate(EulerExplicitSolver.Step, 0.055);
            var rk455 = Simulate(RungeKutta4Solver.Step, 0.055);
            Assert.IsTrue(euler55.diverged, $"Euler muss bei h = 55 ms divergieren (omega = {euler55.omegaEnd:E3})");
            Assert.IsFalse(rk455.diverged, "RK4 darf bei h = 55 ms nicht divergieren");
            Assert.AreEqual(200.0, rk455.omegaEnd, 0.2, "RK4 muss bei h = 55 ms gegen omega_inf = 200 rad/s konvergieren");

            // Knapp unterhalb der Grenze (h = 45 ms): auch Euler bleibt stabil
            var euler45 = Simulate(EulerExplicitSolver.Step, 0.045);
            Assert.IsFalse(euler45.diverged, "Euler muss bei h = 45 ms (< h_max) stabil bleiben");
            Assert.AreEqual(200.0, euler45.omegaEnd, 0.5);

            // Die Euler-Oszillation entsteht exakt durch den Verstärkungsfaktor (1 + h*lambda_el) < -1
            Assert.IsTrue(1.0 + 0.055 * lambdaFast < -1.0);
            Assert.IsTrue(Math.Abs(1.0 + 0.045 * lambdaFast) < 1.0);
        }

        private class MotorStage1Model : ISFunction
        {
            private readonly double _ra, _la, _km, _ke, _j, _d;
            public MotorStage1Model(double ra, double la, double km, double ke, double j, double d)
            {
                _ra = ra; _la = la; _km = km; _ke = ke; _j = j; _d = d;
            }

            public int StateDimension => 3;
            public int InputDimension => 2;
            public int OutputDimension => 3;

            public double[] ComputeDerivatives(double t, double[] x, double[] u)
            {
                double iA = x[0], w = x[1];
                double uA = u[0], mLoad = u[1];

                double diA_dt = (uA - _ra * iA - _ke * w) / _la;
                double dw_dt = (_km * iA - _d * w - mLoad) / _j;
                double dtheta_dt = w;

                return new double[] { diA_dt, dw_dt, dtheta_dt };
            }

            public double[] ComputeOutputs(double t, double[] x, double[] u) => (double[])x.Clone();
        }
    }
}
