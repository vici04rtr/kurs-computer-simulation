# Hausübung 07 – FEM-Fachwerke & Cholesky-Löser

**Lehrveranstaltung:** Systemsimulation / Digitaler Zwilling · B.Sc. Automatisierungstechnik, 5. Semester
**Institution:** Fachhochschule Oberösterreich – Campus Wels
**Team:** Reiter Victoria, Brandstätter Nora
**Bearbeitet:** **Stufe 1** (Basisaufgabe) + **Stufe 2 – Track A (Industrie): Portalkran unter Wanderlast**
**Technologie:** C# 12 / .NET 8, WPF-Canvas (Frontend aus Termin 03), `MathNet.Numerics` (`DenseMatrix`, `Cholesky`)

---

## 1. Überblick & Bedienung

Das Hauptfenster hat oben eine **ComboBox „Stufe“**, mit der zwischen beiden Stufen umgeschaltet wird:

| Auswahl | Inhalt | Zusätzliche Steuerelemente |
|---|---|---|
| **Stufe 1 (Basisaufgabe)** | 3-Knoten-Dreiecksträger **oder** 5-Knoten-Auslegerkran (zweite ComboBox „Modell“) | Checkbox *Aufgabe 1.3: Lager lösen (Singularitätstest)* |
| **Stufe 2 (Track A): Portalkran** | 18 Knoten / 33 Stäbe, Wanderlast, Euler-Knicknachweis | ▶ Start/Pause, Positions-Slider 0–24 m, Geschwindigkeit, Button *Bericht exportieren (.md)*; die Laufkatze lässt sich auch per **Linksklick + Ziehen im Canvas** verschieben |

Gemeinsam: Lastslider (0 … −200 kN), Überhöhungsfaktor, Checkboxen *Bemaßung (DIN 406)* und *unverformt*, „Neu berechnen“.
Beim Umschalten werden sinnvolle Startwerte gesetzt (Dreieck: −10 kN, 1000×; Ausleger: −10 kN, 30×; Kran: −50 kN, 100×).

**Darstellung im Canvas** (Y-Achse nach oben):

- **blau** = Zugstab (N > 0), **rot** = Druckstab (N < 0), Strichstärke `w = 2 + 3·|N|/N_max`
- grau gestrichelt = unverformtes System
- **rote Pfeile** = äußere Lasten, **grüne Pfeile** = Auflagerreaktionen `f_p` (je mit Betrag in kN)
- Lager: Festlager = volles Dreieck, Loselager = Dreieck + Rollenspur, Horizontalführung (nur `u_x` gesperrt) = gedrehtes Dreieck + senkrechte Rollenspur
- **gelb/orange blinkend** = Stab überschreitet die Euler-Knicklast (Track A), beschriftet mit `N` und `N_knick`

**Starten:**

```
dotnet build TrussFemSolver.sln
dotnet test                              # Unit-Tests
dotnet run --project TrussFemSolver      # WPF-App (Windows)
```

---

## 2. Verheiratung mit dem Termin-03-Frontend (`VectorTrussCanvas`)

Das Projekt aus Termin 03 (Bridge Blueprint Sketcher) wurde als Frontend übernommen. Was woher kommt:

| Termin-03-Baustein | Verwendung in dieser HÜ |
|---|---|
| `Transform2D` (isotrope Skalierung, Y-Achse invertiert, Auto-Fit mit Rand) | **unverändert übernommen** (`Geometry/Transform2D.cs`); `RenderCanvas()` nutzt `WorldToScreen`, die Laufkatzen-Maussteuerung nutzt `ScreenToWorld`. Die Bounding Box wird aus der *unverformten* Geometrie gebildet, damit die Ansicht bei Laständerung nicht springt. |
| `VectorArrow.AddForceArrow` (Pfeilspitze per Drehmatrix, 14 px / 15°) | Pfeilgeometrie übernommen; **neu ergänzt:** `AddArrow(...)` mit frei wählbarem Anker, Länge, Farbe, Label (für Last- und Reaktionspfeile) |
| `VectorArrow.AddHorizontal-/AddVerticalDimensionLine` (DIN 406) | **unverändert übernommen**, zeigen Gesamtlänge und -höhe des Tragwerks (abschaltbar) |
| `DrawSupportSymbol` (orange Dreiecke, Rollenspur) | zur wiederverwendbaren Klasse `Geometry/SupportSymbol.cs` ausgebaut (+ Horizontalführung) |
| Optik (dunkles Theme `#1E1E1E`, cyanfarbene Knoten, hellgrüne Knotenlabels, Legende) | in `MainWindow.xaml` und `RenderCanvas()` übernommen |

