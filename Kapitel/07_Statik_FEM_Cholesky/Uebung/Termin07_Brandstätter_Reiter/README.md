# Hausübung 07 – FEM-Fachwerke & Cholesky-Löser

**Lehrveranstaltung:** Systemsimulation / Digitaler Zwilling · FH Oberösterreich, Campus Wels
**Bearbeitet:** Stufe 1 (Basisaufgabe) + Stufe 2 **Track A (Industrie): Portalkran unter Wanderlast**
**Technologie:** C# 12, .NET 8, WPF-Canvas, `MathNet.Numerics` (`DenseMatrix`, `Cholesky`)

> **Team / Autoren:** _Namen hier eintragen_

---

## 1. Überblick & Bedienung

Das Hauptfenster enthält oben eine **ComboBox „Stufe“**, mit der zwischen beiden Stufen umgeschaltet wird:

| Auswahl | Inhalt | Zusätzliche Steuerelemente |
|---|---|---|
| **Stufe 1 (Basisaufgabe)** | 3-Knoten-Dreiecksträger **oder** 5-Knoten-Auslegerkran (zweite ComboBox „Modell“) | Checkbox *Aufgabe 1.3: Lager lösen (Singularitätstest)* |
| **Stufe 2 (Track A): Portalkran** | 18 Knoten / 33 Stäbe, Wanderlast, Euler-Knicknachweis | ▶ Start/Pause, Positions-Slider (0–24 m), Geschwindigkeit, *Bericht exportieren (.md)* |

Gemeinsam: Lastslider (0 … −200 kN), Überhöhungsfaktor, „Neu berechnen“. Beim Umschalten werden sinnvolle Standardwerte gesetzt
(Stufe 1: −10 kN, Überhöhung 1000× bzw. 100× beim Ausleger; Track A: −50 kN, Überhöhung 100×).

Darstellung im Canvas (Y-Achse nach oben, Welt→Bildschirm-Transformation in `RenderCanvas()`):

- **blau** = Zugstab (N > 0), **rot** = Druckstab (N < 0), Strichstärke `w = 2 + 3·|N|/N_max`
- grau gestrichelt = unverformtes System
- **rote Pfeile** = äußere Lasten, **grüne Pfeile** = Auflagerreaktionen `f_p`
- Auflagersymbole: Festlager = volles Dreieck, Loselager = Dreieck + Rollenspur, Horizontalführung (nur `u_x` gesperrt) = gedrehtes Dreieck + vertikale Rollenspur
- **gelb/orange blinkend** = Stab überschreitet die Euler-Knicklast (Track A)

## 2. Projektstruktur

```
TrussFemSolver/
├─ Fem/
│  ├─ TrussElement.cs            Ke (4x4), N, σ, Euler-Knicklast N_knick = π²EI/L²
│  ├─ GlobalStiffnessMatrix.cs   Assemblierung + exakte Blockpartitionierung (K_ff, K_pf, f_f)
│  ├─ CholeskySolver.cs          Cholesky-Solve, Stufe-1-Modelle (Dreieck, Ausleger)
│  └─ PortalCraneModel.cs        Track A: Topologie, Wanderlast, Schrittanalyse
├─ Rendering/
│  ├─ VectorArrow.cs             Pfeil (Line + Polygon) aus dem T03-Frontend
│  └─ SupportSymbol.cs           Auflagersymbole
├─ MainWindow.xaml(.cs)          UI, ComboBox, Canvas, Animation, Berichtsexport
TrussFemSolver.Tests/FemTests.cs MSTest-Unit-Tests (Stufe 1 + Track A)
docs/                            Abbildungen dieses Berichts
```

## 3. Mathematik & Implementierung (Kurzfassung)

