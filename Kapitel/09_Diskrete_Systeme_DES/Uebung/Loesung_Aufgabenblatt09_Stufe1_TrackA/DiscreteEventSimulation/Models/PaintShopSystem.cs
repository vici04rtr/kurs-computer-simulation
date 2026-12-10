using System;
using System.Collections.Generic;
using DiscreteEventSimulation.Engine;
using DiscreteEventSimulation.Random;

namespace DiscreteEventSimulation.Models
{
    // ========================================================================
    // STUFE 2 – TRACK A (Industrie): Automobil-Lackierstraße M/M/3/25 mit Priorität
    // ========================================================================

    /// <summary>Auftragsklasse einer Karosserie. Der Zahlenwert ist gleichzeitig die Priorität (0 = höchste).</summary>
    public enum CarClass
    {
        Express = 0,   // Eilauftrag, Priorität 0
        Standard = 1   // Standardauftrag, Priorität 1
    }

    /// <summary>
    /// Einzelne Karosserie mit individueller Eintrittszeit t_in, Bedienstart und Austrittszeit t_out (A.3).
    /// </summary>
    public sealed class CarBody
    {
        public int Id { get; }
        public CarClass Class { get; }
        public int Priority => (int)Class;
        public double TimeIn { get; }                 // t_in (Ankunft am Puffer)
        public double ServiceStartTime { get; set; }  // Einfahrt in die Kabine
        public double TimeOut { get; set; }           // t_out (fertig lackiert)
        public int CabinIndex { get; set; } = -1;

        public double WaitTime => ServiceStartTime - TimeIn;   // W_q,i
        public double SystemTime => TimeOut - TimeIn;          // W_i

        public CarBody(int id, CarClass carClass, double timeIn)
        {
            Id = id;
            Class = carClass;
            TimeIn = timeIn;
        }
    }

    /// <summary>Kennzahlen je Auftragsklasse (oder gesamt).</summary>
    public sealed record PaintShopClassStats(
        string Name,
        int Arrivals,
        int Blocked,
        int Served,
        double PBlock,
        double LambdaEff,      // N_served / T_max
        double MeanW,          // mittlere Verweilzeit W
        double MeanWq,         // mittlere reine Wartezeit W_q
        double MaxWq,          // maximale Wartezeit
        double MeanL,          // zeitgewichtet: (1/T) ∫ L(t) dt
        double MeanLq,         // zeitgewichtet: (1/T) ∫ L_q(t) dt
        double LittleErrorL,   // |L - lambda_eff W| / L
        double LittleErrorLq); // |L_q - lambda_eff W_q| / L_q

    public sealed record PaintShopResult(
        double SimulationTime,
        int Seed,
        long ProcessedEvents,
        PaintShopClassStats Total,
        PaintShopClassStats Express,
        PaintShopClassStats Standard,
        double CabinUtilization,          // gemessene mittlere Kabinenauslastung
        double NaiveLittleErrorL,         // |L - lambda·W| / L   (falsch: Brutto-lambda)
        double LambdaEffFromPBlock,       // lambda (1 - P_Block)
        int MaxBufferOccupancy,
        int OvertakeCount,                // Anzahl Express-Einfahrten, bei denen Standard-Karosserien warteten
        IReadOnlyList<double>? SystemTimesExpress,
        IReadOnlyList<double>? SystemTimesStandard,
        IReadOnlyList<double>? WaitTimesExpress,
        IReadOnlyList<double>? WaitTimesStandard);

    /// <summary>
    /// Ereignisdiskrete Simulation einer Lackierstraße:
    ///  - c parallele, identische Roboterkabinen (Bedienrate mu, exponentialverteilt)
    ///  - Poisson-Ankünfte (lambda) mit Inversionsmethode tau = -ln(1 - U) / lambda
    ///  - Wartepuffer mit Kapazität K (voll -> Ableitung auf Notfallspur = Blocking)
    ///  - Non-preemptive Priority: Express (Prio 0) überholt im Puffer alle Standard (Prio 1),
    ///    laufende Lackierungen werden NIE unterbrochen.
    /// Die Zeit springt ausschließlich von Ereignis zu Ereignis über die FEL (PriorityQueue).
    /// </summary>
    public sealed class PaintShopSystem
    {
        public double ArrivalRate { get; }     // lambda [Karosserien/h]
        public double ServiceRate { get; }     // mu je Kabine [Karosserien/h]
        public int Cabins { get; }             // c
        public int BufferCapacity { get; }     // K (reiner Wartepuffer)
        public double ExpressShare { get; }    // Anteil Eilaufträge (0.20)

        public double Rho => ArrivalRate / (Cabins * ServiceRate);

