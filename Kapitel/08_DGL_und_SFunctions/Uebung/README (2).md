# Aufgabenblatt 08 – S-Function-Architektur, RK4-Solver & Anti-Windup

**Lehrveranstaltung:** Systemsimulation / Digitaler Zwilling – FH OÖ Campus Wels
**Bearbeitung:** Stufe 1 (Basisaufgabe) + **Stufe 2 – Track A (Industrie)**: Verfahrensvergleich Euler/Heun/RK4 & elektro-thermischer Servomotor
**Team:** _⟨Name 1⟩_, _⟨Name 2⟩_

---

## Inhaltsverzeichnis

1. [Überblick & Projektstruktur](#1-überblick--projektstruktur)
2. [Build, Start & Tests](#2-build-start--tests)
3. [Stufe 1 – Basisaufgabe](#3-stufe-1--basisaufgabe)
4. [Stufe 2 – Track A](#4-stufe-2--track-a-industrie)
5. [Antworten auf die Leitfragen der Code-Defense](#5-antworten-auf-die-leitfragen-der-code-defense)
6. [Designentscheidungen & Hinweise](#6-designentscheidungen--hinweise)

---

## 1. Überblick & Projektstruktur

Die Lösung erweitert die Vorlage `SFunctionSimulation.sln`. Alle Modelle sind als **S-Function** (`ISFunction`: `ComputeDerivatives`, `ComputeOutputs`) gekapselt. Alle Integratoren sind **seiteneffektfrei**: Sie verändern den übergebenen Zustand `x` nicht, sondern liefern ein neues Array `x_{k+1}`.

```
Vorlage/
├── SFunctionSimulation.sln
├── README.md                          ← dieser Bericht
├── docs/img/                          ← Abbildungen des Berichts (aus dem Code erzeugt)
├── SFunctionSimulation/
│   ├── Core/
│   │   ├── ISFunction.cs              (Vorlage)
│   │   └── ContinuousState.cs         (Vorlage)
│   ├── Solvers/
│   │   ├── EulerExplicitSolver.cs     NEU  Aufgabe 1.1 – Euler RK1
│   │   ├── HeunSolver.cs              NEU  Track A.1  – Heun RK2
│   │   ├── RungeKutta4Solver.cs       (Vorlage) RK4
│   │   └── SolverMethod.cs            NEU  Enum + OdeSolver.Step(...) für die Solver-Auswahl
│   ├── Models/
│   │   ├── PidController.cs           NEU  Aufgabe 1.2 – PID + Sättigung + Clamping
│   │   ├── DCMotorWithAntiWindup.cs   GEÄNDERT – nutzt PidController (4 Zustände)
│   │   ├── ThermalServoMotor.cs       NEU  Track A.2/A.3 – 5 Zustände, R_A(T), Derating
│   │   └── DCMotorOpenLoop.cs         NEU  ungeregelter Motor (Stabilitäts-/Referenzfall)
│   ├── Simulation/
│   │   ├── SimulationRunner.cs        NEU  Fixed-Step-Simulator inkl. Divergenzerkennung
│   │   ├── LoadProfile.cs             NEU  stückweise konstante (Mehrstufen-)Lastprofile
│   │   ├── Scenarios.cs               NEU  gemeinsame Szenarien für UI und Tests
│   │   └── SolverBenchmark.cs         NEU  Fehler ‖θ_h − θ_ref‖∞, Konvergenzordnung, Tabelle
│   ├── Visualization/
│   │   └── PlotBuilder.cs             NEU  alle ScottPlot-5-Diagramme (UI-unabhängig)
│   ├── MainWindow.xaml(.cs)           GEÄNDERT – 3 Tabs, Solver-/Schrittweitenwahl
│   └── App.xaml(.cs)                  (Vorlage)
└── SFunctionSimulation.Tests/
    ├── SFunctionTests.cs              3 Vorlagen-Tests + TestEulerExplicitInstabilityAndStabilityLimit
    ├── PidControllerTests.cs          NEU  6 Tests zur PID-Kapselung & Clamping
    └── TrackATests.cs                 NEU  10 Tests zu Heun/RK4-Ordnung, Thermik & Derating
```

### Oberfläche (WPF)

| Bereich | Inhalt |
| :--- | :--- |
| **Kopfleiste** (global) | Integrator `Euler RK1` / `Heun RK2` / `Runge-Kutta RK4`, Schrittweite h ∈ {0,5; 1; 2; 5; 10; 25; 40; 50; 55} ms, „Simulation starten“ |
| **Tab „Stufe 1“** | θ(t) **MIT** (blau, durchgezogen) und **OHNE** Anti-Windup (rot, gestrichelt) im selben Diagramm; u_A(t) und x_i(t) beider Varianten; Kennwerte und Winkelfehler gegenüber der RK4-Referenz |
| **Tab „Track A: Elektro-thermisch“** | θ(t), u_A(t) mit ±u_max(T_Cu), i_A(t) mit M_Last(t), T_Cu(t) mit/ohne Derating; Checkboxen für Anti-Windup und Derating, Lastfaktor |
| **Tab „Track A: Solver-Vergleich & Stabilität“** | doppelt-logarithmisches Konvergenzdiagramm + Benchmark-Tabelle (3 Szenarien wählbar); Leerlauf-Sprungantwort mit allen drei Verfahren bei der gewählten Schrittweite (Live-Stresstest) |

---

## 2. Build, Start & Tests

Voraussetzung: Windows, .NET 8 SDK (WPF). Keine zusätzlichen NuGet-Pakete außer den bereits in der Vorlage referenzierten (`ScottPlot.WPF 5.0.39`, MSTest).

```bash
dotnet build SFunctionSimulation.sln
```

```bash
dotnet run --project SFunctionSimulation
```

```bash
dotnet test SFunctionSimulation.sln
```

Ergebnis von `dotnet test`: **20 von 20 Tests bestanden**.

| Testklasse | Test | Nachweis |
| :--- | :--- | :--- |
| `SFunctionTests` | `TestHarmonicOscillatorEnergyConservationRK4` | RK4: rel. Energiefehler < 10⁻⁴ über 1000 Schritte |
| | `TestDCMotorIdleSpeedStage1Verification` | ω(8 s) = 199,989 rad/s, Abweichung 0,0054 % < 0,02 % |
| | `TestAntiWindupClampingHaltsIntegrator` | \|x_i\| ohne AW > 5 × \|x_i\| mit AW |
| | **`TestEulerExplicitInstabilityAndStabilityLimit`** (neu) | Euler: Energie wächst exakt um (1 + ω₀²h²)^N ≈ 2,1·10⁴; Motor: Euler divergiert bei 55 ms, stabil bei 45 ms; RK4 bei 55 ms → 200 rad/s |
| `PidControllerTests` | `TestComputeControlSaturatesOutput` | u_raw, Sättigung |
| | `TestClampingFreezesOnlyWhenSaturatedAndSameSign` | alle Fälle der Clamping-Bedingung inkl. Reversibilität |
| | `TestWithoutAntiWindupAlwaysIntegrates` | ohne AW wird immer integriert |
| | `TestExplicitLimitsOverrideNominalLimits` | Derating-Grenzen ohne Seiteneffekt auf `UMax` |
| | `TestRefactoredMotorMatchesOriginalInlineLaw` | 4000 Zufallszustände: Refactoring **bitgenau** identisch zur Vorlage |
| | `TestIntegratorResumesImmediatelyAfterSaturation` | Integrator friert ein **und** läuft danach sofort wieder an |
| `TrackATests` | `TestHeunSolverSingleStepMatchesFormula` | Stabilitätsfunktionen R(z) von Euler, Heun, RK4 exakt |
| | `TestSolversHaveNoSideEffectsOnInputState` | kein Solver verändert `x` |
| | `TestExperimentalConvergenceOrders` | p_exp = 1 / 2 / 4 (± 0,2) bei h ∈ {0,5; 2; 10} ms |
| | `TestArmatureResistanceAndDeratingCurve` | R_A(T), u_max(T) an allen Stützstellen |
| | `TestThermalCoolingMatchesAnalyticSolution` | Abkühlung T(t) = 20 + 80·e^(−t/3 s), Fehler < 10⁻⁹ K |
| | `TestSteadyStateTemperatureFormula` | stationäre Temperatur (Fixpunkt der thermischen DGL) |
| | **`TestThermalDeratingUnderContinuousLoad`** | Dauerlast 0,5 Nm: T_Cu > 80 °C, \|u_A\| ≤ u_max(T_Cu) ∀t, dx_i/dt = 0 an der **reduzierten** Grenze, x_i ohne AW > 3 × mit AW, Derating senkt T_max |
| | `TestIntegratorBoundedUnderPermanentDeratedSaturation` | Dauersättigung: x_i mit AW = 0, ohne AW > 1000 |
| | `TestThermalModelMatchesStage1ModelAtConstantTemperature` | 5-Zustands-Modell bei 20 °C ≡ 4-Zustands-Modell |
| | `TestEulerStabilityLimitShrinksWithTemperature` | h_max,Euler(120 °C) ≈ 36 ms < 51 ms |

---

## 3. Stufe 1 – Basisaufgabe

### 3.1 Modell & analytische Referenz

Zustandsraummodell des Servomotors (x = [i_A, ω, θ, x_i]ᵀ):

$$L_A \frac{di_A}{dt} = u_A - R_A i_A - k_e \omega, \qquad J\frac{d\omega}{dt} = k_m i_A - d\,\omega - M_\text{Last}, \qquad \frac{d\theta}{dt} = \omega$$

**Einheitenkonsistenz:** k_m = 0,1 N·m/A und k_e = 0,1 V·s/rad sind im SI-System identisch (1 V·s = 1 N·m/A); die elektrische Leistung k_e·ω·i_A entspricht exakt der mechanischen Leistung k_m·i_A·ω – das Modell ist energetisch konsistent.

**Golden Reference:** ω∞ = k_m·u_A / (R_A·d + k_m·k_e) = 2,4 / 0,012 = **200,0 rad/s**.
Die geschlossene Lösung x(t) = A⁻¹(e^{At} − I)·b liefert ω(0,5 s) = 88,441 rad/s und ω(8 s) = 199,98915 rad/s. RK4 (h = 1 ms) reproduziert beide Werte auf **< 10⁻⁶ rad/s**; die Abweichung von 200 rad/s bei t = 8 s (0,0054 %) ist also physikalisch (Restanteil e^(−1,23·8)), nicht numerisch.

### 3.2 Aufgabe 1.1 – Expliziter Euler & Stabilitätsgrenze

```csharp
public static double[] Step(ISFunction system, double t, double[] x, double[] u, double h)
{
    double[] k1 = system.ComputeDerivatives(t, x, u);
    double[] xNext = new double[system.StateDimension];
    for (int i = 0; i < xNext.Length; i++) xNext[i] = x[i] + h * k1[i];
    return xNext;   // x bleibt unverändert
}
```

**Eigenwertanalyse.** Für den ungeregelten Motor gilt A = [[−R/L, −k_e/L], [k_m/J, −d/J]] = [[−40, −2], [20, −0,2]] mit

- λ_el = **−38,97 s⁻¹** (schnell, „steif“) und λ_mech = −1,23 s⁻¹ (≈ 1/T_m).

Mit PID-Regler (geschlossener Kreis, ungesättigt) ergeben sich λ = −28,66; −4,79 ± 12,47j; −1,96 s⁻¹.

| Verfahren | Stabilitätsfunktion R(z), z = hλ | reelles Intervall | h_max ungeregelt (λ = −38,97) | h_max geregelt, linear (ungesättigt) |
| :--- | :--- | :--- | :---: | :---: |
| Euler RK1 | 1 + z | [−2; 0] | **51,3 ms** | 53,7 ms (begrenzt durch −4,79 ± 12,47j) |
| Heun RK2 | 1 + z + z²/2 | [−2; 0] | **51,3 ms** | 69,8 ms |
| RK4 | 1 + z + z²/2 + z³/6 + z⁴/24 | [−2,785; 0] | **71,5 ms** | 97,2 ms |

Der PID-Regler verschiebt den schnellen Pol (−38,97 → −28,66 s⁻¹) und lockert dadurch die lineare Grenze. **Während der Sättigung ist der Regelkreis aber aufgetrennt** (u_A = ±24 V ist konstant), und dann bestimmt wieder der ungeregelte Eigenwert λ_el = −38,97 s⁻¹ die Stromdynamik. Für den Stufe-1-Regelkreis mit seinen langen Sättigungsphasen gilt deshalb praktisch die strengere Grenze der linken Spalte. Genau das zeigt die Messung: Heun wird im Regelkreis bei 55 ms instabil, obwohl die lineare Analyse 69,8 ms erlauben würde.

Die Aufgabenstellung rundet λ_el ≈ −40 s⁻¹ und kommt so auf h_max,Euler ≈ 50 ms; exakt sind es 2/38,97 = 51,3 ms.

**Messung** (Simulation, Divergenz = |x| > 10⁶ oder NaN):

| h | Euler (ungeregelt, 24 V) | Heun (ungeregelt) | RK4 (ungeregelt) | Euler (geregelt, Stufe 1) | RK4 (geregelt) |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 10 ms | stabil, ω → 199,99 | stabil | stabil | stabil, ‖e‖∞ = 3,4 rad | stabil, ‖e‖∞ = 0,047 rad |
| 25 ms | stabil (gedämpfte Schwingung) | stabil | stabil | stabil, ‖e‖∞ = 8,6 rad | stabil, ‖e‖∞ = 0,20 rad |
| 50 ms | stabil (Faktor \|1+hλ\| = 0,95) | stabil | stabil | stabil, aber ‖e‖∞ = 23 rad | stabil, ‖e‖∞ = 0,49 rad |
| **55 ms** | **divergiert** (t = 4,7 s) | **divergiert** (t = 4,3 s) | **stabil**, ω → 199,99 | **divergiert** | **stabil**, ‖e‖∞ = 5,7 rad |
| 70 ms | divergiert (t = 1,5 s) | divergiert (t = 1,2 s) | stabil | divergiert | stabil |
| 75 ms | divergiert | divergiert | **divergiert** (\|hλ\| = 2,92 > 2,785) | divergiert | divergiert |

Damit sind alle theoretischen Grenzen experimentell bestätigt – auch die von RK4 (zwischen 70 und 75 ms). Im Regelkreis divergiert Heun bei 55 ms nicht formal über 10⁶, schwingt aber auf θ(6 s) ≈ 1200 rad auf (instabil); ab 70 ms wird die Divergenzschwelle erreicht.

| h = 25 ms: alle Verfahren stabil | h = 55 ms: Euler & Heun explodieren, RK4 stabil |
| :---: | :---: |
| ![Stabilität 25 ms](docs/img/stabilitaet_h25ms.png) | ![Stabilität 55 ms](docs/img/stabilitaet_h55ms.png) |

**Interpretation.** Der Euler-Schritt multipliziert den schnellen elektrischen Mode pro Schritt mit (1 + hλ_el). Für h = 55 ms ist 1 + 0,055·(−38,97) = −1,143: Der Fehler wechselt jeden Schritt das Vorzeichen (Zick-Zack in der Abbildung) und wächst um 14,3 % pro Schritt – nach 145 Schritten (8 s) um den Faktor 2,6·10⁸. Bemerkenswert: Die eigentlich interessante mechanische Zeitkonstante (≈ 0,8 s) würde h = 55 ms problemlos erlauben; die Schrittweite wird allein durch den **schnellen, für die Lageregelung kaum relevanten** elektrischen Pol begrenzt (Steifigkeit). Im geregelten Fall begrenzt die Sättigung ±24 V die Divergenz teilweise; ab 55 ms entsteht dennoch eine aufklingende Schwingung.

### 3.3 Aufgabe 1.2 – Klasse `PidController`

Der Regler ist **zustandslos**: Der Integratorzustand x_i ist ein kontinuierlicher Zustand des S-Function-Blocks (x[3]) und wird vom Solver integriert. Dadurch darf `ComputeControl` in jeder RK-Zwischenstufe aufgerufen werden, ohne Zustand zu verfälschen – eine zentrale Voraussetzung für ein korrektes RK4.

```csharp
public void ComputeControl(double e, double eDot, double xi, out double uSat, out double uRaw)
{
    uRaw = Kp * e + Ki * xi + Kd * eDot;
    uSat = Math.Clamp(uRaw, UMin, UMax);
}

public double ComputeIntegratorDerivative(double e, double uRaw, double uMin, double uMax)
{
    if (AntiWindupEnabled && IsSaturated(uRaw, uMin, uMax) && e * uRaw > 0.0)
        return 0.0;   // Clamping: Integrator einfrieren
    return e;         // sonst normal integrieren (auch wenn der Fehler AUS der Sättigung führt)
}
```

Zusätzlich gibt es Überladungen mit **expliziten Grenzen** (`uMin`, `uMax`), die das thermische Derating in Track A nutzt, ohne die Eigenschaften `UMin`/`UMax` zu verändern. `DCMotorWithAntiWindup` delegiert an eine `PidController`-Instanz (`Pid`); die bisherigen Eigenschaften `Kp`, `Ki`, `Kd`, `UMin`, `UMax`, `AntiWindupEnabled` leiten weiter, damit Vorlage und Tests unverändert funktionieren. Der Test `TestRefactoredMotorMatchesOriginalInlineLaw` belegt mit 4000 Zufallszuständen, dass das Refactoring **bitgenau** dieselben Ableitungen liefert wie der ursprüngliche Inline-Code.

### 3.4 Aufgabe 1.3 – MIT vs. OHNE Anti-Windup im selben Diagramm

`RunSimulation()` berechnet bei jedem Klick **beide** Konfigurationen und zeichnet sie übereinander (blau durchgezogen = Clamping, rot gestrichelt = ohne Anti-Windup). Zusätzlich wird die RK4-Referenz (h = 0,05 ms) gerechnet und der maximale Winkelfehler angezeigt.

![Stufe 1 – Position](docs/img/stufe1_position.png)
![Stufe 1 – Aktor](docs/img/stufe1_aktor.png)

*Szenario der Vorlage: w = 10 rad, M_Last = 2,5 Nm von 1,5 s bis 2,3 s (gelb), RK4, h = 0,5 ms, 6 s Simulationsdauer.*

| Kennwert (RK4, h = 0,5 ms) | M = 2,5 Nm, MIT AW | M = 2,5 Nm, OHNE AW | M = 1,1 Nm, MIT AW | M = 1,1 Nm, OHNE AW |
| :--- | :---: | :---: | :---: | :---: |
| max. \|x_i\| | **0,62** | 130,2 | **0,28** | 2,22 |
| x_i bei Lastende (2,3 s) | 0,03 | 20,2 | 0,04 | 1,90 |
| max. θ nach Lastwegfall | 31,2 rad | 175,0 rad | 11,04 rad | 14,75 rad |
| Überschwingen bezogen auf w | 212 % | 1650 % | **10,4 %** | 47,5 % |
| letzter Austritt aus ±2 %-Band | 5,77 s | > 6 s (θ(6 s) = 99,4 rad) | **2,72 s** | 3,92 s |

**Beobachtungen.**

- **Physikalische Einordnung der Vorlagen-Last:** Das maximale Moment des Motors ist k_m·u_max/R_A = 0,1·24/2 = **1,2 Nm** (im Stillstand). Die Vorlagen-Last 2,5 Nm übersteigt das um mehr als das Doppelte: Der Motor wird während der Störung auf θ ≈ −86 rad **zurückgedreht** (in beiden Varianten gleich, weil u_A = 24 V gesättigt ist). Deshalb wurde die Simulationsdauer auf 6 s (einstellbar) erhöht, damit man das Ausregeln nach der Störung sieht.
- **Ohne Anti-Windup** integriert x_i den riesigen Fehler (bis ≈ 96 rad) während der gesamten Sättigungsphase auf (x_i → 130). Nach Lastwegfall „entlädt“ sich der Integrator: θ schießt auf 175 rad, die Stellgröße bleibt noch Sekunden lang an der falschen Grenze – das System ist nach 6 s weit vom Sollwert entfernt.
- **Mit Clamping** bleibt x_i während der Sättigung auf einer **horizontalen Linie** eingefroren (0,03). Die Achse regelt nach Lastwegfall mit einem durch die Sättigung bedingten Überschwinger aus und ist bei 5,8 s eingeschwungen.
- Mit einer realistischen Last unterhalb des Maximalmoments (1,1 Nm) zeigt sich das klassische Bild: Überschwingen 10 % statt 48 %, Einschwingzeit 2,7 s statt 3,9 s.

### 3.5 Aufgabe 1.4 – Unit-Tests

Alle drei Vorlagen-Tests sowie der neue Test `TestEulerExplicitInstabilityAndStabilityLimit` sind grün (siehe [Abschnitt 2](#2-build-start--tests)). Der neue Test prüft:

1. **Ungedämpfter Oszillator** (ω₀ = 10 rad/s, h = 10 ms, 1000 Schritte): Euler multipliziert die Energie pro Schritt mit |1 + jω₀h|² = 1 + ω₀²h² = 1,01; der gemessene Wachstumsfaktor stimmt mit (1,01)¹⁰⁰⁰ ≈ 2,1·10⁴ auf 10⁻⁹ relativ überein. RK4 erhält die Energie (< 10⁻⁴).
2. **Steifer Servomotor**: Eigenwert λ_el = −38,97 s⁻¹ ⇒ h_max = 51,3 ms. Bei h = 55 ms divergiert Euler, RK4 konvergiert auf 200 ± 0,2 rad/s; bei h = 45 ms bleibt auch Euler stabil.

---

## 4. Stufe 2 – Track A (Industrie)

### 4.1 Arbeitspaket A.1 – Verfahren von Heun (RK2) & Solver-Auswahl

```csharp
double[] k1 = system.ComputeDerivatives(t, x, u);                  // Steigung am Anfang
for (int i = 0; i < n; i++) xPred[i] = x[i] + h * k1[i];           // Euler-Prädiktor
double[] k2 = system.ComputeDerivatives(t + h, xPred, u);          // Steigung am Ende
for (int i = 0; i < n; i++) xNext[i] = x[i] + 0.5 * h * (k1[i] + k2[i]);  // Trapez-Korrektor
```

Die drei Verfahren sind über `SolverMethod` + `OdeSolver.Step(method, …)` austauschbar. Im UI werden Integrator und Schrittweite (0,5 … 55 ms) in der Kopfleiste gewählt; in beiden Simulations-Tabs wird automatisch ‖θ_h − θ_ref‖∞ gegenüber einer RK4-Referenz mit **h_ref = 0,05 ms** angezeigt.

### 4.2 Arbeitspaket A.2 – Elektro-thermisches 5-Zustands-Modell

x = [i_A, ω, θ, x_i, **T_Cu**]ᵀ, T_Cu(0) = T_Amb = 20 °C (`Models/ThermalServoMotor.cs`):

$$R_A(T_\text{Cu}) = R_{A,20}\,\bigl(1 + \alpha_\text{Cu}(T_\text{Cu} - 20\,^\circ\text{C})\bigr),\quad R_{A,20} = 2\,\Omega,\ \alpha_\text{Cu} = 0{,}00393\,\text{K}^{-1}$$

$$L_A \frac{di_A}{dt} = u_A - R_A(T_\text{Cu})\,i_A - k_e\omega, \qquad C_\text{th}\frac{dT_\text{Cu}}{dt} = \underbrace{R_A(T_\text{Cu})\,i_A^2}_{P_V} - \frac{T_\text{Cu} - T_\text{Amb}}{R_\text{th}}$$

mit C_th = 1,5 J/K und R_th = 2,0 K/W ⇒ thermische Zeitkonstante τ_th = R_th·C_th = **3 s**. Die elektromechanischen Gleichungen bleiben unverändert.

**Thermische Validierung gegen analytische Lösungen:**

- **Abkühlung** ohne Strom ab 100 °C: T(t) = 20 + 80·e^(−t/3 s). RK4 trifft z. B. T(4 s) = 41,0878 °C mit einem Fehler < 10⁻⁹ K (Test `TestThermalCoolingMatchesAnalyticSolution`).
- **Stationäre Temperatur** bei konstantem Strom (Fixpunkt dT/dt = 0, berücksichtigt R_A(T)):
  T∞ = (T_Amb + R_th·R_A20·i²·(1 − 20α)) / (1 − R_th·R_A20·α·i²).
  Für i = 4 A ist T∞ = 105,5 °C, für i = 5,5 A bereits **250,7 °C**. Der positive Temperaturkoeffizient wirkt als Mitkopplung (höhere Temperatur ⇒ höherer Widerstand ⇒ mehr Verluste); für R_th·R_A20·α·i² ≥ 1 (i ≥ 8 A Dauerstrom) gäbe es keinen Gleichgewichtspunkt mehr (thermisches Durchgehen). Ein Übertemperaturschutz ist also zwingend.
- Bei T_Cu = 20 °C sind die ersten vier Ableitungen identisch zum Stufe-1-Modell (Test `TestThermalModelMatchesStage1ModelAtConstantTemperature`).

### 4.3 Arbeitspaket A.3 – Thermisches Derating & Mehrstufen-Lastprofil

$$u_\max(T_\text{Cu}) = \begin{cases} 24\,\text{V} & T_\text{Cu} \le 80\,^\circ\text{C} \\ 24\,\text{V} - 0{,}3\,\tfrac{\text{V}}{\text{K}}\,(T_\text{Cu} - 80\,^\circ\text{C}) & 80 < T_\text{Cu} < 120\,^\circ\text{C} \\ 12\,\text{V} & T_\text{Cu} \ge 120\,^\circ\text{C} \end{cases}, \qquad u_A \in [-u_\max, +u_\max]$$

Die Grenze wird **in jeder Auswertung von `ComputeDerivatives`** (also auch in jeder RK-Zwischenstufe) aus dem aktuellen Zustand T_Cu berechnet und **direkt an den `PidController`** übergeben – sowohl an die Sättigung als auch an das Clamping-Kriterium. Das Anti-Windup reagiert damit ohne Verzögerung auf die reduzierte Sättigungsgrenze.

**Szenario „CNC-Vorschubachse“** (w = 5 rad, Lastprofil in `LoadProfile.TrackAMultiStage`):

| Phase | Zeit | M_Last | Bedeutung |
| :--- | :--- | :---: | :--- |
| Positionierfahrt | 0 … 0,5 s | 0 | Eilgang auf 5 rad |
| Schruppen | 0,5 … 1,5 s | 0,40 Nm | i_A ≈ 4 A |
| Vollschnitt | 1,5 … 3,0 s | 0,55 Nm | i_A ≈ 5,5 A ⇒ T_Cu > 80 °C, Derating |
| Schlichten | ab 3,0 s | 0,10 Nm | Abkühlen, Derating wird zurückgenommen |

| Drehwinkel θ(t) | Stellspannung u_A(t) und ±u_max(T_Cu) |
| :---: | :---: |
| ![θ](docs/img/trackA_winkel.png) | ![u](docs/img/trackA_spannung.png) |
| **Ankerstrom i_A(t) und Lastmoment** | **Wicklungstemperatur T_Cu(t)** |
| ![i](docs/img/trackA_strom.png) | ![T](docs/img/trackA_temperatur.png) |

*RK4, h = 0,5 ms. In θ(t): blau = Clamping, rot gestrichelt = ohne Anti-Windup (jeweils mit Derating). In T_Cu(t): grau gestrichelt = ohne Derating.*

| Konfiguration (RK4, h = 0,5 ms) | T_Cu,max | erstmals > 80 °C | min. u_max | max. \|θ − w\| (t > 0,6 s) | θ(4 s) | max. \|x_i\| |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **Clamping + Derating** | **118,1 °C** (t = 3,15 s) | 1,26 s | 12,6 V | **1,05 rad** | 5,23 rad | **0,56** |
| ohne AW, mit Derating | 123,6 °C | 0,61 s | 12,0 V | 8,67 rad | 13,54 rad | 7,94 |
| Clamping, ohne Derating | 121,4 °C | 1,26 s | 24 V | 0,95 rad | 5,18 rad | 0,58 |
| ohne AW, ohne Derating | 137,4 °C | 0,61 s | 24 V | 1,05 rad | 5,20 rad | 0,82 |

**Diskussion.**

1. **Erwärmung:** Die Positionierfahrt treibt i_A in die Sättigung (≈ ±11 A, P_V bis 290 W ⇒ dT/dt ≈ 190 K/s) – die Wicklung springt in 0,5 s auf ≈ 65 °C. Unter der Vollschnittlast (5,5 A) würde sie stationär 250 °C erreichen; der Anstieg wird nur durch die Zeitkonstante von 3 s und das Ende der Lastphase begrenzt.
2. **Derating:** Ab 80 °C sinkt u_max linear (Abbildung u_A). Gegen Ende des Vollschnitts (≈ 2,5 … 3,1 s) liegt u_A **auf** der fallenden Grenze. Derating begrenzt die Spitzentemperatur auf 118,1 °C < T_crit, ohne Derating werden 121,4 °C erreicht. Der Preis ist ein kleiner Positionsverlust (θ sinkt bis auf ≈ 4,3 rad, weil 12,6 V bei 2,77 Ω nur noch ≈ 4,5 A ≙ 0,45 Nm < 0,55 Nm liefern). Nach dem Lastwechsel bei 3 s kühlt die Wicklung ab und u_max steigt wieder.
3. **Wechselwirkung Derating ↔ Windup (zentrales Ergebnis):** Ohne Derating ist der Windup in diesem Szenario harmlos (max. \|θ − w\| = 1,05 rad), weil die 24 V fast nie dauerhaft gesättigt sind. **Erst die reduzierte Grenze führt zu langen Sättigungsphasen**: Ohne Anti-Windup integriert x_i dann auf 7,9 auf, die Achse verliert die Position (θ schwingt zwischen −3,7 und 13,5 rad) und die Wicklung wird durch die Ausgleichsbewegungen zusätzlich auf 123,6 °C erhitzt. Mit Clamping bleibt x_i < 0,6 und die Achse hält den Sollwert auf ±1 rad. Derating ohne Anti-Windup wäre also **kontraproduktiv** – beide Maßnahmen gehören zusammen.

### 4.4 Arbeitspaket A.4 – Verfahrensvergleich, Konvergenzordnung & Stabilität

Fehlermaß: maximaler globaler Winkelfehler ‖θ_h − θ_ref‖∞ auf dem gemeinsamen Zeitgitter (0 … 4 s) gegenüber RK4 mit h_ref = 0,05 ms. Die experimentelle Ordnung ist p_exp = log(e_i/e_{i−1}) / log(h_i/h_{i−1}).

#### a) Glattes Szenario (5 Zustände, w = 0,5 rad, keine Last ⇒ |u_raw| ≤ 7,5 V, keine Sättigung)

| Verfahren | h = 0,5 ms | h = 1 ms | h = 2 ms | h = 5 ms | h = 10 ms | p_exp (0,5 → 10 ms) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| Euler RK1 | 2,25·10⁻³ | 4,53·10⁻³ | 9,17·10⁻³ | 2,38·10⁻² | 5,05·10⁻² | **1,04** |
| Heun RK2 | 4,35·10⁻⁶ | 1,74·10⁻⁵ | 6,97·10⁻⁵ | 4,38·10⁻⁴ | 1,76·10⁻³ | **2,00** |
| RK4 | 2,39·10⁻¹¹ | 3,86·10⁻¹⁰ | 6,30·10⁻⁹ | 2,61·10⁻⁷ | 4,61·10⁻⁶ | **4,06** |

![Konvergenz glatt](docs/img/konvergenz_glatt.png)

Die theoretischen Ordnungen **p = 1, 2, 4** werden exakt bestätigt. **Effizienz:** Für einen Fehler von ≈ 5·10⁻⁶ rad braucht RK4 bei h = 10 ms 1600 Funktionsauswertungen; Heun bräuchte (Extrapolation mit p = 2) h ≈ 0,5 ms ⇒ 16 000 Auswertungen, Euler (p = 1) h ≈ 1 µs ⇒ 4·10⁶ Auswertungen. RK4 ist trotz vierfachem Aufwand pro Schritt um Größenordnungen effizienter.

#### b) Track-A-Szenario (Clamping + Derating, Mehrstufenlast)

| Verfahren | h = 0,5 ms | h = 1 ms | h = 2 ms | h = 5 ms | h = 10 ms | p_exp (0,5 → 10 ms) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| Euler RK1 | 1,00·10⁻¹ | 2,06·10⁻¹ | 4,51·10⁻¹ | 1,40 | 4,35 | 1,26 |
| Heun RK2 | 3,07·10⁻³ | 9,12·10⁻³ | 1,68·10⁻² | 2,28·10⁻² | 3,91·10⁻² | 0,85 |
| RK4 | 5,70·10⁻⁴ | 1,05·10⁻³ | 6,55·10⁻³ | 3,44·10⁻³ | 4,68·10⁻² | 1,47 (unregelmäßig) |

![Konvergenz Track A](docs/img/konvergenz_trackA.png)

**Ordnungsreduktion:** Mit Sättigung, Clamping und Derating ist die rechte Seite f(t, x, u) **nicht mehr glatt**: `Math.Clamp` hat Knicke, das Clamping-Kriterium schaltet dx_i/dt **unstetig** zwischen 0 und e um, und u_max(T) hat Knicke bei 80 °C und 120 °C. Die Taylor-Entwicklung, auf der die Ordnungsaussage beruht, gilt über diese Schaltpunkte hinweg nicht; jeder Schritt, der einen Schaltpunkt überdeckt, erzeugt einen lokalen Fehler O(h) bzw. O(h²) statt O(h⁵). Für Heun und RK4 fällt die beobachtbare Ordnung daher auf ≈ 1 und schwankt (je nachdem, wie zufällig die Gitterpunkte relativ zu den Schaltzeitpunkten liegen). RK4 bleibt trotzdem in jedem Fall mindestens so genau wie Heun und deutlich genauer als Euler. Gegenmaßnahmen in der Praxis: Ereignisdetektion (Zero-Crossing-Detection wie in Simulink) mit Schrittweitenanpassung an den Schaltpunkten oder ein glattes Anti-Windup (Back-Calculation). Das Stufe-1-Szenario zeigt dasselbe Verhalten (Tab „Solver-Vergleich“, Szenario 3).

#### c) Stabilitätsdiskussion

- Die Euler-Grenze 51,3 ms (ungeregelt) bzw. 53,7 ms (geregelt) wird **ausschließlich durch den elektrischen Eigenwert** bestimmt; alle Zeitkonstanten, die die Lageregelung interessieren, sind 20 … 40-mal langsamer. Für Genauigkeit genügen mit RK4 bereits 5 … 10 ms (Fehler < 0,05 rad im Track-A-Szenario). Mit Euler müsste man für dieselbe Genauigkeit h ≪ 1 ms wählen.
- **Temperaturabhängigkeit:** Mit R_A(T) wächst |λ_el| ≈ R_A(T)/L_A. Bei 120 °C ist R_A = 2,79 Ω, λ_el ≈ −55 s⁻¹ und h_max,Euler ≈ **36 ms** (Test `TestEulerStabilityLimitShrinksWithTemperature`). In der Simulation divergiert Euler im thermischen Modell deshalb schon bei **h = 40 ms**, während er im kalten Stufe-1-Modell dort noch stabil ist. Eine Schrittweite, die „kalt“ getestet wurde, kann im heißen Betrieb instabil werden – ein Argument für Sicherheitsreserve oder ein A-stabiles (implizites) Verfahren.
- **Heun** hat auf der reellen Achse dasselbe Stabilitätsintervall wie Euler ([−2; 0]) und divergiert ebenfalls bei 55 ms; er ist genauer, aber für den reellen elektrischen Pol nicht stabiler. **RK4** hat das größere Intervall [−2,785; 0] und ist bis ≈ 71 ms stabil (gemessen: stabil bei 70 ms, divergent bei 75 ms).
- **Sättigung schaltet die Dynamik um:** Im linearen Regelkreis wären Heun bis 69,8 ms und RK4 bis 97,2 ms stabil. In der Sättigung ist der Kreis jedoch offen, dann gelten die Grenzen des ungeregelten Motors (51,3 bzw. 71,5 ms). Die Schrittweite muss daher für den **ungünstigsten Betriebszustand** ausgelegt werden (gesättigt **und** heiß).
- **Stabil ≠ genau:** RK4 ist bei h = 55 ms zwar stabil, der Winkelfehler im geregelten Kreis beträgt aber 5,7 rad. Sinnvoll ist h ≤ 10 ms.

---

## 5. Antworten auf die Leitfragen der Code-Defense

1. **Windup-Verhalten im Diagramm:** Im unteren Diagramm von Tab „Stufe 1“ (rechte Achse) bleibt x_i **mit** Clamping während der Sättigung auf einer horizontalen Linie (0,03), **ohne** Anti-Windup steigt er auf 130.
2. **Reversibilität des Clamping:** Das Kriterium e·u_raw > 0 ist eine reine Funktion des aktuellen Zustands, ohne Gedächtnis. Sobald der Fehler das Vorzeichen wechselt oder u_raw die Grenze unterschreitet, gilt in derselben Funktionsauswertung wieder dx_i/dt = e (Tests `TestClampingFreezesOnlyWhenSaturatedAndSameSign`, `TestIntegratorResumesImmediatelyAfterSaturation`).
3. **Echtes RK4:** `RungeKutta4Solver.Step` wertet `ComputeDerivatives` viermal aus (k₁ … k₄); der Test `TestHeunSolverSingleStepMatchesFormula` prüft die Stabilitätsfunktion 1 + z + z²/2 + z³/6 + z⁴/24 exakt, die Konvergenzordnung 4,06 ist gemessen. Live-Stresstest: Schrittweite in der Kopfleiste von 0,5 ms auf 55 ms stellen ⇒ unteres Diagramm im Tab „Solver-Vergleich“: Euler und Heun explodieren, RK4 bleibt bei 200 rad/s.
4. **Physikalische Konsistenz:** k_m [N·m/A] = k_e [V·s/rad] (SI-identisch), Leistungsbilanz k_e·ω·i_A = k_m·i_A·ω; ω∞ = 200 rad/s und die exakte Sprungantwort werden auf < 10⁻⁶ reproduziert; Thermik gegen exakte Abkühlkurve validiert.

---

## 6. Designentscheidungen & Hinweise

- **Eingänge während eines Schritts (Zero-Order-Hold):** Wie in der Vorlage wird u über einen Integrationsschritt konstant gehalten (u(t_k + h/2) = u(t_k)). Das entspricht einem abtastenden Steuergerät bzw. Simulink-Fixed-Step mit diskreten Eingängen. Alle Lastsprünge liegen auf Gitterpunkten aller untersuchten Schrittweiten (Vielfache von 0,05 ms), daher lösen alle Verfahren dasselbe Anfangswertproblem und die Fehlervergleiche sind fair. Gitterzeiten werden als t_k = k·h berechnet (keine Rundungsfehler-Akkumulation durch t += h).
- **Divergenzerkennung:** `SimulationRunner` bricht ab, wenn ein Zustand NaN/∞ oder betragsmäßig > 10⁶ wird; der Abbruchzeitpunkt wird im Plot und in der Statuszeile angezeigt (statt dass ScottPlot an Unendlich-Werten scheitert).
- **Zahleneingabe:** Die Vorlage nutzte `double.TryParse` mit der aktuellen Kultur; unter de-AT wird „10.0“ dabei als **100** gelesen (der Punkt ist dort Tausendertrennzeichen). Die Eingabefelder akzeptieren jetzt „10,0“ und „10.0“.
- **UI-unabhängige Plots:** `PlotBuilder` arbeitet auf `ScottPlot.Plot`. Die WPF-Controls rufen nur `PlotBuilder.X(control.Plot, …)` und `Refresh()` auf. Dadurch sind die Diagramme auch ohne Fenster erzeugbar (so entstanden die Abbildungen in `docs/img`).
- **Eine Quelle der Wahrheit:** `Scenarios` und `LoadProfile` werden von Oberfläche, Benchmark und Unit-Tests gemeinsam genutzt. Die Zahlen im Bericht stimmen daher mit dem überein, was die App anzeigt.