**Nicht übernommen:** Der interaktive Sketcher (Knoten setzen/ziehen, JSON-Export). Die FEM-Modelle werden im Code definiert; ein JSON-Import aus dem Sketcher wäre eine mögliche Erweiterung.

## 3. Projektstruktur

```
TrussFemSolver/
├─ Fem/
│  ├─ TrussElement.cs            Ke (4x4), N, σ, Euler-Knicklast N_knick = π²EI/L²
│  ├─ GlobalStiffnessMatrix.cs   Assemblierung + exakte Blockpartitionierung (K_ff, K_pf, f_f)
│  ├─ CholeskySolver.cs          Cholesky-Solve, Stufe-1-Modelle (Dreieck, Ausleger)
│  ├─ PortalCraneModel.cs        Track A: Topologie, Wanderlast, Schrittanalyse, Knicknachweis
│  └─ CraneReport.cs             Markdown-Messprotokoll mit Gleichgewichtsprüfung je Schritt
├─ Geometry/                     Frontend aus Termin 03
│  ├─ Transform2D.cs · VectorArrow.cs · SupportSymbol.cs
├─ MainWindow.xaml(.cs)          UI, Stufen-ComboBox, Canvas, Animation, Berichtsexport
TrussFemSolver.Tests/FemTests.cs MSTest-Unit-Tests
docs/                            Abbildungen + Python-Referenzrechnung (referenzrechnung_fem.py)
```

## 4. Mathematik & Implementierung (Kurzfassung)

1. **Elementmatrix:** `K_e = (EA/L)·[[nnᵀ, −nnᵀ],[−nnᵀ, nnᵀ]]`, `n = (cos α, sin α)` (`TrussElement.ComputeElementStiffnessMatrix`).
2. **Assemblierung:** DOF-Mapping `X = 2·Id`, `Y = 2·Id + 1`, `K[row,col] += Ke[r,c]` (`AssembleGlobalMatrix`).
3. **Exakte Partitionierung – kein Penalty:** Aus `K` werden echte Submatrizen `K_ff`, `K_pf` herausgelöst (`Partition()`); Lager-DOFs bleiben mathematisch außerhalb des Systems, die Symmetrie von `K_ff` bleibt erhalten.
4. **Cholesky:** `K_ff = L·Lᵀ`, `u_f = K_ff.Cholesky().Solve(f_f)`, danach `f_p = K_pf·u_f`.
5. **Stabkraft:** `ΔL = nᵀ(u_j − u_i)`, `N = EA·ΔL/L` → Verlängerung = Zug (+), Verkürzung = Druck (−).
6. **Invariante:** `ΣF_x = Σ(f_ext + f_p)_x = 0`, `ΣF_y = 0` wird bei jeder Berechnung geprüft (Toleranz im Solver 1e-8 N) und in der Statusleiste angezeigt.

**Robuste Singularitätserkennung** (`CholeskySolver.Solve`): Neben der `ArgumentException` von MathNet wird zusätzlich das Verhältnis der Diagonaleinträge von `L` (Wurzeln der Pivots) geprüft und auf unplausibel große Verschiebungen (> 1e3 m) getestet. Hintergrund: Bei einem Starrkörpermodus ist der Pivot oft nur ~1e-16 statt ≤ 0 – dann würde Cholesky ohne diese Prüfung „erfolgreich“ Unsinn liefern. In der Referenzrechnung liegt das Verhältnis regulärer Systeme bei 0,18 … 0,78, beim singulären Dreieck bei 1,4·10⁻⁸ (Grenzwert im Code: 10⁻⁶). Alle Fälle werden als `InvalidOperationException` weitergereicht und in der UI **im Canvas angezeigt** (kein Absturz).

---

## 5. Stufe 1 – Basisaufgabe

### 5.1 Aufgabe 1.1 – Lager- und Kraftpfeile in `RenderCanvas()`
`RenderCanvas()` zeichnet Auflagersymbole anhand `FixedDofs` (`SupportSymbol.Draw`) sowie rote Pfeile für `ExternalForces[dof] != 0` und grüne Pfeile für `ReactionForces` (`DrawForceArrows`). Rundungsrauschen (|F| < 1e-6·F_max, z. B. 1e-12 N) wird nicht gezeichnet. Pfeillängen sind auf die größte Kraftkomponente normiert. Ein Pfeil kommt bevorzugt von außen auf den Knoten zu; ist diese Seite durch einen Stab oder ein Lagersymbol belegt, weicht er automatisch auf die andere Seite aus.

Telemetrie des Dreiecksträgers bei −10 kN: `Max. Verschiebung: 1,823 mm` und `F_y1: 5,00 kN | F_y2: 5,00 kN` (Zahlenformat folgt der Windows-Region).

