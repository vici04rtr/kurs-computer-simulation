using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TrussFemSolver.Fem;

namespace TrussFemSolver.Tests
{
    [TestClass]
    public class FemTests
    {
        [TestMethod]
        public void TestElementMatrixSymmetry()
        {
            var n1 = new Node(0, 0, 0);
            var n2 = new Node(1, 3, 4);
            var elem = new TrussElement(1, n1, n2, youngsModulus: 210e9, area: 1e-4);

            var ke = elem.ComputeElementStiffnessMatrix();

            Assert.AreEqual(4, ke.RowCount);
            Assert.AreEqual(4, ke.ColumnCount);

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Assert.AreEqual(ke[r, c], ke[c, r], 1e-6, $"Ke is not symmetric at [{r},{c}]");
                }
            }
        }

        [TestMethod]
        public void TestStage1ModelCholeskySolutionAndEquilibrium()
        {
            // Erstellt das 3-Knoten-Dreieckstragwerk mit Fy = -10 kN am Spitzenknoten
            var model = CholeskySolver.CreateStage1Model(loadFy: -10_000.0);
            var solution = CholeskySolver.Solve(model);

            // 1. Vektorgleichgewicht als Invariante prüfen
            Assert.IsTrue(solution.IsEquilibriumSatisfied, 
                $"Gleichgewicht verletzt: sumFx={solution.SumFx}, sumFy={solution.SumFy}");
            Assert.AreEqual(0.0, solution.SumFx, 1e-8, "Summe Fx != 0");
            Assert.AreEqual(0.0, solution.SumFy, 1e-8, "Summe Fy != 0");

            // 2. Auflagerkräfte prüfen:
            // Festlager N1 (DofX=0, DofY=1), Loselager N2 (DofY=3)
            // Symmetrischer Träger => Fy1 = +5000 N, Fy2 = +5000 N
            double fy1 = solution.ReactionForces[1];
            double fy2 = solution.ReactionForces[3];

            Assert.AreEqual(5000.0, fy1, 1e-4, "Auflagerkraft Fy1 stimmt nicht mit analytischem Wert 5000 N überein!");
            Assert.AreEqual(5000.0, fy2, 1e-4, "Auflagerkraft Fy2 stimmt nicht mit analytischem Wert 5000 N überein!");

            // 3. Spitzenverschiebung prüfen:
            // N3 DofY = 5: u_y3 analytisch (Arbeitssatz mit Loselager) = -1.823 mm
            double uy3 = solution.Displacements[5];
            Assert.IsTrue(uy3 < 0.0, "Spitzenknoten muss sich unter Last nach unten verschieben!");
            Assert.AreEqual(-0.001823, uy3, 0.00001, "Verschiebung u_y3 weicht vom exakten analytischen Wert ab!");

            // 4. Stabsymmetrie prüfen:
            // Stab 1 (1->3) und Stab 2 (2->3) müssen exakt identische Druckkräfte aufweisen
            double n1 = solution.ElementForces[1];
            double n2 = solution.ElementForces[2];
            Assert.AreEqual(n1, n2, 1e-6, "Stäbe 1 und 2 müssen aus Symmetriegründen gleiche Kraft haben!");
            Assert.IsTrue(n1 < 0.0, "Stab 1 muss Druckstab sein!");

            // Unterer Stab 3 (1->2) muss Zugstab sein
            double n3 = solution.ElementForces[3];
            Assert.IsTrue(n3 > 0.0, "Unterer Stab 3 muss Zugstab sein!");
        }

        [TestMethod]
        public void TestSingleBarTension()
        {
            // Reiner 1D-Zugversuch: Stab der Länge 2 m, E=200 GPa, A=1e-4 m^2
            // F = 20 kN => Delta L = F * L / (E * A) = 20000 * 2 / (200e9 * 1e-4) = 40000 / 20e6 = 0.002 m = 2 mm
            var model = new GlobalStiffnessMatrix();
            var n1 = new Node(0, 0, 0);
            var n2 = new Node(1, 2, 0);
            model.AddNode(n1);
            model.AddNode(n2);

            model.AddElement(new TrussElement(1, n1, n2, youngsModulus: 200e9, area: 1e-4));
            model.FixDof(n1.DofX);
            model.FixDof(n1.DofY);
            model.FixDof(n2.DofY);

            model.SetExternalForce(n2.DofX, 20_000.0);

            var sol = CholeskySolver.Solve(model);
            double ux2 = sol.Displacements[n2.DofX];

            Assert.AreEqual(0.002, ux2, 1e-9, "Stabdehnung weicht von analytischer Formel Delta L = F*L/(EA) ab!");
            Assert.AreEqual(20_000.0, sol.ElementForces[1], 1e-6);
        }

        // ---------------------------------------------------------------
        // Stufe 1 - Aufgabe 1.2: 5-Knoten-Auslegerkran
        // ---------------------------------------------------------------

        [TestMethod]
        public void TestCantileverTopologyAndEquilibrium()
        {
            var model = CholeskySolver.CreateCantileverStage1Model(loadFy: -10_000.0);
            Assert.AreEqual(5, model.Nodes.Count);
            Assert.AreEqual(7, model.Elements.Count);

            var sol = CholeskySolver.Solve(model);
            Assert.IsTrue(sol.IsEquilibriumSatisfied, $"sumFx={sol.SumFx}, sumFy={sol.SumFy}");

            // Momentengleichgewicht um Knoten 1 (0,2): Last 10 kN im Abstand 4 m <-> Fx0 * 2 m  => Fx0 = 20 kN
            Assert.AreEqual(20_000.0, sol.ReactionForces[0], 1e-6, "Horizontalreaktion Knoten 0");
            Assert.AreEqual(10_000.0, sol.ReactionForces[1], 1e-6, "Vertikalreaktion Knoten 0");
            Assert.AreEqual(-20_000.0, sol.ReactionForces[2], 1e-6, "Horizontalreaktion Knoten 1");

            // Diagonale zur Kragspitze: N = F / sin(45 deg) (Zug)
            Assert.AreEqual(10_000.0 * Math.Sqrt(2.0), sol.ElementForces[7], 1e-6);
            Assert.IsTrue(sol.Displacements[9] < 0.0, "Kragspitze muss nach unten gehen");
        }

        // ---------------------------------------------------------------
        // Stufe 1 - Aufgabe 1.3: Singularitaet bei unterbestimmter Lagerung
        // ---------------------------------------------------------------

        [TestMethod]
        public void TestSingularSupportThrowsInvalidOperation()
        {
            var tri = CholeskySolver.CreateStage1Model(loadFy: -10_000.0, singularityTest: true);
            Assert.ThrowsException<InvalidOperationException>(() => CholeskySolver.Solve(tri));

            var cant = CholeskySolver.CreateCantileverStage1Model(loadFy: -10_000.0, singularityTest: true);
            Assert.ThrowsException<InvalidOperationException>(() => CholeskySolver.Solve(cant));
        }

        // ---------------------------------------------------------------
        // Stufe 2 - Track A: Portalkran
        // ---------------------------------------------------------------

        [TestMethod]
        public void TestCraneTopology()
        {
            var model = PortalCraneModel.Create();
            Assert.AreEqual(18, model.Nodes.Count);
            Assert.AreEqual(33, model.Elements.Count);
            Assert.AreEqual(3, model.FixedDofs.Count);
        }

        [TestMethod]
        public void TestCraneEquilibriumForAllTrolleyPositions()
        {
            var model = PortalCraneModel.Create();
            for (double x = 0.0; x <= PortalCraneModel.Span + 1e-9; x += 0.25)
            {
                var r = PortalCraneModel.AnalyseStep(model, x, -50_000.0);
                Assert.AreEqual(0.0, r.Solution.SumFx, 1e-8, $"sumFx bei x={x}");
                Assert.AreEqual(0.0, r.Solution.SumFy, 1e-8, $"sumFy bei x={x}");
            }
        }

        [TestMethod]
        public void TestCraneReactionsFollowLeverRule()
        {
            var model = PortalCraneModel.Create();
            var left = model.Nodes[PortalCraneModel.BottomNode(0)];
            var right = model.Nodes[PortalCraneModel.BottomNode(PortalCraneModel.Panels)];

            // Last in Feldmitte: beide Lager 25 kN
            var mid = PortalCraneModel.AnalyseStep(model, 12.0, -50_000.0).Solution;
            Assert.AreEqual(25_000.0, mid.ReactionForces[left.DofY], 1e-5);
            Assert.AreEqual(25_000.0, mid.ReactionForces[right.DofY], 1e-5);

            // Last direkt ueber dem Festlager: 50 kN links, 0 rechts
            var atLeft = PortalCraneModel.AnalyseStep(model, 0.0, -50_000.0).Solution;
            Assert.AreEqual(50_000.0, atLeft.ReactionForces[left.DofY], 1e-5);
            Assert.AreEqual(0.0, atLeft.ReactionForces[right.DofY], 1e-5);

            // Hebelgesetz bei x = 6 m: Fy_links = 50 kN * (24-6)/24 = 37,5 kN
            var quarter = PortalCraneModel.AnalyseStep(model, 6.0, -50_000.0).Solution;
            Assert.AreEqual(37_500.0, quarter.ReactionForces[left.DofY], 1e-5);
        }

        [TestMethod]
        public void TestEulerBucklingLoadOfPipeProfile()
        {
            var model = PortalCraneModel.Create();
            double expectedI = Math.PI / 64.0 * (Math.Pow(0.080, 4) - Math.Pow(0.070, 4));
            Assert.AreEqual(expectedI, PortalCraneModel.Inertia, 1e-15);

            // Stab 1 = Untergurt-Feld, L = 3 m
            double nk = model.Elements[0].ComputeEulerBucklingLoad();
            double expected = Math.PI * Math.PI * 210e9 * expectedI / 9.0;
            Assert.AreEqual(expected, nk, 1e-3);
            Assert.AreEqual(191_600.0, nk, 100.0); // ca. 191,6 kN
        }

        [TestMethod]
        public void TestCraneBucklingOnlyAtOverload()
        {
            var model = PortalCraneModel.Create();
            // Nennlast 50 kN: kein Stab knickt
            Assert.AreEqual(0, PortalCraneModel.AnalyseStep(model, 12.0, -50_000.0).BucklingIds.Count);
            // 120 kN in Feldmitte: Obergurt S12 ueberschreitet N_knick (ca. 191,6 kN)
            var overload = PortalCraneModel.AnalyseStep(model, 12.0, -120_000.0);
            CollectionAssert.Contains(overload.BucklingIds.ToList(), 12);
        }
    }
}