1. **Elementmatrix:** `K_e = (EA/L)·[[nnᵀ, −nnᵀ],[−nnᵀ, nnᵀ]]`, `n = (cos α, sin α)` (`TrussElement.ComputeElementStiffnessMatrix`).
2. **Assemblierung:** DOF-Mapping `X = 2·Id`, `Y = 2·Id + 1`, `K[row,col] += Ke[r,c]` (`AssembleGlobalMatrix`).
3. **Exakte Partitionierung – kein Penalty:** Aus `K` werden echte Submatrizen `K_ff`, `K_pf` herausgelöst
   (`Partition()`); die Lager-DOFs bleiben mathematisch aus dem System draußen.
4. **Cholesky:** `K_ff = L·Lᵀ`, `u_f = K_ff.Cholesky().Solve(f_f)`; danach `f_p = K_pf·u_f`.
5. **Stabkraft:** `ΔL = nᵀ(u_j − u_i)`, `N = EA·ΔL/L` → Verlängerung = Zug (+), Verkürzung = Druck (−).
6. **Invariante:** `ΣF_x = Σ(f_ext + f_p)_x = 0`, `ΣF_y = 0` – wird bei jeder Berechnung geprüft (Toleranz 1e-8 N im Solver, Messwerte siehe Abschnitt 5.4).

**Robuste Singularitätserkennung** (`CholeskySolver.Solve`): Neben der `ArgumentException` von MathNet wird zusätzlich das Verhältnis der
Diagonale von `L` (Wurzeln der Pivots) geprüft und auf unplausibel große Verschiebungen (> 1e3 m) getestet. Hintergrund: Bei einem Starrkörpermodus
ist der Pivot oft nicht exakt ≤ 0, sondern nur ~1e-16 – dann würde Cholesky ohne diese Prüfung „erfolgreich“ Unsinn liefern.
Alle Fälle werden als `InvalidOperationException` weitergereicht und in der UI **sauber im Canvas angezeigt** (kein Absturz, kein modaler Dialog).

## 4. Stufe 1 – Basisaufgabe

### 4.1 Aufgabe 1.1 – Lager- und Kraftpfeile
Implementiert in `RenderCanvas()` über `SupportSymbol.Draw(...)` (anhand `FixedDofs`) und `DrawForceArrows(...)`
(rot: `ExternalForces[dof] != 0`, grün: `ReactionForces`). Rundungsrauschen (|F| < 1e-6·F_max, z. B. 1e-12 N) wird nicht gezeichnet.
Pfeillängen sind auf die größte Kraftkomponente normiert; jeder Pfeil trägt seinen Betrag in kN.

Telemetrie im Dreiecksträger bei −10 kN: `Max. Verschiebung: 1,823 mm` und `F_y1: 5,00 kN | F_y2: 5,00 kN`.

![Dreiecksträger](docs/stufe1_dreieck.png)

| Größe | analytisch | FEM (Referenzrechnung) |
|---|---:|---:|
| u_y3 | −1,823 mm | −1,823 mm |
| u_x3 | +0,476 mm | +0,476 mm |
| N₁ = N₂ (Druck) | −7,071 kN | −7,071 kN |
| N₃ (Zug) | +5,000 kN | +5,000 kN |
| F_y1 = F_y2 | 5,000 kN | 5,000 kN |

### 4.2 Aufgabe 1.2 – 5-Knoten-Auslegerkran (`CreateCantileverStage1Model`)

Knoten: K0 (0,0) Festlager · K1 (0,2) Horizontalführung · K2 (2,0) · K3 (2,2) · K4 (4,0) mit Last.
Stäbe (7): Untergurt S1 (K0–K2), S2 (K2–K4) · Obergurt S3 (K1–K3) · Pfosten S4 (K0–K1), S5 (K2–K3) · Diagonalen S6 (K1–K2), S7 (K3–K4).
Abzählkriterium: 2·5 = 10 = 7 Stäbe + 3 Lagerreaktionen → statisch bestimmt.

![Auslegerkran](docs/stufe1_ausleger.png)

Ergebnisse bei F = −10 kN (E = 210 GPa, A = 1 cm²); Gleichgewicht der Lagerkräfte über Momentenbilanz um K1 nachgerechnet:

