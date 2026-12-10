# Aufgabenblatt 09 – Diskrete Ereignissimulation (DES), Warteschlangen & Little's Gesetz

**Lehrveranstaltung:** Systemsimulation / Digitaler Zwilling – FH OÖ Campus Wels   
**Team:** Brandstätter Nora, Reiter Victoria   
**Bearbeitet:** Stufe 1 (Basisaufgabe) + Stufe 2 **Track A (Industrie): Automobil-Lackierstraße M/M/3/25 mit Priorität**   
**Plattform:** C# 12 / .NET 8 (`net8.0-windows`), WPF, ScottPlot 5 (aus der Vorlage), keine zusätzlichen NuGet-Pakete   

> Alle Zahlen in diesem Bericht stammen aus echten Läufen des abgegebenen Codes mit festen Seeds
> (Einzellauf `seed = 42`, Replikationen `seed = 42 + r · 104729`). Sie sind daher in der GUI exakt reproduzierbar.

---

## 1. Projektstruktur & geänderte Dateien

```
Vorlage/
├── DiscreteEventSimulation.sln
├── README.md                              <- dieser Bericht
├── docs/                                  <- exportierte ScottPlot-Diagramme für den Bericht
├── DiscreteEventSimulation/
│   ├── Engine/EventQueue.cs               (unverändert) FEL = PriorityQueue<SimEvent, double>
│   ├── Random/ExponentialDistribution.cs  (unverändert) Inversionsmethode
│   ├── Random/LogNormalDistribution.cs    [Aufgabe 1.2] Box-Muller implementiert
│   ├── Models/QueueSystem.cs              [Aufgabe 1.1] K = Wartepuffer + analytische Referenzen (M/M/1/K, P-K)
│   ├── Models/PaintShopSystem.cs          [Track A.1–A.3] NEU: Lackierstraße M/M/3/25, Non-preemptive Priority
│   ├── Models/PaintShopMonteCarlo.cs      [Track A.4]     NEU: 100 Replikationen via Parallel.For, 95%-CI
│   ├── Models/MmcKAnalytics.cs            [Track A]       NEU: analytische M/M/c/K-Referenz, Erlang C, Cobham
│   ├── Plotting/PaintShopCharts.cs        [Track A.4]     NEU: ScottPlot-5-Histogramm & Replikationsplot
│   ├── Plotting/PlotTheme.cs              NEU: einheitliches Dark-Theme für alle Diagramme
│   ├── MainWindow.xaml                    Tab „Stufe 1“ + Tab „Stufe 2 – Track A“
│   └── MainWindow.xaml.cs                 [Aufgabe 1.3] Parallel.For, R = 100 + Track-A-Dashboard
└── DiscreteEventSimulation.Tests/
    ├── DesTests.cs                        (Vorlage) 4 Tests
    └── HomeworkTests.cs                   NEU: 9 Tests für Stufe 1 und Track A
```

---

## 2. Stufe 1 – Basisaufgabe

### 2.1 Aufgabe 1.1 – Wartepuffer-Kapazität K & Little's Gesetz unter Blocking

**Änderung in `Models/QueueSystem.cs`:**

```csharp
// vorher: int totalInSystem = waitingQueue.Count + busyServers;
//         if (totalInSystem >= Capacity)   -> K = Gesamtsystem-Kapazität
if (waitingQueue.Count >= Capacity)        // K = reine Wartepuffer-Kapazität
{
    blockedCustomers++;                    // Einheit geht verloren
}
```

Damit ist die Systemkapazität `N = c + K`. Bei c = 1 und K = 10 entsteht also ein **M/M/1/11**-System.
(Mit der Original-Abfrage war es ein M/M/1/10, gemessen mit P_Block = 2,25 % statt 1,75 %.)
Zusätzlich zeigt das Dashboard jetzt `λ·(1 − P_Block)`, den naiven Wert `λ·W` und eine analytische
M/M/1/(1+K)-Referenz an (`QueueSystem.ComputeAnalyticalMM1K`).

