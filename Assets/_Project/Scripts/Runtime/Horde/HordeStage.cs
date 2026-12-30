using Unity.Mathematics;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// One stage from start to end. A few zombies among many people: every bite and every building makes the horde bigger and the
    /// alert higher. At the first mark police cars bring policemen, at the second army trucks bring rifles and a bazooka. There
    /// is a fixed number of both, so a round always comes to an end. The stage is won when the goal building falls and lost when
    /// the last zombie is gone.
    /// </summary>
    public class HordeStage : MonoBehaviour
    {
        public enum StageState { Playing, Won, Lost }

        public HordeRoads roads;
        [Tooltip("What has to be done, in a few words.")]
        public string task = "BRING DOWN THE TOWER";

        [Header("Alert: what makes it rise")]
        public float perHuman = 1f;
        [Tooltip("For a building: this much for every zombie it needed.")]
        public float perBuilding = 0.25f;
        public float perSecond = 0.25f;

        [Header("Fair play")]
        [Tooltip("One more policeman or soldier for every so many zombies, on top of the first three. A small horde is left some air to grow again. 0 = always the full force.")]
        public int zombiesPerEnemy = 26;
        [Tooltip("With fewer zombies than this nobody new is sent, so a beaten horde can grow again.")]
        public int quietBelow = 55;

        [Header("Police")]
        public float policeAt = 60f;
        [Tooltip("Most cars and policemen at the same time.")]
        public int policeCars = 2;
        public int policemen = 6;
        public int policePerCar = 2;
        [Tooltip("Seconds between two cars.")]
        public float policeEvery = 14f;
        [Tooltip("Cars in the whole stage.")]
        public int policeInAll = 4;

        [Header("Army")]
        public float armyAt = 200f;
        public int trucks = 2;
        public int soldiers = 10;
        public int riflesPerTruck = 3;
        public int bazookasPerTruck = 1;
        [Tooltip("Most bazookas at the same time. A truck that comes when there are enough brings another rifle instead.")]
        public int bazookas = 2;
        public float armyEvery = 17f;
        [Tooltip("Trucks in the whole stage. When the last of them is beaten nobody comes any more.")]
        public int trucksInAll = 6;

        public StageState State { get; private set; }
        public bool Playing { get { return State == StageState.Playing; } }
        public float Alert { get; private set; }
        /// <summary>0 = nobody has noticed, 1 = police, 2 = army.</summary>
        public int Level { get; private set; }
        public float Seconds { get; private set; }
        public int Biggest { get; private set; }
        public int BuildingsTaken { get; private set; }
        /// <summary>Real seconds since the end.</summary>
        public float EndedFor { get; private set; }
        public HordeBuilding Goal { get; private set; }

        HordeManager m;
        int seen;
        float nextPolice, nextArmy;
        int sentPolice, sentArmy;
        bool again, beaten;

        public void Init(HordeManager manager)
        {
            m = manager;
            if (m.buildings != null) foreach (HordeBuildings.Site s in m.buildings.Sites) if (s.b.goal) Goal = s.b;
            Begin();
        }

        void Begin()
        {
            State = StageState.Playing;
            Alert = Seconds = EndedFor = 0f;
            Level = Biggest = BuildingsTaken = seen = 0;
            nextPolice = nextArmy = 0f;
            sentPolice = sentArmy = 0;
            beaten = false;
        }

        /// <summary>Play it again from the start. Happens at the beginning of the next frame.</summary>
        public void Restart()
        {
            again = true;
        }

        /// <summary>Called by the manager at the beginning of every frame, before any job runs.</summary>
        public void Before()
        {
            if (!again) return;
            again = false;
            m.StartOver(m.startCount);
            Begin();
        }

        public void Step(float dt)
        {
            if (!Playing)
            {
                EndedFor += Time.unscaledDeltaTime;
                if (State == StageState.Won) m.Cheer(0.5f);
                return;
            }
            Seconds += dt;
            Biggest = Mathf.Max(Biggest, m.Count);
            if (m.WithEnemies) Alert += (m.Infected - seen) * perHuman + perSecond * dt;
            seen = m.Infected;
            if (m.Count <= 0)
            {
                State = StageState.Lost;
                HordeSound.Play(SfxId.StepDown, m.Centroid, 1f, 0.7f);
                return;
            }
            if (Level < 1 && Alert >= policeAt && m.withPolice) Rise(1, "POLICE!", HordeSigns.Blue);
            if (Level < 2 && Alert >= armyAt && m.withArmy) Rise(2, "THE ARMY!", HordeSigns.Sand);
            if (!beaten && sentArmy >= trucksInAll && m.vehicles.Alive(true) == 0 && m.threats.Alive(2) + m.threats.Alive(3) == 0)
            {
                beaten = true;
                if (m.signs != null) m.signs.Shout("ARMY BEATEN!", HordeSigns.Green, 1.6f);
                HordeSound.Play(SfxId.StepUp, m.Centroid);
            }
            if (m.Count < quietBelow) return;
            if (Level == 1 && m.withPolice && sentPolice < policeInAll) SendPolice(dt);
            if (Level == 2 && m.withArmy && sentArmy < trucksInAll) SendArmy(dt);
        }

        void Rise(int level, string words, Color color)
        {
            Level = level;
            if (m.signs != null) m.signs.Shout(words, color, 1.3f);
            HordeSound.Play(SfxId.Alert, m.Centroid, 1f, level == 1 ? 1f : 0.8f);
        }

        /// <summary>The most of them there may be right now.</summary>
        int Cap(int most)
        {
            return zombiesPerEnemy <= 0 ? most : Mathf.Min(most, 3 + m.Count / zombiesPerEnemy);
        }

        void SendPolice(float dt)
        {
            nextPolice -= dt;
            if (nextPolice > 0f) return;
            if (m.vehicles == null || m.vehicles.Alive(false) >= policeCars || m.threats.Alive(1) + policePerCar > Cap(policemen))
            {
                nextPolice = 2f;
                return;
            }
            byte[] crew = new byte[policePerCar];
            for (int i = 0; i < crew.Length; i++) crew[i] = 1;
            if (Send(false, crew)) sentPolice++;
            nextPolice = policeEvery;
        }

        void SendArmy(float dt)
        {
            nextArmy -= dt;
            if (nextArmy > 0f) return;
            int each = riflesPerTruck + bazookasPerTruck;
            int there = m.threats.Alive(2) + m.threats.Alive(3);
            if (m.vehicles == null || m.vehicles.Alive(true) >= trucks || (there > 0 && there + each > Cap(soldiers)))
            {
                nextArmy = 2f;
                return;
            }
            byte[] crew = new byte[each];
            int heavy = Mathf.Min(bazookasPerTruck, bazookas - m.threats.Alive(3));
            for (int i = 0; i < each; i++) crew[i] = (byte)(i < heavy ? 3 : 2);
            if (Send(true, crew)) sentArmy++;
            nextArmy = armyEvery;
        }

        /// <summary>In a car, or on foot through a gate when cars are switched off.</summary>
        bool Send(bool truck, byte[] crew)
        {
            if (m.withCars) return m.vehicles.Send(truck, roads, crew) != null;
            float2 gate = m.InWorld(roads.Gate(m, UnityEngine.Random.value), 3f);
            bool any = false;
            foreach (byte kind in crew) any |= m.threats.Drop(kind, gate + (float2)UnityEngine.Random.insideUnitCircle * 1.5f, 0f);
            return any;
        }

        /// <summary>A building came down.</summary>
        public void OnFallen(HordeBuilding b)
        {
            if (!Playing) return;
            BuildingsTaken++;
            if (m.WithEnemies) Alert += b.zombiesNeeded * perBuilding;
            if (b.goal)
            {
                State = StageState.Won;
                Biggest = Mathf.Max(Biggest, m.Count);
                HordeSound.Play(SfxId.Claimed, m.Centroid);
            }
            else if (m.signs != null && b.zombiesNeeded >= 60) m.signs.Shout(b.title + " DOWN!", HordeSigns.Orange, 1f);
        }
    }
}