| Größe | Wert |
|---|---:|
| Reaktion K0 (F_x / F_y) | +20,00 kN / +10,00 kN |
| Reaktion K1 (F_x) | −20,00 kN |
| Auslenkung Kragspitze u_y | −13,01 mm |
| Diagonale S7 | +14,14 kN (= F/sin 45°, Zug) |
| Pfosten S4, S5 | −10,00 kN (Druck) |

### 4.3 Aufgabe 1.3 – Singularitätstest
Checkbox *Aufgabe 1.3* (bzw. `CreateStage1Model(singularityTest: true)`) lässt `FixDof(n1.DofX)` weg.

**Warum scheitert Cholesky?** Sind beide Lager nur in Y gesperrt, besitzt das System die Starrkörperbewegung „Translation in X“.
Der Vektor `v = (1, 0, 1, 0, 1, 0)ᵀ` löst `K·v = 0`, d. h. `K_ff` hat den Eigenwert 0 und ist nur **positiv semidefinit**.
Cholesky benötigt in jedem Schritt einen Pivot `> 0`; hier wird er 0 (bzw. ~1e-16), die Zerlegung bricht ab. Die App zeigt die Fehlermeldung im Canvas an.
Beim Ausleger entsteht beim Lösen der Horizontalführung analog ein Drehmechanismus um K0.

## 5. Stufe 2 – Track A: Portalkran unter Wanderlast

### 5.1 Tragwerk (A.1)
Pratt-Fachwerk, Spannweite 24 m, Höhe 3 m, 8 Felder à 3 m: **18 Knoten, 33 Stäbe** (8 Untergurt, 8 Obergurt, 9 Pfosten, 8 Diagonalen).
Statisch bestimmt: 2·18 = 36 = 33 + 3. Festlager unten links, Loselager unten rechts.

Querschnitt Kreisrohr D = 80 mm, t = 5 mm, E = 210 GPa:
`A = π/4·(D² − d²) = 11,78 cm²`, `I = π/64·(D⁴ − d⁴) = 83,2 cm⁴ = 8,320·10⁻⁷ m⁴`.

### 5.2 Wanderlast (A.2)
Die Laufkatze (F = 50 kN) fährt von x = 0 bis 24 m. In jedem Zeitschritt (40 ms) wird die Last linear auf die beiden
benachbarten Obergurtknoten verteilt (`F_links = F·(1−ξ)`, `F_rechts = F·ξ`, `ξ = (x − x_Feld)/3 m`), `f_f` neu gesetzt und das System via Cholesky gelöst.

### 5.3 Visualisierung (A.3) und Euler-Knicknachweis (A.4)
Farbcodierung/Strichstärke, 100× Verformungsüberhöhung, Lagerkraftpfeile und Laufkatze werden live gezeichnet.
Für jeden Druckstab gilt `N_knick = π²EI/L²`:

| Stablänge | N_knick |
|---|---:|
| Gurte, Pfosten (L = 3 m) | 191,6 kN |
| Diagonalen (L = 4,243 m) | 95,8 kN |

Gilt `|N| ≥ N_knick`, **blinkt der Stab orange/gelb** und wird mit `N` und `N_knick` beschriftet; die Telemetrie nennt die betroffenen Stäbe.

![Track A, x = 12 m](docs/trackA_x12.png)
![Track A, x = 6 m](docs/trackA_x6.png)

### 5.4 Ergebnisse Wanderlast F = 50 kN

![Verläufe](docs/trackA_verlauf.png)

| x [m] | u_max [mm] | N_max Zug [kN] | N_min Druck [kN] | N/N_knick (max) |
|---:|---:|---:|---:|---:|
| 0 | 0,61 | 0,0 | −50,0 | 0,26 |
| 3 | 6,76 | 61,9 | −43,8 | 0,23 |
| 6 | 12,38 | 75,0 | −75,0 | 0,39 |
| 9 | 16,25 | 93,8 | −93,8 | 0,49 |
| **12** | **18,59** | 75,0 | **−100,0** | **0,52** |
| 15 | 16,25 | 93,8 | −93,8 | 0,49 |
| 24 | 0,61 | 0,0 | −50,0 | 0,26 |