**Ergebnisse (Einzellauf, T_max = 20 000 min, μ = 5/min, c = 1, seed = 42):**

| Szenario | P_Block (Sim / analytisch) | L̄ | W̄ [min] | λ_eff = N_served/T | λ(1−P_Block) | Fehler Little mit **λ_eff** | Fehler **naiv λ** |
|---|---|---|---|---|---|---|---|
| λ = 4, K = ∞ | 0 % / 0 % | 3,975 | 0,995 | 3,997 | 4,000 | 0,000 % | 0,086 % |
| λ = 4, **K = 10** | 1,75 % / 1,84 % | 3,101 | 0,790 | 3,926 | 3,930 | **0,000 %** | **1,873 %** |
| λ = 6 > μ, **K = 10** (Überlast) | 18,75 % / 18,77 % | 7,524 | 1,543 | 4,877 | 4,875 | **0,000 %** | **23,03 %** |

* **Standardfall (K = ∞):** L̄_q = 3,173 gegenüber dem analytischen Erlang-Wert L_q = ρ²/(1−ρ) = 3,20 (−0,8 %).
* **Erkenntnis:** Mit λ_eff gilt Little's Gesetz bis auf Rundung (< 0,001 %, Anforderung < 0,5 %).
  Setzt man naiv die Brutto-Ankunftsrate λ ein, überschätzt man L um den Faktor 1/(1 − P_Block).
  Der relative Fehler ist daher ≈ P_Block/(1 − P_Block): 1,9 % bei K = 10 und 23 % im Überlastfall.
  Abgewiesene Kunden verbringen keine Zeit im System und dürfen deshalb nicht in die Rate eingehen.
* Im Überlastfall (ρ = 1,2) ist das System nur **wegen** des endlichen Puffers stabil. Der Puffer „regelt“ λ auf λ_eff ≈ 4,88 < μ herunter.

### 2.2 Aufgabe 1.2 – Log-Normal-Bedienzeiten via Box-Muller (M/G/1)

**Implementierung in `Random/LogNormalDistribution.cs`:**

```csharp
double u1 = 1.0 - _random.NextDouble();          // (0, 1]  -> kein ln(0)
double u2 = 1.0 - _random.NextDouble();
double z  = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);   // Z ~ N(0,1)
return Math.Exp(MuLog + SigmaLog * z);           // X > 0 (Kausalität)
```

Die Parameter werden im Konstruktor so umgerechnet, dass E[X] = 0,20 min und σ = 0,40 min gelten:
σ_ln² = ln(1 + s²/m²) und μ_ln = ln m − σ_ln²/2. Der Unit-Test prüft das mit 2 Mio. Stichproben
(Mittelwert 0,200, Std.-Abw. ≈ 0,40, alle Werte > 0).

**Vergleich bei gleicher Auslastung ρ = 80 %** (Pollaczek-Khinchine: L_q = ρ²(1 + C_s²) / (2(1 − ρ)), C_s = σ/E[S]):

| Bedienzeit | C_s² | L_q P-K (analytisch) | L̄_q Simulation (Einzellauf) | L̄_q Mittel aus 100 Repl. |
|---|---|---|---|---|
| deterministisch (Platzhalter, M/D/1) | 0 | 1,60 | 1,605 | – |
| exponentiell (M/M/1) | 1 | 3,20 | 3,173 | 3,146 |
| **Log-Normal σ = 0,40 (M/G/1)** | **4** | **8,00** | 7,351 | 7,885 |

* Gegenüber M/M/1 **verzweieinhalbfacht** sich die Warteschlange (8,0 statt 3,2), obwohl Mittelwert und Auslastung gleich sind.
  Gegenüber M/D/1 verfünffacht sie sich sogar.
  Ursache ist die Varianz der Bedienzeit (Pollaczek-Khinchine-Effekt): Einzelne sehr lange Bedienungen
  (Heavy Tail, rechtsschiefes Histogramm, siehe `docs/stufe1_lognormal_histogramm.png`) stauen viele Kunden auf.
