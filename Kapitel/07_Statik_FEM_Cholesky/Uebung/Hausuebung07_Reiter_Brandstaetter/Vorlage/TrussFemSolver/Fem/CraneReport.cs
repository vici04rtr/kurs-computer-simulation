using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TrussFemSolver.Fem
{
    /// <summary>
    /// Arbeitspaket A.4: Erzeugt das Messprotokoll der Wanderlast als Markdown-Tabelle.
    /// In jeder Laststellung wird die Invariante  Summe(F_Lager) + Summe(F_Last) = 0  geprüft und dokumentiert.
    /// </summary>
    public static class CraneReport
    {
        /// <param name="fy">Laufkatzenlast in N (negativ = nach unten)</param>
        /// <param name="dx">Schrittweite der Laufkatze in m</param>
        /// <param name="worstEquilibriumError">größter Wert von max(|ΣFx|, |ΣFy|) über alle Stellungen in N</param>
        public static string BuildMarkdown(double fy, double dx, out double worstEquilibriumError)
        {
            var model = PortalCraneModel.Create();
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();

            sb.AppendLine("# Track A – Messprotokoll Wanderlast (automatisch erzeugt)");
            sb.AppendLine();
            sb.AppendLine($"- Datum: {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine(string.Format(inv, "- Last: F = {0:F1} kN (negativ = nach unten), Schrittweite {1:F2} m", fy / 1000.0, dx));
            sb.AppendLine($"- Knoten: {model.Nodes.Count}, Stäbe: {model.Elements.Count}");
            sb.AppendLine(string.Format(inv,
                "- Rohr D = {0:F0} mm, t = {1:F0} mm, A = {2:F3} cm², I = {3:F2} cm⁴",
                PortalCraneModel.OuterDiameter * 1000.0, PortalCraneModel.WallThickness * 1000.0,
                PortalCraneModel.Area * 1e4, PortalCraneModel.Inertia * 1e8));
            sb.AppendLine();
            sb.AppendLine("| x [m] | u_max [mm] | N_max Zug [kN] (Stab) | N_min Druck [kN] (Stab) | max N/N_knick | Knicken | ΣFx [N] | ΣFy [N] |");
            sb.AppendLine("|---:|---:|---:|---:|---:|:---:|---:|---:|");

            double worst = 0.0;
            int steps = (int)Math.Round(PortalCraneModel.Span / dx);
            for (int i = 0; i <= steps; i++)
            {
                double x = Math.Min(i * dx, PortalCraneModel.Span);
                var r = PortalCraneModel.AnalyseStep(model, x, fy);
                worst = Math.Max(worst, Math.Max(Math.Abs(r.Solution.SumFx), Math.Abs(r.Solution.SumFy)));

                sb.AppendLine(string.Format(inv,
                    "| {0:F2} | {1:F3} | {2:F2} (S{3}) | {4:F2} (S{5}) | {6:F3} | {7} | {8:E2} | {9:E2} |",
                    x, r.MaxDeflection * 1000.0,
                    r.MaxTension / 1000.0, r.MaxTensionId,
                    r.MaxCompression / 1000.0, r.MaxCompressionId,
                    r.MaxUtilization,
                    r.BucklingIds.Count == 0 ? "–" : string.Join(",", r.BucklingIds.Select(id => "S" + id)),
                    r.Solution.SumFx, r.Solution.SumFy));
            }

            // Bewertung: absolut (Beamer-Stresstest 1e-9 N) und relativ zur Last (Rundungsniveau der Doppelpräzision)
            double rel = fy != 0.0 ? worst / Math.Abs(fy) : 0.0;
            string verdict = worst < 1e-9
                ? "unter 1e-9 N, Invariante erfüllt"
                : rel < 1e-12
                    ? "über 1e-9 N absolut, relativ aber < 1e-12 (Rundungsniveau), Invariante erfüllt"
                    : "ACHTUNG: Ungleichgewicht über Rundungsniveau";

            sb.AppendLine();
            sb.AppendLine(string.Format(inv,
                "**Größter Gleichgewichtsfehler über alle {0} Laststellungen: {1:E3} N (relativ zur Last: {2:E2})** – {3}",
                steps + 1, worst, rel, verdict));

            worstEquilibriumError = worst;
            return sb.ToString();
        }
    }
}
