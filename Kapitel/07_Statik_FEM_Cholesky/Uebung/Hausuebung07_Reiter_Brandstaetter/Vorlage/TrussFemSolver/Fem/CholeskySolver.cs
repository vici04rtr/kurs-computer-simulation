using System;
using System.Collections.Generic;
using System.Linq;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;

namespace TrussFemSolver.Fem
{
    public class FemSolution
    {
        public Vector<double> Displacements { get; init; } = new DenseVector(0);
        public Dictionary<int, double> ReactionForces { get; } = new();
        public Dictionary<int, double> ElementForces { get; } = new();
        public Dictionary<int, double> ElementStresses { get; } = new();

        public double SumFx { get; set; }
        public double SumFy { get; set; }
        public bool IsEquilibriumSatisfied => Math.Abs(SumFx) < 1e-8 && Math.Abs(SumFy) < 1e-8;
    }

    /// <summary>
    /// FEM-Löser unter Verwendung der Cholesky-Zerlegung (L * L^T) für symmetrisch positiv definite Steifigkeitsmatrizen K_ff.
    /// </summary>
    public class CholeskySolver
    {
        /// <summary>Verschiebungen darüber (in m) gelten als unphysikalisch -> Mechanismus.</summary>
        private const double MaxPlausibleDisplacement = 1e3;

        /// <summary>
        /// Verhältnis kleinster/größter Diagonaleintrag von L (Wurzeln der Pivots), unter dem K_ff als singulär gilt.
        /// Reguläre Fachwerke liegen bei ca. 0,1 ... 0,8, ein Starrkörpermodus bei ca. 1e-8 (= sqrt(eps)).
        /// </summary>
        private const double PivotRatioLimit = 1e-6;