* Die Simulation konvergiert wegen des Heavy Tails deutlich langsamer. Der Einzellauf liegt noch 8 % unter dem P-K-Wert, das Mittel aus 100 Replikationen
  (W̄ = 2,172 ± 0,056 min vs. P-K: 2,20 min) überdeckt den theoretischen Wert. Das CI ist hier 7× breiter als bei M/M/1.

![Log-Normal Histogramm](docs/stufe1_lognormal_histogramm.png)

### 2.3 Aufgabe 1.3 – Parallele Monte-Carlo-Replikationen & 95%-Konfidenzintervall

**Änderung in `MainWindow.xaml.cs → RunMonteCarloSimulation()`:**

```csharp
int replications = 100;
Parallel.For(0, replications, r =>
{
    int seed = 42 + r * 104729;                                  // Prime-Stride-Seed
    var qs = new QueueSystem(lambda, mu, servers, capacity, logNormalStd);
    var runRes = qs.Simulate(tMaxReplication, seed);             // eigenes Random je Replikation
    meanWPerRun[r] = runRes.MeanSystemTimeW;                     // eigener Array-Slot -> keine Locks
    meanLqPerRun[r] = runRes.MeanQueueLengthLq;
});
```

**Thread-Sicherheit:** Jede Replikation erzeugt ihr eigenes `QueueSystem` mit eigenen `System.Random`-Instanzen.
`Random.Shared` oder eine geteilte Instanz wird nicht verwendet. Jede Replikation schreibt nur in Index `r`.
Dadurch ist das Ergebnis deterministisch und unabhängig von der Thread-Reihenfolge.

**Ergebnis (M/M/1, λ = 4, μ = 5, je 10 000 min):**

| R | W̄ [min] | s_W [min] | SE = s_W/√R [min] | 95%-CI | Halbbreite |
|---|---|---|---|---|---|
| 5 (sequentiell, Vorlage) | 0,9683 | 0,0459 | 0,0205 | [0,928; 1,009] | ± 0,040 |
| **100 (Parallel.For)** | **0,9866** | 0,0396 | **0,0040** | **[0,979; 0,994]** | **± 0,0078** |

* Die Verzwanzigfachung der Stichprobe verkleinert SE und CI-Breite um ≈ √20 ≈ 4,5 (gemessen: 5,2, weil auch s_W zufällig schwankt).
  Die Halbbreite von ± 0,008 min unterschreitet die Erwartung von ± 0,015 min deutlich.
* Rechenzeit für 100 × 10 000 min: ca. 1,5 s für rund 8 Mio. Ereignisse.
* **Kritische Anmerkung:** Mit diesen Seeds liegt der theoretische Wert W = 1,00 min knapp oberhalb des CI.
  Das ist ein bekannter, kleiner systematischer Bias (≈ −0,5 %) endlicher Läufe. Jede Replikation startet im leeren System
  (Initial-Transient), und Kunden, die bei T_max noch im System sind, fließen nicht in W̄ ein.
  Kontrolle: Andere Seed-Folgen ergeben CIs, die 1,00 überdecken (z. B. [0,988; 1,004]).
  Mit 100 000 min je Lauf ergibt sich [0,9955; 1,0008]. Abhilfe wäre eine Warm-up-Periode (Deletion) oder längere Läufe.

![Monte-Carlo Stufe 1](docs/stufe1_montecarlo_R100.png)

---

## 3. Stufe 2 – Track A: Automobil-Lackierstraße M/M/3/25 mit Priorität

GUI: Tab **„Stufe 2 – Track A: Automobil-Lackierstraße“**. Alle Parameter sind editierbar, die Standardwerte entsprechen dem Aufgabenblatt.

### 3.1 Arbeitspaket A.1 – Systemkonfiguration & Multi-Server-Logik

