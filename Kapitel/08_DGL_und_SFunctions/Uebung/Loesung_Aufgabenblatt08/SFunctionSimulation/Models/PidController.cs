using System;

namespace SFunctionSimulation.Models
{
    /// <summary>
    /// Zustandsloser (seiteneffektfreier) PID-Regler mit Stellgrößenbegrenzung und
    /// Anti-Windup durch Clamping (Conditional Integration).
    ///
    /// Der Integratorzustand x_i wird NICHT in dieser Klasse gespeichert, sondern ist ein
    /// kontinuierlicher Zustand des umgebenden S-Function-Blocks. Dadurch kann der Regler
    /// innerhalb der RK-Zwischenstufen beliebig oft aufgerufen werden, ohne den Zustand zu verfälschen.
    ///
    ///   u_raw = Kp*e + Ki*x_i + Kd*de/dt
    ///   u     = clamp(u_raw, u_min, u_max)
    ///   dx_i/dt = 0, falls AntiWindup UND gesättigt UND e*u_raw &gt; 0
    ///           = e, sonst
    /// </summary>
    public sealed class PidController
    {
        public double Kp { get; set; } = 15.0;
        public double Ki { get; set; } = 25.0;
        public double Kd { get; set; } = 1.2;

        /// <summary>Untere Stellgrößengrenze (Nominalwert) [V].</summary>
        public double UMin { get; set; } = -24.0;

        /// <summary>Obere Stellgrößengrenze (Nominalwert) [V].</summary>
        public double UMax { get; set; } = +24.0;

        /// <summary>Clamping (Conditional Integration) aktiv.</summary>
        public bool AntiWindupEnabled { get; set; } = true;

        /// <summary>
        /// Berechnet Roh- und gesättigte Stellgröße mit den nominalen Grenzen UMin/UMax.
        /// </summary>
        public void ComputeControl(double e, double eDot, double xi, out double uSat, out double uRaw)
            => ComputeControl(e, eDot, xi, UMin, UMax, out uSat, out uRaw);

        /// <summary>
        /// Berechnet Roh- und gesättigte Stellgröße mit explizit übergebenen (z. B. temperaturabhängig
        /// reduzierten) Grenzen. Die Eigenschaften UMin/UMax werden dabei nicht verändert.
        /// </summary>
        public void ComputeControl(double e, double eDot, double xi, double uMin, double uMax,
                                   out double uSat, out double uRaw)
        {
            uRaw = Kp * e + Ki * xi + Kd * eDot;
            uSat = Math.Clamp(uRaw, uMin, uMax);
        }

        /// <summary>
        /// Ableitung des Integratorzustands dx_i/dt mit nominalen Grenzen UMin/UMax.
        /// </summary>
        public double ComputeIntegratorDerivative(double e, double uRaw)
            => ComputeIntegratorDerivative(e, uRaw, UMin, UMax);

        /// <summary>
        /// Ableitung des Integratorzustands dx_i/dt mit explizit übergebenen Grenzen.
        /// Clamping: Integration wird NUR angehalten, wenn der Ausgang gesättigt ist UND
        /// e*u_raw &gt; 0 (Fehler treibt tiefer in die Sättigung). Zeigt der Fehler aus der
        /// Sättigung heraus, wird sofort wieder normal integriert.
        /// </summary>
        public double ComputeIntegratorDerivative(double e, double uRaw, double uMin, double uMax)
        {
            if (AntiWindupEnabled && IsSaturated(uRaw, uMin, uMax) && e * uRaw > 0.0)
            {
                return 0.0; // Integrator einfrieren
            }
            return e;
        }

        /// <summary>Liegt die Rohstellgröße außerhalb des zulässigen Bereichs?</summary>
        public static bool IsSaturated(double uRaw, double uMin, double uMax)
            => uRaw > uMax || uRaw < uMin;
    }
}
