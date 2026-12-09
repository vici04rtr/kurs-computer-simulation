using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Models
{
    /// <summary>
    /// Modell eines fremderregten DC-Servomotors mit elektromechanischer Kopplung und PID-Lageregelung
    /// inklusive umschaltbarem Anti-Windup Clamping (Conditional Integration).
    /// Das Regelgesetz ist in die eigenständige Klasse <see cref="PidController"/> ausgelagert (Aufgabe 1.2).
    ///
    /// Zustandsvektor x (Dimension 4):
    ///   x[0] = i_A   (Ankerstrom in A)
    ///   x[1] = omega (Winkelgeschwindigkeit in rad/s)
    ///   x[2] = theta (Drehwinkel in rad)
    ///   x[3] = x_i   (I-Anteil des PID-Reglers, Einheit rad*s)
    ///
    /// Eingangsvektor u (Dimension 2):
    ///   u[0] = w      (Soll-Drehwinkel in rad)
    ///   u[1] = M_load (Störlastmoment in N*m)
    /// </summary>
    public class DCMotorWithAntiWindup : ISFunction
    {
        // Physikalische Motorparameter
        public double RA { get; set; } = 2.0;       // Ankerwiderstand [Ohm]
        public double LA { get; set; } = 0.05;      // Ankerinduktivitaet [H]
        public double Km { get; set; } = 0.1;       // Drehmomentkonstante [N*m/A]
        public double Ke { get; set; } = 0.1;       // Induktionskonstante [V*s/rad] (= N*m/A im SI-System)
        public double J { get; set; } = 0.005;      // Massentraegheitsmoment [kg*m^2]
        public double D { get; set; } = 0.001;      // Viskose Reibung [N*m*s/rad]

        /// <summary>Gekapselter PID-Regler mit Sättigung und Clamping.</summary>
        public PidController Pid { get; } = new PidController();

        // Weiterleitende Eigenschaften (Abwärtskompatibilität zur Vorlage und den Unit-Tests)
        public double Kp { get => Pid.Kp; set => Pid.Kp = value; }
        public double Ki { get => Pid.Ki; set => Pid.Ki = value; }
        public double Kd { get => Pid.Kd; set => Pid.Kd = value; }
        public double UMin { get => Pid.UMin; set => Pid.UMin = value; }
        public double UMax { get => Pid.UMax; set => Pid.UMax = value; }
        public bool AntiWindupEnabled { get => Pid.AntiWindupEnabled; set => Pid.AntiWindupEnabled = value; }

        public int StateDimension => 4;
        public int InputDimension => 2;
        public int OutputDimension => 6;

        /// <summary>
        /// Berechnet die Zeitableitungen dx/dt für den Integrator (seiteneffektfrei).
        /// </summary>
        public double[] ComputeDerivatives(double t, double[] x, double[] u)
        {
            double iA = x[0];
            double wMotor = x[1];
            double theta = x[2];
            double xi = x[3];

            double wTarget = u[0];
            double mLoad = u[1];

            // 1. Regelfehler und Ableitung (Sollwert stückweise konstant => de/dt = -omega)
            double e = wTarget - theta;
            double eDot = -wMotor;

            // 2./3. PID-Regelgesetz mit Sättigung
            Pid.ComputeControl(e, eDot, xi, out double uA, out double uRaw);

            // 4. Anti-Windup Clamping (Conditional Integration)
            double dxi_dt = Pid.ComputeIntegratorDerivative(e, uRaw);

            // 5. Physikalische DGLs
            // Elektrisch: LA * d(iA)/dt = uA - RA * iA - Ke * omega
            double diA_dt = (uA - RA * iA - Ke * wMotor) / LA;

            // Mechanisch: J * d(omega)/dt = Km * iA - D * omega - M_load
            double dw_dt = (Km * iA - D * wMotor - mLoad) / J;

            // Kinematik: d(theta)/dt = omega
            double dtheta_dt = wMotor;

            return new double[] { diA_dt, dw_dt, dtheta_dt, dxi_dt };
        }

        /// <summary>
        /// Berechnet die Systemausgänge für Telemetrie und Visualisierung:
        /// y[0] = theta (rad)
        /// y[1] = omega (rad/s)
        /// y[2] = iA (A)
        /// y[3] = uA (V, gesättigt)
        /// y[4] = uRaw (V, ungesättigt)
        /// y[5] = xi (Integrator)
        /// </summary>
        public double[] ComputeOutputs(double t, double[] x, double[] u)
        {
            double iA = x[0];
            double wMotor = x[1];
            double theta = x[2];
            double xi = x[3];

            double e = u[0] - theta;
            Pid.ComputeControl(e, -wMotor, xi, out double uA, out double uRaw);

            return new double[] { theta, wMotor, iA, uA, uRaw, xi };
        }

        /// <summary>
        /// Stationärer Endwert der Leerlaufdrehzahl bei konstantem Motorspannungssprung (ohne Regler):
        /// omega_inf = (Km * uA) / (RA * D + Km * Ke)
        /// </summary>
        public static double TheoreticalIdleSpeed(double uA, double RA, double LA, double Km, double Ke, double D)
        {
            return (Km * uA) / (RA * D + Km * Ke);
        }
    }
}