| Parameter | Wert |
|---|---|
| Lackierkabinen c | 3 (identisch, parallel) |
| Bedienrate μ je Kabine | 1,5 Karosserien/h (exponentiell) |
| Ankunftsrate λ | 4,0 Karosserien/h (Poisson, Inversionsmethode) |
| Auslastung ρ = λ/(cμ) | 4,0/4,5 = 0,889 |
| Puffer K | 25 → Systemkapazität N = c + K = 28 |

**DES-Engine (`PaintShopSystem.Simulate`):**

* **FEL:** `EventQueue` mit `PriorityQueue<SimEvent, double>` aus der Vorlage. Priorität ist der Zeitstempel.
* **Reiner Zeitsprung:** `var ev = fel.Dequeue(); … now = ev.Time;`. Es gibt keinen Timer, kein `Thread.Sleep` und kein festes Δt.
  50 000 h mit rund 400 000 Ereignissen werden in ≈ 100 ms simuliert.
* **Arrival-Event:** plant sofort die nächste Ankunft `now + τ` mit `τ = −ln(1 − U)/λ` (`ExponentialDistribution.Sample`).
  Danach wird die Klasse gezogen (U < 0,2 → Express). Drei Fälle:
  1. Freie Kabine vorhanden → Puffer ist zwangsläufig leer → sofort lackieren, Departure-Event einplanen.
  2. Alle Kabinen belegt **und** Puffer voll (`buffer.Count >= 25`) → **Notfallspur / Blocking**.
  3. Sonst → Einreihung in den Prioritätspuffer.
* **Departure-Event:** setzt `t_out`, gibt die Kabine frei und holt sofort die höchstpriorisierte wartende Karosserie in genau diese Kabine.
* Drei getrennte, deterministisch geseedete `System.Random`-Ströme (Ankunft, Klasse, Bedienung) je Lauf → thread-sicher.

### 3.2 Arbeitspaket A.2 – Non-preemptive Priority

```csharp
// Wartepuffer: zuerst nach Priorität (0 = Express vor 1 = Standard), dann FIFO über eine laufende Nummer
var buffer = new PriorityQueue<CarBody, (int Priority, long Sequence)>();
buffer.Enqueue(car, (car.Priority, sequence++));
```

* **Überholen:** Eine ankommende Express-Karosserie reiht sich vor alle wartenden Standard-Karosserien, aber hinter ältere Express-Aufträge.
  Im Lauf mit 50 000 h wurden **29 348** Express-Einfahrten gezählt, bei denen gleichzeitig Standard-Karosserien warteten.
* **Non-preemptive:** Die Priorität wirkt nur beim Dequeue aus dem Puffer. Eine laufende Lackierung (geplantes Departure-Event in der FEL)
  wird nie verändert oder abgebrochen. Deshalb müssen auch Express-Aufträge im Mittel 0,21 h auf die nächste frei werdende Kabine warten
  (W_q,Express > 0).
* **Plausibilisierung mit der Cobham-Formel** (M/M/c, nicht-präemptiv, K = ∞): W_q,E = 0,216 h, gemessen 0,212 h (−2 %).
  Für Standard liefert die Formel 1,94 h, gemessen 1,62 h. Der Unterschied entsteht, weil der Puffer K = 25 die längsten Wartezeiten abschneidet.

### 3.3 Arbeitspaket A.3 – Statistische Verifikation von Little's Gesetz

Jede Karosserie (`CarBody`) trägt `TimeIn` (t_in), `ServiceStartTime` und `TimeOut` (t_out).
Die Bestände werden ereignisweise als Zeitintegral aufsummiert: `areaL += L(t)·Δt` und `areaLq += L_q(t)·Δt`, getrennt je Klasse.

**Einzellauf T_max = 50 000 h, seed = 42:**

