using System;
using System.Collections.Generic;

namespace TrussFemSolver.Fem
{
    /// <summary>Ergebnis einer Laststellung der Wanderlast (Track A).</summary>
    public record CraneStepResult(
        double X,
        FemSolution Solution,
        double MaxDeflection,
        double MaxTension, int MaxTensionId,
        double MaxCompression, int MaxCompressionId,
        double MaxUtilization, int MaxUtilizationId,
        IReadOnlyList<int> BucklingIds);

    /// <summary>
    /// Stufe 2 / Track A: Portalkran-Fachwerkträger (Pratt-Fachwerk) mit wandernder Laufkatze.
    /// Spannweite 24 m, Höhe 3 m, 8 Felder à 3 m -> 18 Knoten, 33 Stäbe.
    /// Statisch bestimmt: 2*18 = 36 = 33 Stäbe + 3 Lagerreaktionen (Festlager + Loselager).
    /// Querschnitt: Kreisrohr D = 80 mm, t = 5 mm, E = 210 GPa.
    /// </summary>
    public static class PortalCraneModel
    {
        public const double Span = 24.0;
        public const double Height = 3.0;
        public const int Panels = 8;
        public const double PanelWidth = Span / Panels;

        public const double E = 210e9;
        public const double OuterDiameter = 0.080;
        public const double WallThickness = 0.005;

        public static readonly double InnerDiameter = OuterDiameter - 2.0 * WallThickness;

        /// <summary>A = pi/4 * (D^2 - d^2)</summary>
        public static readonly double Area =
            Math.PI / 4.0 * (OuterDiameter * OuterDiameter - InnerDiameter * InnerDiameter);

        /// <summary>I = pi/64 * (D^4 - d^4)</summary>
        public static readonly double Inertia =
            Math.PI / 64.0 * (Math.Pow(OuterDiameter, 4) - Math.Pow(InnerDiameter, 4));

        /// <summary>Knoten-Id des unteren Gurtknotens i (0..Panels).</summary>
        public static int BottomNode(int i) => i;

        /// <summary>Knoten-Id des oberen Gurtknotens i (0..Panels).</summary>
        public static int TopNode(int i) => Panels + 1 + i;

        /// <summary>
        /// Erzeugt die Tragwerkstopologie ohne Last (Arbeitspaket A.1).
        /// Knoten 0..8 = Untergurt, 9..17 = Obergurt.
        /// Stäbe: S1..S8 Untergurt, S9..S16 Obergurt, S17..S25 Pfosten, S26..S33 Diagonalen (zur Feldmitte fallend).
        /// </summary>
        public static GlobalStiffnessMatrix Create()
        {
            var model = new GlobalStiffnessMatrix();

            for (int i = 0; i <= Panels; i++) model.AddNode(new Node(BottomNode(i), i * PanelWidth, 0.0));
            for (int i = 0; i <= Panels; i++) model.AddNode(new Node(TopNode(i), i * PanelWidth, Height));

            int id = 1;
            void Bar(int a, int b) =>
                model.AddElement(new TrussElement(id++, model.Nodes[a], model.Nodes[b], E, Area, Inertia));

            for (int i = 0; i < Panels; i++) Bar(BottomNode(i), BottomNode(i + 1));   // Untergurt
            for (int i = 0; i < Panels; i++) Bar(TopNode(i), TopNode(i + 1));         // Obergurt
            for (int i = 0; i <= Panels; i++) Bar(BottomNode(i), TopNode(i));         // Pfosten
            for (int i = 0; i < Panels; i++)                                          // Diagonalen (Pratt)
            {
                if (i < Panels / 2) Bar(TopNode(i), BottomNode(i + 1));
                else Bar(BottomNode(i), TopNode(i + 1));
            }

            // Lager: Festlager unten links, Loselager unten rechts (exakte Partitionierung, kein Penalty)
            model.FixDof(model.Nodes[BottomNode(0)].DofX);
            model.FixDof(model.Nodes[BottomNode(0)].DofY);
            model.FixDof(model.Nodes[BottomNode(Panels)].DofY);

            return model;
        }

        /// <summary>
        /// Feld, in dem die Laufkatze steht: linker und rechter Obergurtknoten sowie Interpolationsparameter xi in [0,1].
        /// </summary>
        public static (int LeftTopNode, int RightTopNode, double Xi) LocateTrolley(double x)
        {
            x = Math.Clamp(x, 0.0, Span);
            int panel = Math.Min((int)Math.Floor(x / PanelWidth), Panels - 1);
            double xi = (x - panel * PanelWidth) / PanelWidth;
            return (TopNode(panel), TopNode(panel + 1), xi);
        }

        /// <summary>
        /// Arbeitspaket A.2: Leitet die Laufkatzenlast linear auf die beiden benachbarten Obergurtknoten ein
        /// (alle anderen Lasten werden gelöscht). fy ist vorzeichenbehaftet (negativ = nach unten).
        /// </summary>
        public static void ApplyTravellingLoad(GlobalStiffnessMatrix model, double x, double fy)
        {
            var (left, right, xi) = LocateTrolley(x);
            model.ClearExternalForces();
            model.SetExternalForce(model.Nodes[left].DofY, fy * (1.0 - xi));
            model.SetExternalForce(model.Nodes[right].DofY, fy * xi);
        }

        /// <summary>
        /// Ein Schritt der Wanderlast: Last einleiten, via Cholesky lösen, Stabkräfte und Euler-Knicknachweis (A.4) auswerten.
        /// </summary>
        public static CraneStepResult AnalyseStep(GlobalStiffnessMatrix model, double x, double fy)
        {
            ApplyTravellingLoad(model, x, fy);
            var sol = CholeskySolver.Solve(model);

            double maxT = 0.0, maxC = 0.0, maxUtil = 0.0;
            int idT = 0, idC = 0, idU = 0;
            var buckling = new List<int>();

            foreach (var elem in model.Elements)
            {
                double n = sol.ElementForces[elem.Id];
                if (n > maxT) { maxT = n; idT = elem.Id; }
                if (n < maxC) { maxC = n; idC = elem.Id; }

                if (n < 0.0)
                {
                    double util = Math.Abs(n) / elem.ComputeEulerBucklingLoad();
                    if (util > maxUtil) { maxUtil = util; idU = elem.Id; }
                    if (elem.IsBuckling(n)) buckling.Add(elem.Id);
                }
            }

            double maxDisp = sol.Displacements.AbsoluteMaximum();
            return new CraneStepResult(x, sol, maxDisp, maxT, idT, maxC, idC, maxUtil, idU, buckling);
        }
    }
}
