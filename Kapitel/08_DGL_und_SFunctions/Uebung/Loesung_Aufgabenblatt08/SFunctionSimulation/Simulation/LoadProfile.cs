using System;
using System.Collections.Generic;
using System.Linq;

namespace SFunctionSimulation.Simulation
{
    /// <summary>
    /// Stückweise konstantes Lastmomentprofil M_Last(t) aus beliebig vielen Stufen [t_start, t_end).
    /// Die Umschaltzeitpunkte werden mit einer kleinen Toleranz ausgewertet, damit Gitterpunkte
    /// t = k*h trotz Rundungsfehlern exakt auf der richtigen Seite der Stufe liegen.
    /// </summary>
    public sealed class LoadProfile
    {
        private const double Eps = 1e-9;

        public sealed record Stage(double TStart, double TEnd, double Torque);

        public IReadOnlyList<Stage> Stages { get; }

        public LoadProfile(params Stage[] stages)
        {
            Stages = stages.ToList();
        }

        public double TorqueAt(double t)
        {
            double m = 0.0;
            foreach (var s in Stages)
            {
                if (t >= s.TStart - Eps && t < s.TEnd - Eps) m += s.Torque;
            }
            return m;
        }

        /// <summary>Stufe 1 (Vorlage): ein Lastsprung zwischen 1,5 s und 2,3 s.</summary>
        public static LoadProfile Stage1(double torque) => new(new Stage(1.5, 2.3, torque));

        /// <summary>
        /// Track A: Mehrstufen-Lastprofil einer CNC-Vorschubachse (Sollwinkel 5 rad, Fahrt 0..0,5 s ohne Last):
        ///   0,5..1,5 s: 0,40 Nm  (Schruppen, Stufe 1)
        ///   1,5..3,0 s: 0,55 Nm  (Vollschnitt, Stufe 2 -> Wicklung &gt; 80 °C, Derating)
        ///   3,0..4,0 s: 0,10 Nm  (Schlichten -> Abkühlen, Derating wird zurückgenommen)
        /// </summary>
        public static LoadProfile TrackAMultiStage(double scale = 1.0) => new(
            new Stage(0.5, 1.5, 0.40 * scale),
            new Stage(1.5, 3.0, 0.55 * scale),
            new Stage(3.0, double.PositiveInfinity, 0.10 * scale));

        /// <summary>Standard-Sollwinkel für das Track-A-Szenario [rad].</summary>
        public const double TrackATargetAngle = 5.0;

        /// <summary>Konstante Dauerlast ab t = 0.</summary>
        public static LoadProfile Constant(double torque) => new(new Stage(0.0, double.PositiveInfinity, torque));
    }
}