        public PaintShopSystem(
            double arrivalRate = 4.0,
            double serviceRate = 1.5,
            int cabins = 3,
            int bufferCapacity = 25,
            double expressShare = 0.20)
        {
            if (arrivalRate <= 0) throw new ArgumentOutOfRangeException(nameof(arrivalRate));
            if (serviceRate <= 0) throw new ArgumentOutOfRangeException(nameof(serviceRate));
            if (cabins <= 0) throw new ArgumentOutOfRangeException(nameof(cabins));
            if (bufferCapacity < 0) throw new ArgumentOutOfRangeException(nameof(bufferCapacity));
            if (expressShare < 0 || expressShare > 1) throw new ArgumentOutOfRangeException(nameof(expressShare));

            ArrivalRate = arrivalRate;
            ServiceRate = serviceRate;
            Cabins = cabins;
            BufferCapacity = bufferCapacity;
            ExpressShare = expressShare;
        }

        /// <summary>
        /// Ein Simulationslauf über [0, tMax]. Jeder Lauf besitzt eigene System.Random-Instanzen
        /// (keine geteilten Generatoren) und ist damit thread-sicher in Parallel.For verwendbar.
        /// </summary>
        public PaintShopResult Simulate(double tMax, int seed, bool collectSamples = true)
        {
            // Getrennte, deterministisch geseedete Zufallsströme (Ankunft, Klasse, Bedienung)
            var rndArrival = new System.Random(seed);
            var rndClass = new System.Random(unchecked(seed + 1000));
            var rndService = new System.Random(unchecked(seed + 2000));

            var fel = new EventQueue();

            // Prioritäts-Wartepuffer: (Priorität, laufende Nummer) -> Express vor Standard, FIFO innerhalb der Klasse
            var buffer = new PriorityQueue<CarBody, (int Priority, long Sequence)>();
            long sequence = 0;

            var cabins = new CarBody?[Cabins];
            var inSystem = new Dictionary<int, CarBody>();

            int[] arrivals = new int[2];
            int[] blocked = new int[2];
            int[] served = new int[2];
            int[] waiting = new int[2];   // L_q,k(t)
            int[] inService = new int[2]; // belegte Kabinen je Klasse
            double[] sumW = new double[2];
            double[] sumWq = new double[2];
            double[] maxWq = new double[2];
            double[] areaL = new double[2];
            double[] areaLq = new double[2];
            double areaBusy = 0.0;
            int busyCabins = 0;
            int maxBuffer = 0;
            int overtakes = 0;
            long processedEvents = 0;

            var sysTimes = new[] { new List<double>(), new List<double>() };
            var waitTimes = new[] { new List<double>(), new List<double>() };

            double lastEventTime = 0.0;
            int nextId = 0;

            void Accumulate(double until)
            {
                double dt = until - lastEventTime;
                if (dt <= 0) return;
                for (int k = 0; k < 2; k++)
                {
                    areaLq[k] += waiting[k] * dt;
                    areaL[k] += (waiting[k] + inService[k]) * dt;
                }
                areaBusy += busyCabins * dt;
                lastEventTime = until;
            }

            void StartService(CarBody car, int cabin, double now)
            {
                car.ServiceStartTime = now;
                car.CabinIndex = cabin;
                cabins[cabin] = car;
                busyCabins++;
                inService[car.Priority]++;

                // Bedienzeit via Inversionsmethode, Departure-Ereignis in die FEL
                double serviceTime = ExponentialDistribution.Sample(rndService, ServiceRate);
                fel.Enqueue(new SimEvent(SimEventType.Departure, now + serviceTime, car.Id, Description: $"Kabine {cabin + 1}"));
            }

            // Erste Ankunft einplanen
            fel.Enqueue(new SimEvent(SimEventType.Arrival, ExponentialDistribution.Sample(rndArrival, ArrivalRate), ++nextId));

            while (!fel.IsEmpty)
            {
                // Nächstes Ereignis: reiner Zeitsprung t <- t_event (kein festes Δt)
                var ev = fel.Dequeue();
                if (ev.Time > tMax)
                {
                    Accumulate(tMax);
                    break;
                }

                Accumulate(ev.Time);
                double now = ev.Time;
                processedEvents++;

                switch (ev.Type)
                {
                    case SimEventType.Arrival:
                    {
                        // Folge-Ankunft sofort einplanen (Poisson-Prozess)
                        fel.Enqueue(new SimEvent(SimEventType.Arrival, now + ExponentialDistribution.Sample(rndArrival, ArrivalRate), ++nextId));

                        var carClass = rndClass.NextDouble() < ExpressShare ? CarClass.Express : CarClass.Standard;
                        int k = (int)carClass;
                        arrivals[k]++;

                        int freeCabin = Array.IndexOf(cabins, null);
                        if (freeCabin >= 0)
                        {
                            // Kabine frei -> Puffer ist zwangsläufig leer -> sofort lackieren
                            var car = new CarBody(ev.EntityId, carClass, now);
                            inSystem[car.Id] = car;
                            StartService(car, freeCabin, now);
                        }
                        else if (buffer.Count >= BufferCapacity)
                        {
                            // Alle Kabinen belegt UND Puffer voll (K = 25) -> Notfallspur / Blocking
                            blocked[k]++;
                        }
                        else
                        {
                            var car = new CarBody(ev.EntityId, carClass, now);
                            inSystem[car.Id] = car;
                            buffer.Enqueue(car, (car.Priority, sequence++));
                            waiting[k]++;
                            if (buffer.Count > maxBuffer) maxBuffer = buffer.Count;
                        }
                        break;
                    }

                    case SimEventType.Departure:
                    {
                        var car = inSystem[ev.EntityId];
                        inSystem.Remove(ev.EntityId);
                        int k = car.Priority;
                        int cabin = car.CabinIndex;

                        car.TimeOut = now;
                        cabins[cabin] = null;
                        busyCabins--;
                        inService[k]--;
                        served[k]++;

                        sumW[k] += car.SystemTime;
                        sumWq[k] += car.WaitTime;
                        if (car.WaitTime > maxWq[k]) maxWq[k] = car.WaitTime;
                        if (collectSamples)
                        {
                            sysTimes[k].Add(car.SystemTime);
                            waitTimes[k].Add(car.WaitTime);
                        }

                        // Freie Kabine -> höchstpriorisierte wartende Karosserie (non-preemptive)
                        if (buffer.Count > 0)
                        {
                            var next = buffer.Dequeue();
                            waiting[next.Priority]--;
                            if (next.Class == CarClass.Express && waiting[(int)CarClass.Standard] > 0)
                            {
                                overtakes++;
                            }
                            StartService(next, cabin, now);
                        }
                        break;
                    }
                }
            }

            double T = tMax;
            double lambdaTotal = ArrivalRate;

            PaintShopClassStats MakeStats(string name, int arr, int blk, int srv, double sW, double sWq, double mWq, double aL, double aLq)
            {
                double lambdaEff = srv / T;
                double w = srv > 0 ? sW / srv : 0.0;
                double wq = srv > 0 ? sWq / srv : 0.0;
                double l = aL / T;
                double lq = aLq / T;
                double errL = l > 0 ? Math.Abs(l - lambdaEff * w) / l : 0.0;
                double errLq = lq > 0 ? Math.Abs(lq - lambdaEff * wq) / lq : 0.0;
                double pBlock = arr > 0 ? (double)blk / arr : 0.0;
                return new PaintShopClassStats(name, arr, blk, srv, pBlock, lambdaEff, w, wq, mWq, l, lq, errL, errLq);
            }

            var express = MakeStats("Express", arrivals[0], blocked[0], served[0], sumW[0], sumWq[0], maxWq[0], areaL[0], areaLq[0]);
            var standard = MakeStats("Standard", arrivals[1], blocked[1], served[1], sumW[1], sumWq[1], maxWq[1], areaL[1], areaLq[1]);
            var total = MakeStats("Gesamt",
                arrivals[0] + arrivals[1], blocked[0] + blocked[1], served[0] + served[1],
                sumW[0] + sumW[1], sumWq[0] + sumWq[1], Math.Max(maxWq[0], maxWq[1]),
                areaL[0] + areaL[1], areaLq[0] + areaLq[1]);

            double naiveErr = total.MeanL > 0 ? Math.Abs(total.MeanL - lambdaTotal * total.MeanW) / total.MeanL : 0.0;

            return new PaintShopResult(
                SimulationTime: T,
                Seed: seed,
                ProcessedEvents: processedEvents,
                Total: total,
                Express: express,
                Standard: standard,
                CabinUtilization: areaBusy / (T * Cabins),
                NaiveLittleErrorL: naiveErr,
                LambdaEffFromPBlock: lambdaTotal * (1.0 - total.PBlock),
                MaxBufferOccupancy: maxBuffer,
                OvertakeCount: overtakes,
                SystemTimesExpress: collectSamples ? sysTimes[0] : null,
                SystemTimesStandard: collectSamples ? sysTimes[1] : null,
                WaitTimesExpress: collectSamples ? waitTimes[0] : null,
                WaitTimesStandard: collectSamples ? waitTimes[1] : null);
        }
    }
}