        /// <summary>
        /// Löst das statische FEM-Gleichungssystem exakt via Cholesky-Zerlegung.
        /// </summary>
        public static FemSolution Solve(GlobalStiffnessMatrix model)
        {
            var (freeDofs, prescribedDofs, kff, kpf, ff) = model.Partition();

            // 1. Cholesky-Faktorisierung: K_ff = L * L^T
            // Math.NET Cholesky().Solve(ff) führt Vorwärts- und Rückwärtssubstitution durch
            Vector<double> uf;
            try
            {
                var cholesky = kff.Cholesky();

                // Bei einem Starrkörpermodus ist der Pivot durch Rundung oft nur ~1e-16 statt <= 0, MathNet wirft dann
                // keine Exception. Die Diagonale von L enthält die Wurzeln der Pivots -> extremes Verhältnis = singulär.
                var diag = cholesky.Factor.Diagonal();
                if (diag.Minimum() < PivotRatioLimit * diag.Maximum())
                {
                    throw new ArgumentException("Pivot von K_ff numerisch 0 (Starrkörpermodus).");
                }

                uf = cholesky.Solve(ff);

                if (!uf.ToArray().All(double.IsFinite) || uf.AbsoluteMaximum() > MaxPlausibleDisplacement)
                {
                    throw new ArgumentException("Unphysikalisch große Verschiebungen (Starrkörpermodus).");
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                throw new InvalidOperationException(
                    "Cholesky-Zerlegung fehlgeschlagen! Mögliche Ursachen: Unterbestimmte Lagerung (Starrkörper-Modus) oder singuläre K_ff.", ex);
            }

            // 2. Globalen Verschiebungsvektor u rekonstruieren (u_p = 0)
            var uGlobal = new DenseVector(model.TotalDofs);
            for (int i = 0; i < freeDofs.Length; i++)
            {
                uGlobal[freeDofs[i]] = uf[i];
            }

            // 3. Auflagerreaktionen berechnen: f_p = K_pf * u_f
            Vector<double> fp = kpf.Multiply(uf);

            var solution = new FemSolution
            {
                Displacements = uGlobal
            };

            for (int i = 0; i < prescribedDofs.Length; i++)
            {
                solution.ReactionForces[prescribedDofs[i]] = fp[i];
            }

            // 4. Elementkräfte und Spannungen berechnen
            foreach (var elem in model.Elements)
            {
                double n = elem.ComputeNormalForce(uGlobal);
                double sigma = elem.ComputeStress(uGlobal);
                solution.ElementForces[elem.Id] = n;
                solution.ElementStresses[elem.Id] = sigma;
            }

            // 5. Globales Vektorgleichgewicht als Invariante prüfen: sum(F_ext) + sum(F_reac) = 0
            double sumX = 0.0;
            double sumY = 0.0;

            for (int dof = 0; dof < model.TotalDofs; dof++)
            {
                double f = model.ExternalForces[dof];
                if (solution.ReactionForces.TryGetValue(dof, out double reac))
                {
                    f += reac; // Gleichgewicht: sum(F_ext + F_reac) = 0
                }

                if (dof % 2 == 0) sumX += f;
                else sumY += f;
            }

            solution.SumFx = sumX;
            solution.SumFy = sumY;

            return solution;
        }

        /// <summary>
        /// Erstellt das standardisierte 3-Knoten-Dreieckstragwerk (Stufe 1 Basisaufgabe).
        /// Knoten 1: (0,0) fest [0, 1]
        /// Knoten 2: (4,0) loselager Y fest [3], X frei [2]
        /// Knoten 3: (2,2) frei [4, 5], vertikale Last Fy = -10 kN
        /// E = 210 GPa, A = 1 cm^2 = 1e-4 m^2
        /// </summary>
        /// <param name="loadFy">Vertikallast am Spitzenknoten in N (negativ = nach unten).</param>
        /// <param name="singularityTest">Aufgabe 1.3: true = FixDof(n1.DofX) weglassen -> beide Lager in X verschieblich
        /// -> Starrkörpermodus, K_ff nicht positiv definit, Cholesky muss fehlschlagen.</param>
        public static GlobalStiffnessMatrix CreateStage1Model(double loadFy = -10_000.0, bool singularityTest = false)
        {
            var model = new GlobalStiffnessMatrix();

            var n1 = new Node(0, 0.0, 0.0);
            var n2 = new Node(1, 4.0, 0.0);
            var n3 = new Node(2, 2.0, 2.0);

            model.AddNode(n1);
            model.AddNode(n2);
            model.AddNode(n3);

            double E = 210e9; // 210 GPa
            double A = 1e-4;   // 1 cm^2

            model.AddElement(new TrussElement(1, n1, n3, E, A)); // Stab 1: 1 -> 3
            model.AddElement(new TrussElement(2, n2, n3, E, A)); // Stab 2: 2 -> 3
            model.AddElement(new TrussElement(3, n1, n2, E, A)); // Stab 3: 1 -> 2

            // Randbedingungen:
            // Aufgabe 1.3 (Singularitäts-Test): singularityTest = true entspricht dem Auskommentieren von
            // model.FixDof(n1.DofX) -> horizontale Starrkörperbewegung -> Cholesky() schlägt fehl.
            if (!singularityTest)
            {
                model.FixDof(n1.DofX); // 0 fest
            }
            model.FixDof(n1.DofY); // 1 fest
            model.FixDof(n2.DofY); // 3 fest (Loselager y=0, x beweglich)

            // Äußere Last an Spitze (Knoten 3, DofY = 5)
            model.SetExternalForce(n3.DofY, loadFy);

            return model;
        }

        /// <summary>
        /// Aufgabe 1.2: 5-Knoten-Auslegerkran mit 7 Stäben (statisch bestimmt: 2*5 = 10 = 7 Stäbe + 3 Lagerreaktionen).
        ///
        /// Knoten: K0 (0,0) | K1 (0,2) | K2 (2,0) | K3 (2,2) | K4 (4,0) mit Last Fy.
        /// Stäbe:  S1 K0-K2 und S2 K2-K4 (Untergurt) | S3 K1-K3 (Obergurt) | S4 K0-K1 und S5 K2-K3 (Pfosten)
        ///         S6 K1-K2 und S7 K3-K4 (Diagonalen).
        /// Lager:  K0 Festlager (u_x, u_y fest), K1 Horizontalführung an der Wand (u_x fest).
        /// E = 210 GPa, A = 1 cm^2.
        /// </summary>
        /// <param name="loadFy">Vertikallast an der Kragspitze in N (negativ = nach unten).</param>
        /// <param name="singularityTest">true = Horizontalführung an K1 lösen -> Drehmechanismus um K0.</param>
        public static GlobalStiffnessMatrix CreateCantileverStage1Model(double loadFy = -10_000.0, bool singularityTest = false)
        {
            var model = new GlobalStiffnessMatrix();

            var n0 = new Node(0, 0.0, 0.0);
            var n1 = new Node(1, 0.0, 2.0);
            var n2 = new Node(2, 2.0, 0.0);
            var n3 = new Node(3, 2.0, 2.0);
            var n4 = new Node(4, 4.0, 0.0);

            model.AddNode(n0);
            model.AddNode(n1);
            model.AddNode(n2);
            model.AddNode(n3);
            model.AddNode(n4);

            double E = 210e9;
            double A = 1e-4;

            model.AddElement(new TrussElement(1, n0, n2, E, A)); // Untergurt links
            model.AddElement(new TrussElement(2, n2, n4, E, A)); // Untergurt rechts (Kragarm)
            model.AddElement(new TrussElement(3, n1, n3, E, A)); // Obergurt
            model.AddElement(new TrussElement(4, n0, n1, E, A)); // Pfosten an der Wand
            model.AddElement(new TrussElement(5, n2, n3, E, A)); // Pfosten Mitte
            model.AddElement(new TrussElement(6, n1, n2, E, A)); // Diagonale
            model.AddElement(new TrussElement(7, n3, n4, E, A)); // Diagonale zur Kragspitze

            model.FixDof(n0.DofX);
            model.FixDof(n0.DofY);
            if (!singularityTest)
            {
                model.FixDof(n1.DofX); // Horizontalführung an der Wand
            }

            model.SetExternalForce(n4.DofY, loadFy);

            return model;
        }
    }
}
