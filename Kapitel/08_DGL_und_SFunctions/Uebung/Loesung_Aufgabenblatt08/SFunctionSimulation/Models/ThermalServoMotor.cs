using System;
using SFunctionSimulation.Core;

namespace SFunctionSimulation.Models
{
    /// <summary>
    /// Track A: Elektro-mechanisch-thermischer DC-Servomotor (5 kontinuierliche Zustände) mit
    /// PID-Lageregelung, Anti-Windup Clamping und thermischem Derating der Stellspannung.
    ///
    /// Zustandsvektor x (Dimension 5):
    ///   x[0] = i_A   Ankerstrom [A]
    ///   x[1] = omega Winkelgeschwindigkeit [rad/s]
    ///   x[2] = theta Drehwinkel [rad]
    ///   x[3] = x_i   I-Anteil des PID-Reglers [rad*s]
    ///   x[4] = T_Cu  Wicklungstemperatur [°C]
    ///
    /// Eingangsvektor u (Dimension 2):
    ///   u[0] = w      Soll-Drehwinkel [rad]
    ///   u[1] = M_load Störlastmoment [N*m]
    ///
    /// Gleichungen:
    ///   R_A(T)    = R_A20 * (1 + alpha_Cu * (T_Cu - 20 °C))
    ///   L_A di/dt = u_A - R_A(T) i_A - k_e omega
    ///   J dω/dt   = k_m i_A - d omega - M_load
    ///   dθ/dt     = omega
    ///   dx_i/dt   = PID-Clamping (mit temperaturabhängiger Grenze u_max(T))
    ///   C_th dT/dt = R_A(T) i_A^2 - (T_Cu - T_Amb) / R_th
    ///
    /// Derating: u_max(T) = 24 V für T ≤ 80 °C, linear fallend auf 12 V bei 120 °C, darüber 12 V.
    /// </summary>
    public class ThermalServoMotor : ISFunction
    {
        // --- Elektromechanische Parameter ---
        public double RA20 { get; set; } = 2.0;        // Ankerwiderstand bei 20 °C [Ohm]
        public double AlphaCu { get; set; } = 0.00393; // Temperaturkoeffizient Kupfer [1/K]
        public double LA { get; set; } = 0.05;         // [H]
        public double Km { get; set; } = 0.1;          // [N*m/A]
        public double Ke { get; set; } = 0.1;          // [V*s/rad]
        public double J { get; set; } = 0.005;         // [kg*m^2]
        public double D { get; set; } = 0.001;         // [N*m*s/rad]

        // --- Thermische Parameter ---
        public double Cth { get; set; } = 1.5;         // Wärmekapazität der Wicklung [J/K]
        public double Rth { get; set; } = 2.0;         // Wärmewiderstand Wicklung -> Umgebung [K/W]
        public double TAmb { get; set; } = 20.0;       // Umgebungstemperatur [°C]

        // --- Derating ---
        public bool DeratingEnabled { get; set; } = true;
        public double TWarn { get; set; } = 80.0;      // Beginn Derating [°C]
        public double TCrit { get; set; } = 120.0;     // Ende Derating [°C]
        public double UMaxNominal { get; set; } = 24.0;  // [V]
        public double UMaxDerated { get; set; } = 12.0;  // [V] bei T >= TCrit

        /// <summary>Gekapselter PID-Regler (Kp, Ki, Kd, Clamping). UMin/UMax werden über das Derating vorgegeben.</summary>
        public PidController Pid { get; } = new PidController();

        public bool AntiWindupEnabled { get => Pid.AntiWindupEnabled; set => Pid.AntiWindupEnabled = value; }

        public int StateDimension => 5;
        public int InputDimension => 2;
        public int OutputDimension => 10;

        /// <summary>Anfangszustand: Motor in Ruhe, Wicklung auf Umgebungstemperatur.</summary>
        public double[] InitialState() => new double[] { 0.0, 0.0, 0.0, 0.0, TAmb };

        /// <summary>Temperaturabhängiger Ankerwiderstand R_A(T_Cu).</summary>
        public double ArmatureResistance(double tCu) => RA20 * (1.0 + AlphaCu * (tCu - 20.0));

        /// <summary>
        /// Maximal zulässige Stellspannung u_max(T_Cu) (lineares Derating zwischen TWarn und TCrit).
        /// </summary>
        public double MaxVoltage(double tCu)
        {
            if (!DeratingEnabled || tCu <= TWarn) return UMaxNominal;
            if (tCu >= TCrit) return UMaxDerated;
            double s = (tCu - TWarn) / (TCrit - TWarn);
            return UMaxNominal + s * (UMaxDerated - UMaxNominal);
        }

        public double[] ComputeDerivatives(double t, double[] x, double[] u)
        {
            double iA = x[0], wMotor = x[1], theta = x[2], xi = x[3], tCu = x[4];
            double wTarget = u[0], mLoad = u[1];

            // Regler mit temperaturabhängiger Sättigungsgrenze
            double uMax = MaxVoltage(tCu);
            double e = wTarget - theta;
            double eDot = -wMotor;
            Pid.ComputeControl(e, eDot, xi, -uMax, uMax, out double uA, out double uRaw);
            double dxi_dt = Pid.ComputeIntegratorDerivative(e, uRaw, -uMax, uMax);

            // Elektrisch (mit R_A(T))
            double rA = ArmatureResistance(tCu);
            double diA_dt = (uA - rA * iA - Ke * wMotor) / LA;

            // Mechanisch
            double dw_dt = (Km * iA - D * wMotor - mLoad) / J;
            double dtheta_dt = wMotor;

            // Thermisch: Kupferverluste minus Kühlleistung
            double pV = rA * iA * iA;
            double pCool = (tCu - TAmb) / Rth;
            double dT_dt = (pV - pCool) / Cth;

            return new double[] { diA_dt, dw_dt, dtheta_dt, dxi_dt, dT_dt };
        }

        /// <summary>
        /// y[0] = theta [rad], y[1] = omega [rad/s], y[2] = i_A [A], y[3] = u_A [V] (gesättigt),
        /// y[4] = u_raw [V], y[5] = x_i, y[6] = T_Cu [°C], y[7] = u_max(T_Cu) [V],
        /// y[8] = R_A(T_Cu) [Ohm], y[9] = P_V [W]
        /// </summary>
        public double[] ComputeOutputs(double t, double[] x, double[] u)
        {
            double iA = x[0], wMotor = x[1], theta = x[2], xi = x[3], tCu = x[4];
            double uMax = MaxVoltage(tCu);
            Pid.ComputeControl(u[0] - theta, -wMotor, xi, -uMax, uMax, out double uA, out double uRaw);
            double rA = ArmatureResistance(tCu);
            return new double[] { theta, wMotor, iA, uA, uRaw, xi, tCu, uMax, rA, rA * iA * iA };
        }

        /// <summary>
        /// Stationäre Wicklungstemperatur bei konstantem Strom (analytisch, Fixpunkt der thermischen DGL):
        /// T_inf = (T_Amb + R_th R_A20 i^2 (1 - 20 alpha)) / (1 - R_th R_A20 alpha i^2)
        /// Gilt nur für R_th R_A20 alpha i^2 &lt; 1 (sonst thermisches Durchgehen).
        /// </summary>
        public double SteadyStateTemperature(double iA)
        {
            double a = Rth * RA20 * AlphaCu * iA * iA;
            return (TAmb + Rth * RA20 * iA * iA * (1.0 - 20.0 * AlphaCu)) / (1.0 - a);
        }
    }
}