![Dreiecksträger](docs/stage1_dreieck.png)
*Vorschau des Canvas-Layouts (Python-Nachbau mit denselben Pixelmaßen wie der C#-Code; kein Screenshot der WPF-App).*

| Größe | analytisch (Aufgabenblatt) | Referenzrechnung (NumPy) |
|---|---:|---:|
| u_y3 | −1,823 mm | −1,823 mm |
| u_x3 | +0,476 mm | +0,476 mm |
| u_x2 (Loselager) | +0,952 mm | +0,952 mm |
| N₁ = N₂ (Druck) | −7,071 kN | −7,071 kN |
| N₃ (Zug) | +5,000 kN | +5,000 kN |
| F_y1 = F_y2 | 5,000 kN | 5,000 kN |
| max(\|ΣF_x\|, \|ΣF_y\|) | < 1e-11 N | 6,6·10⁻¹³ N |

### 5.2 Aufgabe 1.2 – 5-Knoten-Auslegerkran (`CreateCantileverStage1Model`)

Knoten: K0 (0,0) Festlager · K1 (0,2) Horizontalführung · K2 (2,0) · K3 (2,2) · K4 (4,0) mit Last.
Stäbe (7): Untergurt S1 (K0–K2), S2 (K2–K4) · Obergurt S3 (K1–K3) · Pfosten S4 (K0–K1), S5 (K2–K3) · Diagonalen S6 (K1–K2), S7 (K3–K4).
Abzählkriterium: 2·5 = 10 = 7 Stäbe + 3 Lagerreaktionen → statisch bestimmt. (Im Canvas heißen die Knoten K1…K5, im Code Id 0…4.)

![Auslegerkran](docs/stage1_ausleger.png)
*Vorschau (Python-Nachbau), Überhöhung 30×.*

Ergebnisse bei F = −10 kN (E = 210 GPa, A = 1 cm²):

| Größe | Wert | Kontrolle |
|---|---:|---|
| Reaktion K0 (F_x / F_y) | +20,00 kN / +10,00 kN | Momentenbilanz um K1: 10 kN · 4 m = F_x0 · 2 m |
| Reaktion K1 (F_x) | −20,00 kN | ΣF_x = 0 |
| Auslenkung Kragspitze u_y | −13,01 mm | |
| Diagonale S7 | +14,14 kN (Zug) | = F / sin 45° |
| Pfosten S4, S5 | −10,00 kN (Druck) | |
| Gleichgewichtsfehler | < 6·10⁻¹² N | |

### 5.3 Aufgabe 1.3 – Singularitätstest
Die Checkbox lässt `FixDof(n1.DofX)` weg (entspricht dem Auskommentieren; als Parameter `singularityTest: true`).

**Warum scheitert Cholesky?** Sind beide Lager nur in Y gesperrt, besitzt das System die Starrkörperbewegung „Translation in X“. Der Vektor `v = (1, 0, 1, 0, 1, 0)ᵀ` (alle `u_x` = 1) löst `K·v = 0`, d. h. `K_ff` hat den Eigenwert 0 und ist nur **positiv semidefinit**. Cholesky benötigt in jedem Schritt einen Pivot > 0; hier wird er 0 (numerisch ~1e-16), die Zerlegung bricht ab bzw. liefert unbrauchbare Werte (Pivot-Check, Abschnitt 4). Die App zeigt die Fehlermeldung im Canvas. Beim Ausleger entsteht beim Lösen der Horizontalführung analog ein Drehmechanismus um K0 (die Referenzrechnung meldet dort „Matrix is not positive definite“).

---

## 6. Stufe 2 – Track A: Portalkran unter Wanderlast

### 6.1 Tragwerk (A.1)
Pratt-Fachwerk, Spannweite 24 m, Höhe 3 m, 8 Felder à 3 m: **18 Knoten, 33 Stäbe** (S1–S8 Untergurt, S9–S16 Obergurt, S17–S25 Pfosten, S26–S33 Diagonalen). Statisch bestimmt: 2·18 = 36 = 33 + 3. Festlager unten links, Loselager unten rechts.

Querschnitt Kreisrohr D = 80 mm, t = 5 mm, E = 210 GPa:
`A = π/4·(D² − d²) = 11,78 cm²`, `I = π/64·(D⁴ − d⁴) = 83,2 cm⁴ = 8,320·10⁻⁷ m⁴`.

Dargestellt wird das Tragwerk über das Termin-03-Frontend (Abschnitt 2): Knoten als Kreise, Stäbe als `Line`, Auflager als Dreiecke, Bemaßung 24,00 m × 3,00 m.

### 6.2 Wanderlast (A.2)
Die Laufkatze (F = 50 kN) fährt von x = 0 bis 24 m. In jedem Zeitschritt (40 ms, echte Zeitdifferenz) wird die Last linear auf die beiden benachbarten Obergurtknoten verteilt (`F_links = F·(1−ξ)`, `F_rechts = F·ξ`, `ξ = (x − x_Feld)/3 m`), `f_f` neu gesetzt und das System via Cholesky gelöst (`ApplyTravellingLoad`, `AnalyseStep`).

### 6.3 Visualisierung (A.3) und Euler-Knicknachweis (A.4)
Farbcodierung/Strichstärke, 100× Verformungsüberhöhung, Lagerkraftpfeile und Laufkatze werden live gezeichnet.
Für jeden Druckstab gilt `N_knick = π²EI/L²`:

| Stablänge | N_knick |
|---|---:|
| Gurte, Pfosten (L = 3 m) | 191,6 kN |
| Diagonalen (L = 4,243 m) | 95,8 kN |

Gilt `|N| ≥ N_knick`, **blinkt der Stab orange/gelb** und wird mit `N` und `N_knick` beschriftet; die Statusleiste nennt die betroffenen Stäbe.

![Track A, x = 12 m](docs/trackA_x12.png)
*Laufkatze in Feldmitte, F = 50 kN, Überhöhung 100× (Python-Nachbau des Canvas-Layouts).*

![Track A, x = 6 m](docs/trackA_x6.png)
*Laufkatze bei x = 6 m: ungleiche Lagerkräfte 37,5 kN / 12,5 kN.*

### 6.4 Ergebnisse der Wanderlast (F = 50 kN, Referenzrechnung)

![Verläufe](docs/trackA_verlauf.png)

| x [m] | u_max [mm] | N_max Zug [kN] | N_min Druck [kN] | max N/N_knick |
|---:|---:|---:|---:|---:|
| 0 | 0,61 | 0,0 | −50,0 | 0,26 |
| 3 | 6,76 | 61,9 | −43,8 | 0,23 |
| 6 | 12,37 | 75,0 | −75,0 | 0,39 |
| 9 | 16,25 | 93,8 | −93,8 | 0,49 |
| **12** | **18,59** | 75,0 | **−100,0** | **0,52** |
| 15 | 16,25 | 93,8 | −93,8 | 0,49 |
| 24 | 0,61 | 0,0 | −50,0 | 0,26 |

- Größte Durchbiegung 18,6 mm (Feldmitte, ≈ L/1290); größte Druckkraft −100 kN im Obergurt (Last in Feldmitte).
- Bei **F = 50 kN knickt kein Stab** (max. Ausnutzung 52 %). Der erste Knickfall tritt bei etwa **F ≈ 96 kN** in Feldmitte auf (Obergurt S12: 192 kN > N_knick 191,6 kN) und ist mit dem Lastslider (bis −200 kN) reproduzierbar.

![Knickfall](docs/trackA_knicken.png)
*Überlast 120 kN in Feldmitte: S12 und S13 überschreiten N_knick (Überhöhung 30×).*

### 6.5 Gleichgewichtsnachweis
In jeder Laststellung wird `ΣF_Lager + ΣF_Last = 0` geprüft. In der Referenzrechnung (97 Stellungen, Δx = 0,25 m) gilt `max(|ΣF_x|, |ΣF_y|) ≈ 9·10⁻¹⁰ N` (Maximum), das entspricht relativ zur Last 2·10⁻¹⁴, also Rundungsniveau der Doppelpräzision. Wegen der großen Steifigkeiten (‖K‖ ≈ 10⁸ N/m) liegt der Absolutwert nahe an der 1e-9-N-Marke des Showcase-Stresstests; die C#-Werte können in den letzten Stellen abweichen.

![Gleichgewicht](docs/trackA_gleichgewicht.png)

Der Button **„Bericht exportieren (.md)“** erzeugt dieselbe Messreihe (Δx = 0,5 m) direkt aus der C#-Engine als Markdown-Tabelle inkl. `ΣF_x`, `ΣF_y` je Schritt und dem größten Fehler (absolut und relativ) – diese Datei kann dem Bericht als Anhang beigelegt werden.

---

## 7. Tests (`dotnet test`)
Symmetrie von `K_e`, Dreieck (Reaktionen, Verschiebung, Vorzeichen), Zugstab, **Ausleger** (Reaktionen/Diagonale), **Singularität** (`InvalidOperationException`), `Transform2D` (Y-Flip, isotrop, Rücktransformation), **Kran-Topologie** (18/33, statisch bestimmt), Gleichgewicht für alle Laststellungen, Hebelgesetz der Lagerkräfte, Lastinterpolation, Euler-Knicklast (≈ 191,6 kN), Knicken erst bei Überlast, Berichtsexport (25 Zeilen, Gleichgewicht).

![Tests](docs/tests.png)

## 8. Quelle
Verwendete KI: Claude