| Größe | Gesamt | Express (Prio 0) | Standard (Prio 1) |
|---|---|---|---|
| N_total (Ankünfte) | 200 288 | 40 214 | 160 074 |
| N_rejected (Notfallspur) | 932 | 177 | 755 |
| N_served | 199 354 | 40 037 | 159 317 |
| **P_Block = N_rejected / N_total** | **0,465 %** | 0,440 % | 0,472 % |
| **λ_eff = N_served / T_max** [1/h] | **3,9871** | 0,8007 | 3,1863 |
| **W̄** [h] | **2,0068** | **0,8776** | **2,2906** |
| **W̄_q** [h] | **1,3397** | **0,2122** | **1,6231** |
| max. W_q [h] | 11,27 | 2,82 | 11,27 |
| **L̄ = (1/T)∫L dt** | **8,0014** | 0,7027 | 7,2986 |
| **L̄_q = (1/T)∫L_q dt** | **5,3415** | 0,1699 | 5,1716 |

**Beweis Little's Gesetz (L̄ = λ_eff · W̄):**

| Prüfung | linke Seite | rechte Seite | rel. Fehler |
|---|---|---|---|
| Gesamt: L̄ = λ_eff·W̄ | 8,0014 | 3,9871 · 2,0068 = 8,0014 | **0,00004 %** ✔ |
| Gesamt: L̄_q = λ_eff·W̄_q | 5,3415 | 3,9871 · 1,3397 = 5,3415 | < 0,0001 % ✔ |
| Express: L̄ = λ_eff,E·W̄_E | 0,7027 | 0,8007 · 0,8776 = 0,7027 | < 0,0001 % ✔ |
| Standard: L̄ = λ_eff,S·W̄_S | 7,2986 | 3,1863 · 2,2906 = 7,2986 | < 0,0001 % ✔ |
| **Naiv mit Brutto-λ = 4,0** | 8,0014 | 4,0 · 2,0068 = 8,0273 | **0,324 %** ✘ (systematisch ≈ P_Block) |
| 100 Replikationen à 5 000 h | – | – | 0,039 % ± 0,011 % ✔ |

* Die Anforderung **< 1 %** ist klar erfüllt. Die Abweichung ist nur der Randeffekt der Karosserien, die bei T_max noch im System sind.
* Beide Definitionen von λ_eff stimmen überein: N_served/T = 3,9871 und λ(1 − P_Block) = 3,9814 /h.
* **Abgleich mit der analytischen M/M/3/28-Lösung** (`MmcKAnalytics`, Geburts-Todes-Prozess, Klassen zusammengefasst):
  P_Block = 0,484 %, L = 7,964, L_q = 5,310, W = 2,0006 h, W_q = 1,334 h. Die Simulation weicht überall um < 0,6 % ab.
  Die gemessene Kabinenauslastung beträgt 88,66 % (ρ = 88,9 %).
* **Zum Stresstest „naives λ“:** Bei den Standardparametern ist P_Block nur ≈ 0,5 %. Der naive Fehler beträgt daher nur 0,32 % und bliebe zufällig unter 1 %.
  Er ist aber systematisch. Im Überlastfall λ = 6/h (ρ = 1,33, gleiche GUI, nur λ ändern) steigt P_Block auf 25,1 %.
  Little mit λ_eff hält dann weiterhin (0,008 %), das naive λ·W = 33,37 statt L̄ = 25,01 ist dagegen **um 33 % falsch**.
* Die Blockierwahrscheinlichkeit ist für beide Klassen gleich (0,44 % vs. 0,47 %, statistisch nicht unterscheidbar),
  weil beide denselben Puffer teilen und Poisson-Ankünfte den Zeitmittelwert sehen (PASTA).
  Priorität verkürzt nur die Wartezeit, sie schützt nicht vor der Ableitung auf die Notfallspur.

### 3.4 Arbeitspaket A.4 – Multithreaded Monte-Carlo & ScottPlot

`PaintShopMonteCarlo.Run()` führt **100 Replikationen à 5 000 h** mit `Parallel.For` aus
(Seed `42 + r·104729`, eigenes Random je Lauf, Ergebnis in `runs[r]`). Die Rechenzeit beträgt ≈ 0,4–0,5 s.

**95%-Konfidenzintervalle: CI = x̄ ± 1,96 · s/√R, R = 100:**

