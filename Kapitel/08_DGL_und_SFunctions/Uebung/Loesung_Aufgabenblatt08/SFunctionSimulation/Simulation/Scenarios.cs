using System;
using SFunctionSimulation.Models;
using SFunctionSimulation.Solvers;

namespace SFunctionSimulation.Simulation
{
    /// <summary>
    /// Vordefinierte Simulationsszenarien, die sowohl von der WPF-Oberfläche als auch von den
    /// Unit-Tests verwendet werden (eine einzige Quelle der Wahrheit).
    /// </summary>
    public static class Scenarios
    {
        public const double TEnd = 4.0;

        /// <summary>Stufe 1: 4-Zustands-Servomotor, Sollwinkel w, Lastsprung 1,5..2,3 s.</summary>
        public static SimulationResult RunStage1(double wTarget, double loadTorque, bool antiWindup,
                                                 SolverMethod method, double h, double tEnd = TEnd)
        {
            var motor = new DCMotorWithAntiWindup { AntiWindupEnabled = antiWindup };
            var profile = LoadProfile.Stage1(loadTorque);
            return SimulationRunner.Run(motor, new double[4],
                t => new[] { wTarget, profile.TorqueAt(t) }, method, h, tEnd);
        }

        /// <summary>Track A: 5-Zustands-Servomotor mit Thermik und Derating.</summary>
        public static SimulationResult RunThermal(double wTarget, LoadProfile profile, bool antiWindup,
                                                  bool derating, SolverMethod method, double h,
                                                  double tEnd = TEnd)
        {
            var motor = new ThermalServoMotor { AntiWindupEnabled = antiWindup, DeratingEnabled = derating };
            return SimulationRunner.Run(motor, motor.InitialState(),
                t => new[] { wTarget, profile.TorqueAt(t) }, method, h, tEnd);
        }
    }
}