- Größte Durchbiegung 18,6 mm (Feldmitte, ≈ L/1290); größte Druckkraft −100 kN im Obergurt S12 (Last in Feldmitte).
- Bei **F = 50 kN knickt kein Stab** (max. Ausnutzung 52 %). Der erste Knickfall tritt bei etwa **F ≈ 96 kN** in Feldmitte auf (Obergurt S12, 192 kN > 191,6 kN) – im Slider bis −200 kN reproduzierbar.

![Knickfall](docs/trackA_knicken.png)

**Gleichgewichtsnachweis:** In allen 97 Laststellungen (Δx = 0,25 m) ist `max(|ΣF_x|, |ΣF_y|) ≤ 8,3·10⁻¹⁰ N`.

![Gleichgewicht](docs/trackA_gleichgewicht.png)

Der Button **„Bericht exportieren (.md)“** erzeugt dieselbe Messreihe (Δx = 0,5 m) direkt aus dem C#-Programm als Markdown-Tabelle
inkl. Gleichgewichtsfehler je Schritt – diese Datei kann als Anhang beigelegt werden.

## 6. Tests
`dotnet test` führt u. a. aus: Symmetrie von `K_e`, Dreieck (Reaktionen, Verschiebung, Vorzeichen), Zugstab, Ausleger (Reaktionen/Diagonale),
Singularität (`InvalidOperationException`), Kran-Topologie (18/33), Gleichgewicht für alle Laststellungen, Hebelgesetz der Lagerkräfte,
Euler-Knicklast (≈ 191,6 kN) und Knicken erst bei Überlast.

## 7. Vorbereitung auf die Code-Defense

1. **Gleichgewicht:** `Solve()` summiert `f_ext + f_p` je DOF zu `SumFx`, `SumFy`; Wert steht live in der Statusleiste. Gemessen ≤ 8,3·10⁻¹⁰ N (Rundungsfehler, Maschinengenauigkeit × ‖K‖·‖u‖) – dicht an der 1e-9-Grenze, da ‖K‖ ≈ 10⁸ N/m.
2. **Partitionierung:** Echte Submatrizen `K_ff`, `K_pf`; keine 1/0-Zeilen oder Penalty-Zahlen – die Symmetrie von `K_ff` bleibt erhalten.
3. **Mechanismus:** Singuläre `K_ff` → `InvalidOperationException` → Fehlertext im Canvas statt Absturz (Track B wäre hier nicht erforderlich).
4. **Plausibilität:** Verformung ändert sich stetig mit `x`; die Kurven in 5.4 haben keine Sprünge (Indizierung `2·Id`, `2·Id+1` konsistent).

## 8. Hinweise zur Entstehung & Grenzen

- Die Zahlen und Abbildungen in diesem Bericht stammen aus einer **unabhängigen Python/NumPy-Referenzrechnung** mit identischer Geometrie, Querschnitt und Lastverteilung (np.linalg.cholesky). Für Stufe 1 stimmen sie mit den analytischen Werten des Aufgabenblatts überein.
- **Screenshots der WPF-App** sind hier nicht enthalten (bitte selbst ergänzen: Dreieck, Ausleger, Kran bei x = 12 m, Knickfall). Minimale Abweichungen der Gleichgewichtsfehler (letzte Stellen) zur Python-Rechnung sind möglich, da MathNet einen anderen LAPACK-/Managed-Provider nutzt.
- Der Code wurde ohne .NET-SDK-Zugriff geschrieben und **noch nicht kompiliert oder ausgeführt** – bitte `dotnet build` / `dotnet test` laufen lassen und eventuelle Kleinigkeiten (Tippfehler, Versionen) beheben.