| Kennzahl | Mittelwert | ± 1,96·SE | 95%-CI |
|---|---|---|---|
| **W̄ gesamt** [h] | **2,0085** | ± 0,0227 | [1,9858; 2,0312] |
| W̄ Express [h] | 0,8783 | ± 0,0029 | [0,8755; 0,8812] |
| W̄ Standard [h] | 2,2913 | ± 0,0277 | [2,2636; 2,3190] |
| W̄_q Express [h] | 0,2128 | ± 0,0015 | [0,2113; 0,2143] |
| W̄_q Standard [h] | 1,6230 | ± 0,0272 | [1,5958; 1,6502] |
| L̄ gesamt | 7,9915 | ± 0,0961 | [7,8954; 8,0876] |
| P_Block | 0,488 % | ± 0,037 % | [0,451 %; 0,525 %] |

(s_W = 0,1159 h, SE = 0,0116 h)

* Das CI für W überdeckt den analytischen Wert W = 2,0006 h. Das prüft auch der Unit-Test.
* **Interpretation für die Fertigung:** Ein Eilauftrag ist im Mittel nach **≈ 53 min** fertig lackiert, ein Standardauftrag erst nach **≈ 2 h 17 min**.
  Express wartet im Mittel nur ≈ 13 min statt ≈ 97 min. Der Vorrang verschiebt die Wartezeit fast vollständig auf die Standardklasse.
  Die Gesamt-Verweilzeit (2,0 h) bleibt dabei gleich wie ohne Priorität (Erhaltungssatz, Kleinrock).
  Rund 0,5 % aller Karosserien müssen auf die Notfallspur. Das sind λ·P_Block ≈ 0,019/h, also etwa eine Karosserie alle 54 Betriebsstunden.

**Histogramm der Verweilzeiten** (ScottPlot 5, alle ≈ 2 Mio. Karosserien der 100 Replikationen, relative Häufigkeit je Klasse):

![Histogramm Track A](docs/trackA_histogramm_mc.png)

Die Express-Verteilung ist schmal und nahe der reinen Lackierzeit (E[S] = 1/μ = 0,67 h).
Die Standard-Verteilung hat einen langen Ausläufer bis über 8 h, verursacht durch Wartezeit und Überholtwerden.

**Replikations-Mittelwerte mit Gesamtmittel und 95%-CI (gestrichelt):**

![Monte-Carlo Track A](docs/trackA_montecarlo_ci.png)

---

## 4. Unit-Tests (`DiscreteEventSimulation.Tests`)

| Test | prüft |
|---|---|
| `DesTests.*` (Vorlage, 4) | FEL-Chronologie, Inversionsmethode, Little M/M/1, Erlang-Formeln |
| `Task11_BufferCapacityK10_…` | P_Block ≈ M/M/1/11, Little mit λ_eff < 0,5 %, naiver Fehler ≈ P_Block |
| `Task11_Overload_Lambda6_…` | Überlast: Little mit λ_eff hält, naiv > 15 % Fehler |
| `Task12_LogNormalBoxMuller_…` | Box-Muller: E[X] = 0,20, σ = 0,40, X > 0 |
| `Task12_PollaczekKhinchine_Reference` | P-K: 3,20 / 1,60 / 8,00 |
| `A3_LittlesLaw_HoldsBelowOnePercent_WithLambdaEff` | Little gesamt, Queue und je Klasse < 1 %, Mengenbilanz |
| `A3_MatchesAnalyticalMMcK` | P_Block, L, W, Auslastung vs. M/M/3/28 |
| `A2_ExpressOvertakesStandard_NonPreemptive` | Vorrang, W_q,E > 0, Cobham-Näherung |
| `A3_BufferNeverExceedsK` | Puffer ≤ 25, Blocking tritt auf |
| `A4_ParallelMonteCarlo_…` | Reproduzierbarkeit von Parallel.For, CI überdeckt analytisches W |

Ergebnis: **13 / 13 bestanden**.

---

## 5. Quellen
Erstellt mit Claude Code.