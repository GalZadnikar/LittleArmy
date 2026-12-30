using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>Feel of the horde. Everything here can be changed in the inspector while the game runs.</summary>
    [System.Serializable]
    public class HordeSettings
    {
        [Header("Bodies")]
        [Tooltip("Hard body radius in metres. Two zombies never stay closer than twice this.")]
        public float radius = 0.36f;
        [Tooltip("Soft ring around the body, as a multiple of the radius. Zombies drift apart to this distance when nothing squeezes them.")]
        public float personalSpace = 1.14f;

        [Header("Speed")]
        public float leaderSpeed = 5.6f;
        [Tooltip("Top speed of a zombie that is outside the pack. A little faster than the leader, so stragglers catch up.")]
        public float zombieSpeed = 6.4f;
        [Tooltip("Every zombie gets its own speed, this much above or below.")]
        [Range(0f, 0.4f)] public float speedVariation = 0.15f;
        [Tooltip("Extra speed for zombies left far behind.")]
        public float catchUp = 0.4f;
        public float leaderAccel = 14f;
        [Tooltip("How fast a zombie reaches the speed it wants. Low = heavy, laggy horde. High = tight and twitchy.")]
        public float zombieAccel = 6.5f;

        [Header("Pack")]
        [Tooltip("Size of the blob around the leader. 1 = shoulder to shoulder, more = looser.")]
        public float packLooseness = 1.1f;
        [Tooltip("Inside the pack a zombie copies this share of the leader's speed. Below 1 the pack trails behind him like a comet.")]
        [Range(0.5f, 1.05f)] public float follow = 0.93f;

        [Header("Crowd")]
        [Tooltip("How much of an overlap is pushed out each frame. Low = squishy crowd that compresses in a gap.")]
        [Range(0.1f, 1f)] public float pushStiffness = 0.5f;
        [Tooltip("How fast zombies drift apart inside the soft ring.")]
        public float spreadSpeed = 1.3f;
        [Tooltip("How hard a blocked zombie keeps pushing. 0 = gives up at once, 1 = full force (jittery).")]
        [Range(0f, 1f)] public float pressure = 0.35f;
        public float turnSpeed = 9f;
        [Tooltip("How quickly a zombie that cannot get closer stops shoving once the leader stands still. 0 = never, the pack keeps boiling.")]
        public float settle = 1.5f;
        [Tooltip("Share of the zombies that dawdle at any moment while the horde is moving. They fall behind, then run to catch up. 0 = none.")]
        [Range(0f, 0.3f)] public float stragglers = 0.04f;

        [Header("Prey")]
        [Tooltip("A zombie that sees a civilian or a soldier within this range breaks off and chases him.")]
        public float chaseRange = 8.5f;
        [Tooltip("Once it is chasing it holds on until he is this far away. Keep it well above the chase range.")]
        public float chaseKeep = 13f;
        [Tooltip("The longest a zombie stays on one chase, in seconds. This is the number for 'how long are they away from the group'.")]
        public float chaseTime = 3f;
        [Tooltip("Seconds back with the group before the same zombie may run off again.")]
        public float chaseRest = 1.5f;
        [Tooltip("Only zombies this close to the edge of the pack, in metres, start a chase.")]
        public float chaseLeash = 7f;

        [Header("Group control (no leader)")]
        [Tooltip("Inside the pack everybody copies this share of the speed of the stick. 1 = the horde is exactly as fast as the stick says.")]
        [Range(0.5f, 1.05f)] public float groupFollow = 1f;
        [Tooltip("Extra speed for zombies left far behind, for example by a wall. High = the horde is one group again soon after a narrow place.")]
        public float groupCatchUp = 0.7f;
        [Tooltip("How far ahead of the middle of the horde the steering point may get, as a share of the pack radius (and 4 m on top). It only gets ahead when walls hold up a part of the horde: the rest goes on at full speed and they stream after it.")]
        public float groupLeash = 1.5f;
        [Tooltip("The longer that leash is pulled out, the slower the point gets, down to this much less at its end. 0 = never slower, until the leash stops it.")]
        [Range(0f, 1f)] public float groupWait = 0.6f;
        [Tooltip("With the stick released the steering point drifts back to the middle of the horde this fast, so the group stops where it stands.")]
        public float groupRecenter = 1.5f;
        [Tooltip("Steering into an obstacle: if there is open ground behind it within this many metres, the steering point goes straight through and the zombies flow around. Thicker obstacles stop it. 0 = always stop.")]
        public float groupPassThrough = 9f;

        [Header("Split")]
        [Tooltip("How far to each side of the leader the two halves go, at least. Big wings go further so they do not touch.")]
        public float splitWidth = 7.5f;
        [Tooltip("How far behind the leader the two halves stay.")]
        public float splitBack = 1.5f;

        [Header("Paths")]
        [Tooltip("A zombie that sees its target within this range walks straight at it. Otherwise it follows the flow field.")]
        public float sightRange = 24f;

        public HordeTuning ToTuning()
        {
            return new HordeTuning
            {
                radius = radius,
                softRadius = Mathf.Min(radius * Mathf.Max(personalSpace, 1.01f), HordeManager.HashCell * 0.5f),
                zombieSpeed = zombieSpeed,
                catchUp = catchUp,
                leaderAccel = leaderAccel,
                zombieAccel = zombieAccel,
                follow = follow,
                pushStiffness = pushStiffness,
                spreadSpeed = spreadSpeed,
                pressure = pressure,
                turnSpeed = turnSpeed,
                sightRange = sightRange,
                settle = settle,
                stragglers = stragglers,
                chaseRange = chaseRange,
                chaseKeep = Mathf.Max(chaseKeep, chaseRange),
                chaseTime = chaseTime,
                chaseRest = chaseRest,
                chaseLeash = chaseLeash,
            };
        }
    }

    /// <summary>Which mesh the characters get. Boxes = the old stand-ins.</summary>
    public enum HordeDetail { Auto, Full, Light, Tiny, Boxes }

    /// <summary>What the stick drives. Leader: one glowing zombie the horde follows. Group: the horde itself, no main unit.</summary>
    public enum HordeControl { Leader, Group }

    /// <summary>
    /// The whole horde in one object. There are no zombie GameObjects: positions and speeds live in NativeArrays, Burst jobs
    /// move them (flow field + neighbour pushing + wall sliding) and every colour variant is drawn with one instanced call.
    /// Zombie 0 is the leader the player steers. Obstacles are whatever colliders sit under <see cref="obstaclesRoot"/>;
    /// they are baked into the walk grid once at start.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class HordeManager : MonoBehaviour
    {
        public static HordeManager I { get; private set; }

        [Header("World")]
        public Vector2 worldCenter = Vector2.zero;
        public Vector2 worldSize = new Vector2(96f, 96f);
        [Tooltip("Size of one walk-grid cell in metres.")]
        public float navCell = 0.5f;
        [Tooltip("Every collider under this object is an obstacle.")]
        public Transform obstaclesRoot;

        [Header("Horde")]
        [Tooltip("A/B. Leader: the stick drives one glowing zombie and the horde follows him. Group: the stick drives the horde itself.")]
        public HordeControl control = HordeControl.Leader;
        [Tooltip("Group control only: show a small ring where the steering point is.")]
        public bool showSteeringPoint = true;
        [Tooltip("Finish the jobs at once and time them, so 'horde ms' on the HUD is the full cost and not only the main-thread share. For measuring only.")]
        public bool measureFullCost;
        public int startCount = 300;
        public int maxCount = 2000;
        public Transform spawnPoint;
        public HordeSettings settings = new HordeSettings();

        [Header("Civilians")]
        [Tooltip("How many civilians walk the map. 0 = none.")]
        [Range(0, 1000)] public int civilians = 120;
        [Tooltip("New civilians keep arriving far from the horde, so there is always someone to catch.")]
        public bool civilianRespawn = true;
        [Tooltip("New ones appear at least this far from the horde, one every so many seconds.")]
        public float civilianDistance = 24f;
        public float civilianEvery = 0.4f;
        [Tooltip("Where people like to stand together: the children of this object. Empty = they are spread evenly.")]
        public Transform gatherings;
        [Tooltip("Share of the people that is found there.")]
        [Range(0f, 1f)] public float gathered = 0.7f;
        [Tooltip("At the start nobody stands closer to the horde than this.")]
        public float civilianStart = 14f;
        public float civilianWalkSpeed = 1.3f;
        [Tooltip("Running speed of a scared civilian. Keep it below the zombie speed or nobody is ever caught.")]
        public float civilianRunSpeed = 3.4f;
        [Tooltip("A civilian starts running when a zombie is this close.")]
        public float civilianFear = 5f;
        [Tooltip("A zombie this close turns the civilian into a zombie.")]
        public float infectRadius = 0.85f;
        public Color civilianClothes = new Color(0.98f, 0.86f, 0.3f);
        public Color civilianSkin = new Color(0.96f, 0.76f, 0.62f);

        [Header("Look")]
        public Material[] clothes;
        public Material[] skins;
        public Material alphaClothes;
        public Material alphaSkin;
        public Material markerMaterial;
        [Tooltip("Material with the LittleSoilders/HordeCrowd shader. Every colour of the crowd is a copy of it.")]
        public Material crowdMaterial;
        public Material blobMaterial;
        [Tooltip("Real shadows draw the whole crowd a second time every frame. Off = a flat dark disc under everybody.")]
        public bool realShadows;

        [Header("Characters (Tools > Zombie Horde > Bake Characters)")]
        [Tooltip("Empty = the plain stand-ins.")]
        public HordeActor zombie;
        [Tooltip("What a bitten policeman and a bitten soldier turn into.")]
        public HordeActor zombiePolice;
        public HordeActor zombieArmy;
        [Tooltip("The people on the street, mixed.")]
        public HordeActor[] citizens;
        public HordeActor policeman;
        public HordeActor rifleman;
        public HordeActor bazookaman;
        [Tooltip("From this many zombies on everybody gets a mesh with half the triangles, and from the second number on one with a quarter. The camera is far away by then.")]
        public int lightFrom = 250;
        public int tinyFrom = 900;
        [Tooltip("For measuring: Auto = as above, the others = always this one.")]
        public HordeDetail detail;
        [Tooltip("From this many zombies on everybody looks at his neighbours only every other frame, half of them in each. Saves a third of the work and cannot be seen in a mass.")]
        public int thriftyFrom = 700;

        [Header("Test areas")]
        [Tooltip("The AREA button jumps through these. Each has a child 'Entry' and a child 'Path' for the demo walk.")]
        public Transform[] areas;
        [Tooltip("Fill the horde up again to its last chosen size, so a test keeps its load.")]
        public bool refill;
        public HordeThreats threats;
        public HordeVehicles vehicles;
        public HordeBuildings buildings;
        public HordeEffects effects;
        public HordeSigns signs;
        public HordeStage stage;
        [Tooltip("A horde that was wiped out comes back by itself. Off in a stage, where that is the end.")]
        public bool comeBack = true;

        [Header("Debug: switch enemies off to test the rest")]
        public bool withPolice = true;
        public bool withArmy = true;
        [Tooltip("Off = no police cars and no trucks. In a stage policemen and soldiers then come on foot.")]
        public bool withCars = true;

        [Header("Police and army")]
        [Tooltip("How many policemen and soldiers there can be at once.")]
        public int maxSoldiers = 40;
        public Color policeColor = new Color(0.16f, 0.36f, 0.85f);
        public Color armyColor = new Color(0.36f, 0.46f, 0.22f);
        public Color bazookaColor = new Color(0.72f, 0.2f, 0.14f);

        [Header("Input")]
        public HordeInput input;
        public Transform cameraTransform;

        public int Count { get { return count; } }
        public bool Split { get { return split; } }
        public Vector3 LeaderPosition { get; private set; }
        public Vector3 LeaderVelocity { get; private set; }
        public Vector3 Centroid { get; private set; }
        /// <summary>Middle of those who are with the group. Whoever is stuck behind a wall or runs after somebody hardly counts.</summary>
        public Vector3 Core { get; private set; }
        /// <summary>Radius around the centroid that holds most of the horde.</summary>
        public float Extent { get; private set; }
        public float SimMilliseconds { get; private set; }
        public int Civilians { get { return civCount; } }
        /// <summary>Zombies killed since the start, and by what.</summary>
        public int Lost { get; private set; }
        public int LostToGuns { get; private set; }
        public int LostToBlasts { get; private set; }
        public int LostToCars { get; private set; }
        public int Area { get; private set; }
        public string AreaName { get { return areas != null && Area < areas.Length ? areas[Area].name : "MAP"; } }
        /// <summary>Goes up every time the horde is put somewhere else; the camera cuts instead of flying there.</summary>
        public int Jumps { get; private set; }
        /// <summary>Civilians turned into zombies since the start.</summary>
        public int Infected { get; private set; }
        /// <summary>Goes up when the walk map changes, because a building fell or stands again.</summary>
        public int MapVersion { get; private set; }
        /// <summary>Places in the human arrays; many are empty (<see cref="Nobody"/>).</summary>
        public int HumanSlots { get { return humanSlots; } }
        /// <summary>For extras in a script of their own: called every frame just before the horde moves, the place for <see cref="AddHouse"/>.</summary>
        public event System.Action Planning;

        HordeGrid grid;
        NativeArray<byte> blocked;
        NativeArray<float> distance;
        NativeArray<byte> ground; // the fixed obstacles, without the buildings
        // the map as it will be once the building that is falling right now is gone
        NativeArray<byte> blockedNext;
        NativeArray<float> distanceNext;
        JobHandle mapJob;
        bool mapReady;

        /// <summary>What can be climbed this frame: buildings near the horde and cars that are stuck.</summary>
        public const int MaxHouses = 12;
        NativeArray<HouseShape> houses;
        NativeArray<int> onHouse;
        NativeArray<float> peak;
        int houseCount;

        /// <summary>Path directions to one target. Worked out in the background over a few frames; the horde uses the last finished one.</summary>
        class FlowLayer
        {
            public NativeArray<int> cost;
            public NativeArray<byte> front, back;
            public JobHandle handle;
            public bool running;
            public int cell = -1, map = -1, turn;
            public float age;
        }

        readonly FlowLayer flowLayerA = new FlowLayer();
        readonly FlowLayer flowLayerB = new FlowLayer();

        NativeArray<float2> posA, posB, velA, velB, renderPos;
        NativeArray<float> headA, headB, speedMul, phase, calm, chaseTimer, heightA, heightB, stun, lift, room, pace, busy, lie, born;
        NativeArray<float2> shove;
        NativeArray<int> seed, chaseTarget, slot, perVariant;
        NativeArray<byte> group, look, hit;
        NativeArray<Matrix4x4> matrices, blobs;
        NativeArray<float4> acts, figureRows, figureSpans;
        NativeArray<float2> stats;
        int[] drawCounts;
        int blobCount;

        public const int MaxCars = 12;
        public const int MaxShapes = 64;
        public const byte Nobody = 255;
        const int MaxThrown = 256;
        [System.NonSerialized] public NativeArray<float4> carSegments;
        [System.NonSerialized] public NativeArray<int> carSwarm;
        NativeArray<HitShape> shapes;
        readonly int[] shapeOwner = new int[MaxShapes];
        int shapeCount, shapesInJob;

        /// <summary>Cell of the neighbour grid. Two soft rings must fit in it.</summary>
        public const float HashCell = 0.9f;
        int hashWidth, hashHeight;
        NativeArray<int> cellStart, sorted, agentCell;

        int count;
        int variants;
        int stride;
        bool split;
        int countA, countB;
        float2 splitAxis = new float2(1f, 0f);
        float2 leaderForward = new float2(0f, 1f);
        float2 targetA, targetB;
        bool flowDirty = true;

        int pendingAdd;
        bool pendingSplitToggle;
        bool pendingControlToggle;
        float2 anchor, anchorVel, core;
        Transform steeringMarker;
        bool passing;

        NativeArray<float2> civPosA, civPosB;
        NativeArray<float> civHeadA, civHeadB;
        NativeArray<byte> civCaught, civKind;
        NativeArray<float3> civAim;
        NativeArray<float2> civHome;
        NativeArray<byte> civHunts;
        NativeArray<float> civFright;
        NativeArray<HumanStats> humanStats;
        /// <summary>0 = civilian, 1 = police, 2 = rifle, 3 = bazooka.</summary>
        public const int HumanKinds = 4;
        readonly Matrix4x4[][] humanMatrices = new Matrix4x4[HumanKinds][];
        readonly int[] humanDraw = new int[HumanKinds];
        /// <summary>The first slots of the human arrays are for civilians, the soldiers have theirs behind them.</summary>
        public int CivilianSlots { get; private set; }
        int humanSlots;
        int civCount;
        float civRespawnTimer;

        int pendingArea = -1;
        int targetCount;
        float wipeTimer, refillDebt, lastDt;
        float hordeRadius;

        JobHandle frameHandle;
        bool scheduled;
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x51f3a7u);
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        float simSmoothed;

        Mesh zombieMesh, blobMesh;
        readonly Mesh[] humanMeshes = new Mesh[HumanKinds];
        readonly Material[] humanMaterials = new Material[HumanKinds];
        int plainLooks;
        float cheerAge = -1f, cheerFor;
        float slowFor, slowTo = 1f, slowNow = 1f;
        Material[] zombieMaterials, figureMaterials;
        /// <summary>Everybody who looks the same, for one draw.</summary>
        class Cast
        {
            public HordeActor actor;
            public Material material;
            public Matrix4x4[] matrices;
            public Vector4[] rows;
            public int count;
        }
        Cast[] casts; // the citizens, then policeman, rifle, bazooka
        float2[] humanWas;
        float[] humanPace, humanPhase;
        Vector3[] humanAct;
        Camera viewCamera;
        readonly Plane[] view = new Plane[6];
        static readonly int RowsId = Shader.PropertyToID("_Move");
        const int InOneDraw = 500;
        readonly Vector4[] rowBuffer = new Vector4[InOneDraw];
        readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
        int blocksUsed, bodyStep;
        MaterialPropertyBlock alphaBlock;
        Material alphaMaterial;
        MeshRenderer alphaBody;
        Bounds drawBounds;
        float savedShadowDistance = -1f;
        Transform alpha;
        Transform markerA, markerB;
        float alphaPhase;

        void Awake()
        {
            I = this;
            if (effects != null) effects.Init(this);
            if (buildings != null) buildings.Init(this);
            Bake();
            Allocate();
            BuildLook();
            if (threats != null) threats.Init(this);
            if (vehicles != null) vehicles.Init(this);
            StartOver(startCount);
            if (stage != null) stage.Init(this);
        }

        /// <summary>Everything back to the beginning: the horde, the people, the buildings. Never while the horde jobs run.</summary>
        public void StartOver(int zombies)
        {
            frameHandle.Complete();
            Vector3 sp = spawnPoint != null ? spawnPoint.position : transform.position;
            anchor = new float2(sp.x, sp.z);
            core = anchor;
            anchorVel = float2.zero;
            passing = false;
            split = false;
            count = 0;
            Lost = LostToGuns = LostToBlasts = LostToCars = 0;
            Infected = 0;
            shapeCount = 0;
            shapesInJob = 0;
            houseCount = 0;
            pendingAdd = 0;
            pendingArea = -1;
            pendingSplitToggle = false;
            cheerAge = -1f;
            for (int i = 0; i < humanSlots; i++) civKind[i] = Nobody;
            civCount = 0;
            if (effects != null) effects.Clear();
            if (buildings != null) buildings.RestoreAll();
            Spawn(zombies, anchor);
            targetCount = count;
            for (int i = 0; i < civilians; i++) AddCivilian(anchor, civilianStart);
            if (threats != null) threats.Clear();
            if (vehicles != null) vehicles.Clear();
            ApplyControlLook();
            UseArea(0);
            StatsJob(posA, heightA).Run();
            ReadBack();
            flowDirty = true;
            Jumps++;
        }

        void OnDestroy()
        {
            frameHandle.Complete();
            StopFlow(flowLayerA);
            StopFlow(flowLayerB);
            if (I == this) I = null;
            mapJob.Complete();
            if (slowNow < 1f) Time.timeScale = 1f;
            Free(ref blocked); Free(ref distance); Free(ref ground); Free(ref blockedNext); Free(ref distanceNext);
            Free(ref lift); Free(ref room); Free(ref pace); Free(ref busy); Free(ref lie); Free(ref born);
            Free(ref houses); Free(ref onHouse); Free(ref peak); Free(ref stun); Free(ref shove);
            Free(ref civHome); Free(ref civHunts); Free(ref civFright); Free(ref humanStats);
            Free(ref flowLayerA.cost); Free(ref flowLayerA.front); Free(ref flowLayerA.back);
            Free(ref flowLayerB.cost); Free(ref flowLayerB.front); Free(ref flowLayerB.back);
            Free(ref posA); Free(ref posB); Free(ref velA); Free(ref velB); Free(ref renderPos);
            Free(ref headA); Free(ref headB); Free(ref speedMul); Free(ref phase); Free(ref calm);
            Free(ref chaseTimer); Free(ref chaseTarget); Free(ref heightA); Free(ref heightB);
            Free(ref seed); Free(ref slot); Free(ref perVariant); Free(ref look); Free(ref hit); Free(ref blobs); Free(ref stats);
            Free(ref carSegments); Free(ref carSwarm); Free(ref shapes);
            Free(ref civPosA); Free(ref civPosB); Free(ref civHeadA); Free(ref civHeadB); Free(ref civCaught); Free(ref civKind); Free(ref civAim);
            Free(ref group); Free(ref matrices);
            Free(ref cellStart); Free(ref sorted); Free(ref agentCell);
            Free(ref acts); Free(ref figureRows); Free(ref figureSpans);
            if (figureMaterials != null) foreach (Material f in figureMaterials) if (f != null) Destroy(f);
            if (casts != null) foreach (Cast c in casts) Destroy(c.material);
            if (zombieMesh != null) Destroy(zombieMesh);
            if (blobMesh != null) Destroy(blobMesh);
            if (alphaMaterial != null) Destroy(alphaMaterial);
            for (int k = 0; k < HumanKinds; k++)
            {
                if (humanMeshes[k] != null) Destroy(humanMeshes[k]);
                if (humanMaterials[k] != null) Destroy(humanMaterials[k]);
            }
            if (zombieMaterials != null) foreach (Material z in zombieMaterials) if (z != null) Destroy(z);
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && savedShadowDistance >= 0f) urp.shadowDistance = savedShadowDistance;
        }

        static void Free<T>(ref NativeArray<T> a) where T : struct
        {
            if (a.IsCreated) a.Dispose();
        }

        // ------------------------------------------------------------------ setup

        void Bake()
        {
            Physics.SyncTransforms();
            int w = Mathf.Max(8, Mathf.CeilToInt(worldSize.x / navCell));
            int h = Mathf.Max(8, Mathf.CeilToInt(worldSize.y / navCell));
            grid = new HordeGrid
            {
                origin = new float2(worldCenter.x - worldSize.x * 0.5f, worldCenter.y - worldSize.y * 0.5f),
                cell = navCell,
                width = w,
                height = h,
            };
            int n = w * h;
            blocked = new NativeArray<byte>(n, Allocator.Persistent);
            distance = new NativeArray<float>(n, Allocator.Persistent);
            ground = new NativeArray<byte>(n, Allocator.Persistent);
            blockedNext = new NativeArray<byte>(n, Allocator.Persistent);
            distanceNext = new NativeArray<float>(n, Allocator.Persistent);
            foreach (FlowLayer f in new[] { flowLayerA, flowLayerB })
            {
                f.cost = new NativeArray<int>(n, Allocator.Persistent);
                f.front = new NativeArray<byte>(n, Allocator.Persistent);
                f.back = new NativeArray<byte>(n, Allocator.Persistent);
                for (int i = 0; i < n; i++) f.front[i] = f.back[i] = 255; // no direction known
            }

            bool[] solid = new bool[n];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) solid[y * w + x] = true;
                }
            }

            if (obstaclesRoot != null)
            {
                foreach (Collider col in obstaclesRoot.GetComponentsInChildren<Collider>()) Rasterize(col, solid);
            }
            for (int i = 0; i < n; i++) ground[i] = (byte)(solid[i] ? 1 : 0);
            RebuildMap();
        }

        /// <summary>
        /// The walk map: the fixed obstacles and every building that still stands. Everybody waits for it, so it is only for the
        /// start and for putting buildings up again. Only between frames, when no horde job runs.
        /// </summary>
        public void RebuildMap()
        {
            StopFlow(flowLayerA);
            StopFlow(flowLayerB);
            mapJob.Complete();
            mapReady = false;
            NativeArray<byte>.Copy(ground, blocked);
            if (buildings != null) buildings.Stamp(grid, blocked);
            new DistanceFieldJob { width = grid.width, height = grid.height, cell = navCell, blocked = blocked, distance = distance }.Run();
            flowDirty = true;
            MapVersion++;
        }

        /// <summary>
        /// A building begins to fall: works out in the background what the map looks like without it, so that nobody has to
        /// wait when it hits the ground. <see cref="CommitMap"/> puts it to use.
        /// </summary>
        public void PrepareMap(HordeBuildings.Site without)
        {
            // paths that were begun before the last change may still read these arrays
            if (flowLayerA.running && flowLayerA.map != MapVersion) StopFlow(flowLayerA);
            if (flowLayerB.running && flowLayerB.map != MapVersion) StopFlow(flowLayerB);
            mapJob.Complete();
            NativeArray<byte>.Copy(ground, blockedNext);
            if (buildings != null) buildings.Stamp(grid, blockedNext, without);
            mapJob = new DistanceFieldJob { width = grid.width, height = grid.height, cell = navCell, blocked = blockedNext, distance = distanceNext }.Schedule();
            mapReady = true;
        }

        /// <summary>The prepared map takes over. The paths follow within a few frames, until then the old ones still lead the right way.</summary>
        public void CommitMap()
        {
            if (!mapReady)
            {
                RebuildMap();
                return;
            }
            mapReady = false;
            mapJob.Complete();
            Swap(ref blocked, ref blockedNext);
            Swap(ref distance, ref distanceNext);
            flowLayerA.cell = flowLayerB.cell = -1;
            MapVersion++;
        }

        void Rasterize(Collider col, bool[] solid)
        {
            if (!col.enabled || col.isTrigger) return;
            int w = grid.width, h = grid.height;
            MeshCollider mc = col as MeshCollider;
            bool boundsOnly = mc != null && !mc.convex;
            Bounds b = col.bounds;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((b.min.x - grid.origin.x) / navCell), 0, w - 1);
            int x1 = Mathf.Clamp(Mathf.FloorToInt((b.max.x - grid.origin.x) / navCell), 0, w - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt((b.min.z - grid.origin.y) / navCell), 0, h - 1);
            int y1 = Mathf.Clamp(Mathf.FloorToInt((b.max.z - grid.origin.y) / navCell), 0, h - 1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector3 c = new Vector3(grid.origin.x + (x + 0.5f) * navCell, b.center.y, grid.origin.y + (y + 0.5f) * navCell);
                    if (boundsOnly || (col.ClosestPoint(c) - c).sqrMagnitude < 0.0001f) solid[y * w + x] = true;
                }
            }
        }

        void Allocate()
        {
            maxCount = Mathf.Max(maxCount, 2);
            plainLooks = Mathf.Max(1, clothes != null ? clothes.Length : 0);
            variants = plainLooks + 2; // and one each for bitten policemen and soldiers
            stride = maxCount + MaxThrown;

            posA = new NativeArray<float2>(maxCount, Allocator.Persistent);
            posB = new NativeArray<float2>(maxCount, Allocator.Persistent);
            velA = new NativeArray<float2>(maxCount, Allocator.Persistent);
            velB = new NativeArray<float2>(maxCount, Allocator.Persistent);
            renderPos = new NativeArray<float2>(maxCount, Allocator.Persistent);
            headA = new NativeArray<float>(maxCount, Allocator.Persistent);
            headB = new NativeArray<float>(maxCount, Allocator.Persistent);
            speedMul = new NativeArray<float>(maxCount, Allocator.Persistent);
            phase = new NativeArray<float>(maxCount, Allocator.Persistent);
            calm = new NativeArray<float>(maxCount, Allocator.Persistent);

            chaseTimer = new NativeArray<float>(maxCount, Allocator.Persistent);
            chaseTarget = new NativeArray<int>(maxCount, Allocator.Persistent);
            heightA = new NativeArray<float>(maxCount, Allocator.Persistent);
            heightB = new NativeArray<float>(maxCount, Allocator.Persistent);
            seed = new NativeArray<int>(maxCount, Allocator.Persistent);
            slot = new NativeArray<int>(maxCount, Allocator.Persistent);
            look = new NativeArray<byte>(maxCount, Allocator.Persistent);
            hit = new NativeArray<byte>(maxCount, Allocator.Persistent);
            perVariant = new NativeArray<int>(variants, Allocator.Persistent);
            drawCounts = new int[variants];
            stats = new NativeArray<float2>(4, Allocator.Persistent);
            carSegments = new NativeArray<float4>(MaxCars, Allocator.Persistent);
            carSwarm = new NativeArray<int>(MaxCars, Allocator.Persistent);
            shapes = new NativeArray<HitShape>(MaxShapes, Allocator.Persistent);

            stun = new NativeArray<float>(maxCount, Allocator.Persistent);
            lift = new NativeArray<float>(maxCount, Allocator.Persistent);
            room = new NativeArray<float>(maxCount, Allocator.Persistent);
            pace = new NativeArray<float>(maxCount, Allocator.Persistent);
            busy = new NativeArray<float>(maxCount, Allocator.Persistent);
            lie = new NativeArray<float>(maxCount, Allocator.Persistent);
            born = new NativeArray<float>(maxCount, Allocator.Persistent);
            shove = new NativeArray<float2>(maxCount, Allocator.Persistent);
            houses = new NativeArray<HouseShape>(MaxHouses, Allocator.Persistent);
            onHouse = new NativeArray<int>(MaxHouses, Allocator.Persistent);
            peak = new NativeArray<float>(MaxHouses, Allocator.Persistent);
            for (int i = 0; i < MaxCars; i++) carSegments[i] = new float4(1e5f, 1e5f, 1e5f, 1e5f);

            CivilianSlots = Mathf.Clamp(civilians, 0, 1000);
            humanSlots = CivilianSlots + Mathf.Clamp(maxSoldiers, 0, 100);
            int humanCapacity = Mathf.Max(1, humanSlots);
            civPosA = new NativeArray<float2>(humanCapacity, Allocator.Persistent);
            civPosB = new NativeArray<float2>(humanCapacity, Allocator.Persistent);
            civHeadA = new NativeArray<float>(humanCapacity, Allocator.Persistent);
            civHeadB = new NativeArray<float>(humanCapacity, Allocator.Persistent);
            civCaught = new NativeArray<byte>(humanCapacity, Allocator.Persistent);
            civKind = new NativeArray<byte>(humanCapacity, Allocator.Persistent);
            civAim = new NativeArray<float3>(humanCapacity, Allocator.Persistent);
            civHome = new NativeArray<float2>(humanCapacity, Allocator.Persistent);
            civHunts = new NativeArray<byte>(humanCapacity, Allocator.Persistent);
            civFright = new NativeArray<float>(humanCapacity, Allocator.Persistent);
            humanStats = new NativeArray<HumanStats>(HumanKinds, Allocator.Persistent);
            for (int i = 0; i < humanCapacity; i++) civKind[i] = Nobody;
            for (int k = 0; k < HumanKinds; k++) humanMatrices[k] = new Matrix4x4[humanCapacity];
            blobs = new NativeArray<Matrix4x4>(maxCount + humanCapacity, Allocator.Persistent);
            group = new NativeArray<byte>(maxCount, Allocator.Persistent);
            matrices = new NativeArray<Matrix4x4>(stride * variants, Allocator.Persistent);
            acts = new NativeArray<float4>(maxCount, Allocator.Persistent);
            figureRows = new NativeArray<float4>(stride * variants, Allocator.Persistent);
            figureSpans = new NativeArray<float4>(5, Allocator.Persistent);
            for (int k = 0; zombie != null && k < 5; k++) figureSpans[k] = zombie.Span((HordeMove)k);
            humanWas = new float2[humanCapacity];
            humanPace = new float[humanCapacity];
            humanPhase = new float[humanCapacity];
            humanAct = new Vector3[humanCapacity];

            hashWidth = Mathf.CeilToInt(worldSize.x / HashCell) + 1;
            hashHeight = Mathf.CeilToInt(worldSize.y / HashCell) + 1;
            cellStart = new NativeArray<int>(hashWidth * hashHeight + 1, Allocator.Persistent);
            sorted = new NativeArray<int>(maxCount, Allocator.Persistent);
            agentCell = new NativeArray<int>(maxCount, Allocator.Persistent);
        }

        static Color ColorOf(Material material, Color otherwise)
        {
            return material != null && material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : otherwise;
        }

        /// <summary>A copy of the crowd material in these colours. The caller destroys it.</summary>
        public Material Tint(string tintName, Color baseColor, Color skin, Color dark, float glow)
        {
            Material material = new Material(crowdMaterial) { name = tintName, enableInstancing = true };
            material.SetColor("_BaseColor", baseColor);
            material.SetColor("_SkinColor", skin);
            material.SetColor("_DarkColor", dark);
            material.SetFloat("_Glow", glow);
            return material;
        }

        /// <summary>A character in these colours. skin multiplies what the picture shows.</summary>
        static Material Dress(HordeActor actor, Color first, Color second, Vector4 skin)
        {
            Material material = new Material(actor.material) { enableInstancing = true };
            first.a = second.a = 1f;
            material.SetColor("_First", first);
            material.SetColor("_Second", second);
            material.SetVector("_Skin", skin);
            return material;
        }

        /// <summary>The Toony Tiny characters, in the colours of the stand-ins.</summary>
        void BuildFigures()
        {
            viewCamera = cameraTransform != null ? cameraTransform.GetComponent<Camera>() : null;
            if (zombie != null)
            {
                Vector4 bitten = new Vector4(0.21f, 2.15f, 0.77f, 1f); // makes human skin green
                Vector4[] skin = { Vector4.one, new Vector4(0.82f, 0.9f, 1.35f, 1f), new Vector4(1.35f, 1.04f, 0.8f, 1f) };
                Color[] hair = { new Color(0.3f, 0.58f, 0.27f), new Color(0.24f, 0.5f, 0.34f), new Color(0.4f, 0.62f, 0.24f) };
                figureMaterials = new Material[variants];
                for (int v = 0; v < plainLooks; v++) figureMaterials[v] = Dress(zombie, ColorOf(clothes != null && v < clothes.Length ? clothes[v] : null, Color.gray), hair[v % 3], skin[v % 3]);
                figureMaterials[plainLooks] = Dress(zombiePolice != null ? zombiePolice : zombie, policeColor * 0.75f, policeColor * 0.35f, zombiePolice != null ? bitten : Vector4.one);
                figureMaterials[plainLooks + 1] = Dress(zombieArmy != null ? zombieArmy : zombie, armyColor * 0.8f, armyColor * 0.4f, zombieArmy != null ? bitten : Vector4.one);
            }
            if (citizens == null || citizens.Length == 0 || policeman == null || rifleman == null || bazookaman == null) return;
            Color[] shirts = { civilianClothes, new Color(0.98f, 0.58f, 0.2f), new Color(0.98f, 0.42f, 0.5f) };
            Color[] hairs = { new Color(0.45f, 0.28f, 0.16f), new Color(0.6f, 0.38f, 0.18f), new Color(0.62f, 0.3f, 0.18f) };
            casts = new Cast[citizens.Length + 3];
            for (int i = 0; i < casts.Length; i++)
            {
                int k = i - citizens.Length;
                HordeActor actor = k < 0 ? citizens[i] : (k == 0 ? policeman : (k == 1 ? rifleman : bazookaman));
                Color first = k < 0 ? shirts[i % 3] : (k == 0 ? policeColor : armyColor), second = k < 0 ? hairs[i % 3] : first * 0.35f;
                casts[i] = new Cast { actor = actor, material = Dress(actor, first, second, Vector4.one), matrices = new Matrix4x4[Mathf.Max(1, humanSlots)], rows = new Vector4[Mathf.Max(1, humanSlots)] };
            }
        }

        bool Figures { get { return figureMaterials != null && detail != HordeDetail.Boxes; } }

        /// <summary>For measuring on a phone: the next kind of mesh.</summary>
        public void ToggleDetail()
        {
            detail = (HordeDetail)(((int)detail + 1) % 5);
        }

        /// <summary>The mesh for a horde of this size.</summary>
        Mesh Body(HordeActor actor)
        {
            int step = detail == HordeDetail.Auto ? bodyStep : (int)detail - 1;
            return step == 2 && actor.tiny != null ? actor.tiny : (step >= 1 && actor.light != null ? actor.light : actor.mesh);
        }

        public RenderParams Params(Material material, bool shadow)
        {
            return Params(material, shadow && realShadows ? ShadowCastingMode.On : ShadowCastingMode.Off);
        }

        public RenderParams Params(Material material, ShadowCastingMode shadows)
        {
            return new RenderParams(material) { worldBounds = drawBounds, shadowCastingMode = shadows, receiveShadows = false };
        }

        void BuildLook()
        {
            zombieMesh = HordeMeshes.Zombie();
            blobMesh = HordeMeshes.Disc(0.42f);
            drawBounds = new Bounds(new Vector3(worldCenter.x, 15f, worldCenter.y), new Vector3(worldSize.x + 60f, 60f, worldSize.y + 60f));
            Shader.SetGlobalVector("_HordeAmbient", RenderSettings.ambientLight.linear);

            Color dark = new Color(0.1f, 0.11f, 0.14f);
            zombieMaterials = new Material[variants];
            for (int v = 0; v < variants; v++)
            {
                Color cloth = v < plainLooks ? ColorOf(clothes != null && v < clothes.Length ? clothes[v] : null, Color.gray) : (v == plainLooks ? policeColor : armyColor) * 0.8f;
                Color skin = ColorOf(skins != null && skins.Length > 0 ? skins[v % skins.Length] : null, Color.green);
                zombieMaterials[v] = Tint("Zombie " + v, cloth, skin, dark, 0f);
            }
            humanMeshes[0] = HordeMeshes.Civilian();
            humanMeshes[1] = HordeMeshes.Policeman();
            humanMeshes[2] = HordeMeshes.Soldier(false);
            humanMeshes[3] = HordeMeshes.Soldier(true);
            humanMaterials[0] = Tint("Civilian", civilianClothes, civilianSkin, dark, 0f);
            humanMaterials[1] = Tint("Policeman", policeColor, civilianSkin, dark, 0f);
            humanMaterials[2] = Tint("Gun Soldier", armyColor, civilianSkin, dark, 0f);
            humanMaterials[3] = Tint("Bazooka Soldier", bazookaColor, civilianSkin, dark, 0f);

            // on a phone the pipeline cuts shadows off at 50 m, closer than the camera stands behind a big horde
            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && !Application.isEditor)
            {
                savedShadowDistance = urp.shadowDistance;
                urp.shadowDistance = 110f;
            }

            // the leader: bigger, glowing, with a ring under his feet so the eye always finds him
            GameObject a = new GameObject("Alpha");
            a.transform.SetParent(transform, false);
            alpha = a.transform;
            GameObject body = new GameObject("Body");
            body.transform.SetParent(alpha, false);
            body.transform.localScale = Vector3.one * 1.3f;
            body.AddComponent<MeshFilter>().sharedMesh = zombieMesh;
            alphaMaterial = Tint("Alpha", ColorOf(alphaClothes, Color.green), ColorOf(alphaSkin, Color.green), dark, 0.7f);
            alphaBody = body.AddComponent<MeshRenderer>();
            alphaBody.sharedMaterial = alphaMaterial;
            alphaBody.shadowCastingMode = realShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            MakeDisc("Ring", alpha, 1.9f);
            BuildFigures();
            if (zombie != null)
            {
                Destroy(alphaMaterial);
                alphaMaterial = Dress(zombie, ColorOf(alphaClothes, Color.green), ColorOf(alphaSkin, Color.green), Vector4.one);
                alphaMaterial.SetFloat("_Glow", 0.6f);
                body.GetComponent<MeshFilter>().sharedMesh = zombie.mesh;
                alphaBody.sharedMaterial = alphaMaterial;
                alphaBlock = new MaterialPropertyBlock();
            }

            steeringMarker = MakeDisc("Steering Point", transform, 1.1f);
            markerA = MakeDisc("Wing Right", transform, 1.4f);
            markerB = MakeDisc("Wing Left", transform, 1.4f);
            markerA.gameObject.SetActive(false);
            markerB.gameObject.SetActive(false);
        }

        Transform MakeDisc(string discName, Transform parent, float diameter)
        {
            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = discName;
            Destroy(disc.GetComponent<Collider>());
            disc.transform.SetParent(parent, false);
            disc.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            disc.transform.localScale = new Vector3(diameter, 0.012f, diameter);
            MeshRenderer r = disc.GetComponent<MeshRenderer>();
            r.sharedMaterial = markerMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return disc.transform;
        }

        // ------------------------------------------------------------------ public controls

        /// <summary>How many the + button adds: big steps once the horde is big.</summary>
        public int MoreStep { get { return stage != null ? (count < 300 ? 50 : 250) : (count < 600 ? 100 : 500); } }

        /// <summary>Add zombies (or take some away with a negative number). Applied at the start of the next frame.</summary>
        public void AddZombies(int amount)
        {
            pendingAdd += amount;
        }

        /// <summary>Split the horde into two wings, or call them back. Applied at the start of the next frame.</summary>
        public void ToggleSplit()
        {
            pendingSplitToggle = !pendingSplitToggle;
        }

        /// <summary>Switch between leader control and group control. Applied at the start of the next frame.</summary>
        public void ToggleControl()
        {
            pendingControlToggle = !pendingControlToggle;
        }

        // ------------------------------------------------------------------ what the other parts ask for

        public float2 Middle { get { return new float2(Centroid.x, Centroid.z); } }
        public bool WithEnemies { get { return withPolice || withArmy; } }
        /// <summary>Not switched off for a test? 1 = police, 2 = rifle, 3 = bazooka.</summary>
        public bool Allowed(int kind) { return kind == 1 ? withPolice : withArmy; }
        public bool AllowedCar(bool truck) { return withCars && (truck ? withArmy : withPolice); }

        /// <summary>The nearest place inside the map, this far from its edge.</summary>
        public float2 InWorld(float2 p, float margin)
        {
            return math.clamp(p, grid.origin + margin, grid.origin + new float2(worldSize.x, worldSize.y) - margin);
        }

        /// <summary>Is a car on its way to the horde, or somebody with a gun close to it?</summary>
        public bool InDanger { get { return (vehicles != null && vehicles.Closest < 34f) || (threats != null && threats.Closest < 7f); } }
        /// <summary>Circle around the middle that holds everybody.</summary>
        public float Radius { get { return hordeRadius; } }
        public int SoldierSlots { get { return humanSlots - CivilianSlots; } }

        /// <summary>Metres to the nearest wall, negative inside one.</summary>
        public float DistanceAt(float2 p)
        {
            return grid.SampleDistance(distance, p).x;
        }

        public bool Sees(float2 a, float2 b, float need)
        {
            return HordeMath.Sees(grid, distance, a, b, need);
        }

        /// <summary>Something to climb for this frame. Returns its number for <see cref="OnHouse"/>, or -1 when there are too many.</summary>
        public int AddHouse(HouseShape shape)
        {
            if (houseCount >= MaxHouses) return -1;
            houses[houseCount] = shape;
            return houseCount++;
        }

        public int OnHouse(int index)
        {
            return index >= 0 && index < MaxHouses ? onHouse[index] : 0;
        }

        /// <summary>How high up the highest zombie on it is, in metres.</summary>
        public float PeakOn(int index)
        {
            return index >= 0 && index < MaxHouses ? peak[index] : 0f;
        }

        /// <summary>A place in the human arrays for one more policeman or soldier, or -1.</summary>
        public int FreeSoldier()
        {
            for (int i = CivilianSlots; i < humanSlots; i++) if (civKind[i] == Nobody) return i;
            return -1;
        }

        /// <summary>People who were in a building that fell: one after the other they come out of the ruins, as zombies.</summary>
        public void Rise(float2 centre, float2 half, int people, byte kind)
        {
            for (int k = 0; k < people; k++)
            {
                int i = count;
                NewZombie(centre + (random.NextFloat2() * 2f - 1f) * half * 0.9f, random.NextFloat(0f, 6.283f), split ? (count & 1) : 0, LookOf(kind));
                if (count == i) break;
                float wait = random.NextFloat(0.05f, 0.75f);
                born[i] = -2.2f * wait;     // HordeMatrixJob: 2.2 per second
                stun[i] = wait + 0.45f;     // stands still until it is all there
                room[i] = -1.5f * wait;     // and does not push anybody before that
            }
            Infected += people;
            Recount();
        }

        /// <summary>The horde jumps for joy for this many seconds.</summary>
        public void Cheer(float seconds)
        {
            if (cheerAge < 0f || cheerAge > cheerFor + 1f) cheerAge = cheerFor = 0f;
            cheerFor = Mathf.Max(cheerFor, cheerAge + seconds);
        }

        /// <summary>Slow motion for a moment, in real seconds. It glides in and out, a sudden change would look like a hitch.</summary>
        public void Slow(float scale, float seconds)
        {
            if (seconds <= 0f) return;
            slowTo = slowFor > 0f ? Mathf.Min(slowTo, scale) : scale;
            slowFor = Mathf.Max(slowFor, seconds);
        }

        void StepSlow()
        {
            if (slowFor <= 0f && slowNow >= 1f) return;
            float dt = Time.unscaledDeltaTime;
            slowFor -= dt;
            slowNow = slowFor > 0f ? Mathf.MoveTowards(slowNow, slowTo, dt / 0.06f) : Mathf.MoveTowards(slowNow, 1f, dt / 0.25f);
            Time.timeScale = slowNow;
        }

        /// <summary>Put the horde in the next test area.</summary>
        public void NextArea()
        {
            if (areas != null && areas.Length > 0) pendingArea = (Area + 1) % areas.Length;
        }

        public void GoToArea(int index)
        {
            if (areas != null && index >= 0 && index < areas.Length) pendingArea = index;
        }

        public void ToggleShadows()
        {
            realShadows = !realShadows;
            alphaBody.shadowCastingMode = realShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }

        int LeaderIndex { get { return control == HordeControl.Leader ? 0 : -1; } }

        public void SetSplit(bool on)
        {
            if (on != (split ^ pendingSplitToggle)) pendingSplitToggle = !pendingSplitToggle;
        }

        /// <summary>Pack radius for this many zombies standing shoulder to shoulder.</summary>
        public float PackRadius(int zombies)
        {
            float spacing = settings.radius * 2f * settings.packLooseness;
            return spacing * Mathf.Sqrt(Mathf.Max(zombies, 1) * 0.866f / Mathf.PI);
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            scheduled = false;
            StepSlow();
            if (stage != null) stage.Before();
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0.00001f) return;
            lastDt = dt;
            KeepUp(dt);
            if (count <= 0) return;

            watch.Restart();
            ApplyPending();

            HordeTuning tune = settings.ToTuning();
            if (control == HordeControl.Group)
            {
                tune.follow = settings.groupFollow;
                tune.catchUp = settings.groupCatchUp;
            }

            // stick -> world, relative to where the camera looks
            Vector2 move = input != null ? input.Move : Vector2.zero;
            float yaw = cameraTransform != null ? cameraTransform.eulerAngles.y * Mathf.Deg2Rad : 0f;
            float2 right = new float2(Mathf.Cos(yaw), -Mathf.Sin(yaw));
            float2 forward = new float2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            float2 wish = (right * move.x + forward * move.y) * settings.leaderSpeed;

            // what the horde gathers around: the leader, or in group control an unseen point tied to the middle of the horde
            if (control == HordeControl.Group) MoveSteeringPoint(wish, move.sqrMagnitude > 0.01f, tune.radius, dt);
            float2 lp = Focus();
            float2 lv = control == HordeControl.Leader ? velA[0] : anchorVel;

            if (math.lengthsq(lv) > 0.5f)
            {
                float2 want = math.normalize(lv);
                leaderForward = math.normalizesafe(math.lerp(leaderForward, want, 1f - Mathf.Exp(-6f * dt)), want);
            }

            if (split)
            {
                // the two wings keep their own side even when the leader turns around
                float2 side = new float2(leaderForward.y, -leaderForward.x);
                if (math.dot(side, splitAxis) < 0f) side = -side;
                splitAxis = math.normalizesafe(math.lerp(splitAxis, side, 1f - Mathf.Exp(-3f * dt)), side);
                float2 back = -leaderForward * settings.splitBack;
                float width = Mathf.Max(settings.splitWidth, PackRadius(Mathf.Max(countA, countB)) + 1.5f);
                targetA = March(lp, lp + splitAxis * width + back, tune.radius + 0.35f);
                targetB = March(lp, lp - splitAxis * width + back, tune.radius + 0.35f);
            }
            else
            {
                targetA = lp;
                targetB = lp;
            }

            // group control: the paths lead to a place ahead of everybody, so whoever comes to a wall already knows the way round it
            float2 goalA = targetA, goalB = targetB;
            if (control == HordeControl.Group && math.lengthsq(wish) > 1f)
            {
                float2 way = math.normalize(wish);
                float far = PackRadius(split ? Mathf.Max(countA, countB) : count) + 3f;
                goalA = Ahead(targetA, way, far, tune.radius);
                if (split) goalB = Ahead(targetB, way, far, tune.radius);
            }
            UpdateFlow(flowLayerA, goalA, tune.radius * 1.6f, flowDirty);
            if (split) UpdateFlow(flowLayerB, goalB, tune.radius * 1.6f, flowDirty);
            flowDirty = false;

            houseCount = 0;
            if (buildings != null) buildings.Before(lp, wish, dt);
            if (vehicles != null) vehicles.Before();
            if (Planning != null) Planning();

            JobHandle hash = new BuildHashJob
            {
                count = count, origin = grid.origin, invCell = 1f / HashCell, width = hashWidth, height = hashHeight,
                pos = posA, cellStart = cellStart, sorted = sorted, agentCell = agentCell,
            }.Schedule();

            // hits come first: who is knocked down in this frame does not walk in this frame
            JobHandle ready = hash;
            shapesInJob = shapeCount;
            if (shapesInJob > 0)
            {
                ready = new HitJob { shapeCount = shapesInJob, immune = LeaderIndex, shapes = shapes, pos = posA, height = heightA, seed = seed, hit = hit, stun = stun, shove = shove, calm = calm }.Schedule(count, 64, hash);
            }

            int carCount = vehicles != null ? MaxCars : 0;
            float2 margin = new float2(navCell, navCell);
            float2 boundsMin = grid.origin + margin;
            float2 boundsMax = grid.origin + new float2(worldSize.x, worldSize.y) - margin;
            JobHandle sim = new HordeSimJob
            {
                dt = dt, t = tune, grid = grid, distance = distance,
                flowA = flowLayerA.front, flowB = split ? flowLayerB.front : flowLayerA.front,
                hashOrigin = grid.origin, hashInvCell = 1f / HashCell, hashWidth = hashWidth, hashHeight = hashHeight,
                cellStart = cellStart, sorted = sorted,
                posIn = posA, velIn = velA, headingIn = headA, speedMul = speedMul, group = group,
                posOut = posB, velOut = velB, headingOut = headB, calm = calm,
                targetA = targetA, targetB = targetB,
                packA = PackRadius(split ? countA : count - 1), packB = PackRadius(split ? countB : count - 1),
                leaderWish = wish, leaderVel = lv, leaderIndex = LeaderIndex, time = Time.time, frame = Time.frameCount,
                civPos = civPosA, civKind = civKind, civCount = humanSlots,
                seed = seed, chaseTarget = chaseTarget, chaseTimer = chaseTimer,
                cars = carSegments, carCount = carCount, carRadius = HordeVehicles.CarRadius,
                houses = houses, houseCount = houseCount, heightIn = heightA, heightOut = heightB, stun = stun, shove = shove, lift = lift, room = room,
                boundsMin = boundsMin, boundsMax = boundsMax, thrifty = (byte)(count >= thriftyFrom ? 1 : 0),
            }.Schedule(count, 32, ready);

            JobHandle slots = new SlotJob { count = count, stride = stride, look = look, slot = slot, perVariant = perVariant }.Schedule();
            JobHandle draw = new HordeMatrixJob
            {
                dt = dt, zombieSpeed = settings.zombieSpeed, smoothing = 22f, leaderIndex = LeaderIndex,
                time = Time.time, cheerAge = cheerAge, cheerFor = cheerFor, pace = pace, busy = busy, lie = lie, born = born,
                pos = posB, vel = velB, heading = headB, height = heightB, stun = stun, seed = seed, slot = slot,
                renderPos = renderPos, phase = phase, matrices = matrices, blobs = blobs,
                figures = (byte)(Figures ? 1 : 0), spans = figureSpans, acts = acts, rows = figureRows,
            }.Schedule(count, 64, JobHandle.CombineDependencies(sim, slots));

            JobHandle people = default(JobHandle);
            if (humanSlots > 0)
            {
                humanStats[0] = new HumanStats { flee = civilianFear, fleeShare = 1f, walk = civilianWalkSpeed, run = civilianRunSpeed };
                if (threats != null) threats.FillStats(humanStats);
                people = new HumanJob
                {
                    dt = dt, time = Time.time, frame = Time.frameCount, grid = grid, distance = distance, flow = flowLayerA.front,
                    hashOrigin = grid.origin, hashInvCell = 1f / HashCell, hashWidth = hashWidth, hashHeight = hashHeight,
                    cellStart = cellStart, sorted = sorted, zombiePos = posA, zombieCount = count,
                    hordeMiddle = Middle, hordeRadius = hordeRadius, stats = humanStats,
                    kind = civKind, home = civHome, hunts = civHunts, posIn = civPosA, headingIn = civHeadA, posOut = civPosB, headingOut = civHeadB,
                    caught = civCaught, aim = civAim, fright = civFright, firstSoldier = CivilianSlots, total = humanSlots,
                    cars = carSegments, carCount = carCount, carRadius = HordeVehicles.CarRadius,
                    infectRadius = infectRadius, radius = tune.radius, boundsMin = boundsMin, boundsMax = boundsMax,
                }.Schedule(humanSlots, 8, hash);
            }

            JobHandle after = StatsJob(posB, heightB).Schedule(sim);
            if (carCount > 0)
            {
                after = JobHandle.CombineDependencies(after, new CarSwarmJob { count = count, reach = HordeVehicles.CarRadius + 1.1f, cars = carSegments, pos = posB, swarm = carSwarm }.Schedule(carCount, 1, sim));
            }

            frameHandle = JobHandle.CombineDependencies(draw, people, after);
            JobHandle.ScheduleBatchedJobs();
            if (measureFullCost) frameHandle.Complete();
            scheduled = true;
            watch.Stop();
        }

        HordeStatsJob StatsJob(NativeArray<float2> positions, NativeArray<float> heights)
        {
            return new HordeStatsJob { count = count, focus = Focus(), reach = PackRadius(count) * 1.25f + 1.5f, houses = houses, houseCount = houseCount, onHouse = onHouse, peak = peak, pos = positions, height = heights, result = stats };
        }

        /// <summary>
        /// Keeps the path directions to a target fresh without making the frame wait: the job runs beside the game for as long
        /// as it needs and its result is picked up when it is done. Only a jump or a split waits for it.
        /// </summary>
        void UpdateFlow(FlowLayer f, float2 target, float clearance, bool now)
        {
            if (f.running && (now || f.handle.IsCompleted))
            {
                f.handle.Complete();
                f.running = false;
                Swap(ref f.front, ref f.back);
            }
            f.age += Time.deltaTime;
            int cell = grid.IndexOf(target);
            if (f.running || (!now && (cell == f.cell || f.age < 0.08f))) return;
            // mostly only as far as the horde reaches. What is further away keeps its direction, and every eighth time all of it is new
            bool whole = now || f.map != MapVersion || f.turn++ % 8 == 0;
            f.cell = cell;
            f.map = MapVersion;
            f.age = 0f;
            f.handle = new FlowFieldJob
            {
                grid = grid, target = target, clearance = clearance, maxCost = whole ? 1300 : Mathf.Min(1300, (int)(PackRadius(count) * 50f) + 300),
                blocked = blocked, distance = distance, before = f.front, cost = f.cost, flow = f.back,
            }.Schedule();
            f.running = true;
            if (!now) return;
            f.handle.Complete();
            f.running = false;
            Swap(ref f.front, ref f.back);
        }

        static void StopFlow(FlowLayer f)
        {
            f.handle.Complete();
            f.running = false;
        }

        void LateUpdate()
        {
            if (scheduled)
            {
                watch.Start();
                frameHandle.Complete();
                scheduled = false;
                Swap(ref posA, ref posB);
                Swap(ref velA, ref velB);
                Swap(ref headA, ref headB);
                Swap(ref heightA, ref heightB);
                blobCount = count;
                for (int v = 0; v < variants; v++) drawCounts[v] = perVariant[v];
                if (humanSlots > 0)
                {
                    Swap(ref civPosA, ref civPosB);
                    Swap(ref civHeadA, ref civHeadB);
                }
                ReadBack();
                ApplyHits();
                Infect();
                RespawnCivilians();
                if (cheerAge >= 0f) cheerAge = cheerAge > cheerFor + 1.5f ? -1f : cheerAge + lastDt;
                if (threats != null) threats.Step(lastDt);
                if (vehicles != null) vehicles.Step(lastDt);
                if (buildings != null) buildings.After(lastDt);
                if (stage != null) stage.Step(lastDt);
                if (effects != null)
                {
                    effects.Step(lastDt);
                    effects.AppendCorpses(matrices, stride, drawCounts, figureRows, Figures ? zombie.Span(HordeMove.Fall) : Vector4.zero);
                }
                AppendPeople();
                watch.Stop();
                simSmoothed = Mathf.Lerp(simSmoothed, (float)watch.Elapsed.TotalMilliseconds, 0.1f);
                SimMilliseconds = simSmoothed;
            }
            else if (count <= 0)
            {
                // nobody left: the stage and the last dust still go on
                for (int v = 0; v < variants; v++) drawCounts[v] = 0;
                if (stage != null) stage.Step(Time.deltaTime);
                if (effects != null)
                {
                    effects.Step(Time.deltaTime);
                    effects.AppendCorpses(matrices, stride, drawCounts, figureRows, Figures ? zombie.Span(HordeMove.Fall) : Vector4.zero);
                }
                blobCount = 0;
                AppendPeople();
            }
            Shader.SetGlobalVector("_HordeGlow", new Vector4(LeaderPosition.x, 1f, LeaderPosition.z, control == HordeControl.Leader ? 1.6f : 0f));
            Render();
        }

        static void Swap<T>(ref NativeArray<T> a, ref NativeArray<T> b) where T : struct
        {
            NativeArray<T> t = a;
            a = b;
            b = t;
        }

        /// <summary>Things the camera, the HUD and the leader object need, read once the jobs are done.</summary>
        void ReadBack()
        {
            if (count <= 0) return;
            float2 lp = Focus();
            float2 lv = control == HordeControl.Leader ? velA[0] : anchorVel;
            LeaderPosition = new Vector3(lp.x, 0f, lp.y);
            LeaderVelocity = new Vector3(lv.x, 0f, lv.y);
            Centroid = new Vector3(stats[0].x, 0f, stats[0].y);
            core = stats[1];
            Core = new Vector3(core.x, 0f, core.y);
            Extent = stats[2].x * 1.7f;
            hordeRadius = stats[2].y;

            if (alpha != null && control == HordeControl.Leader)
            {
                float speed = math.length(lv);
                alphaPhase += (1.2f + speed * 2.1f) * Time.deltaTime;
                float s = Mathf.Sin(alphaPhase);
                float moving = Mathf.Clamp01(speed / 2.5f);
                alpha.position = new Vector3(lp.x, 0f, lp.y);
                Transform body = alpha.GetChild(0);
                bool stands = alphaBlock == null;
                body.localPosition = new Vector3(0f, stands ? Mathf.Abs(s) * 0.1f * moving : 0f, 0f);
                body.rotation = Quaternion.Euler(0f, headA[0] * Mathf.Rad2Deg, 0f) * (stands ? Quaternion.Euler(4f + 10f * moving, 0f, s * (2f + 8f * moving)) : Quaternion.identity);
                if (!stands)
                {
                    alphaBlock.SetVector(RowsId, new Vector4(zombie.At(HordeMove.Idle, Mathf.Repeat(Time.time / 4.7f, 1f)), zombie.At(HordeMove.Run, Mathf.Repeat(alphaPhase / (2f * Mathf.PI), 1f)), moving, 0f));
                    alphaBody.SetPropertyBlock(alphaBlock);
                }
            }
            if (steeringMarker != null)
            {
                steeringMarker.gameObject.SetActive(control == HordeControl.Group && showSteeringPoint);
                steeringMarker.position = new Vector3(lp.x, 0.03f, lp.y);
            }
            if (markerA != null)
            {
                markerA.gameObject.SetActive(split);
                markerB.gameObject.SetActive(split);
                markerA.position = new Vector3(targetA.x, 0.03f, targetA.y);
                markerB.position = new Vector3(targetB.x, 0.03f, targetB.y);
            }
        }

        static void DrawMany(RenderParams look, Mesh mesh, NativeArray<Matrix4x4> all, int first, int number)
        {
            for (int s = 0; s < number; s += 1023) Graphics.RenderMeshInstanced(look, mesh, 0, all, Mathf.Min(1023, number - s), first + s);
        }

        MaterialPropertyBlock Block()
        {
            if (blocksUsed == blocks.Count) blocks.Add(new MaterialPropertyBlock());
            return blocks[blocksUsed++];
        }

        /// <summary>Zombies of one colour: every one of them has his place and the moment he is in.</summary>
        void DrawFigures(Material material, Mesh mesh, int first, int number)
        {
            for (int s = 0; s < number; s += InOneDraw)
            {
                int n = Mathf.Min(InOneDraw, number - s);
                NativeArray<Vector4>.Copy(figureRows.Reinterpret<Vector4>(), first + s, rowBuffer, 0, n);
                RenderParams look = Params(material, true);
                look.matProps = Block();
                look.matProps.SetVectorArray(RowsId, rowBuffer);
                Graphics.RenderMeshInstanced(look, mesh, 0, matrices, n, first + s);
            }
        }

        void DrawFigures(Cast c)
        {
            for (int s = 0; s < c.count; s += InOneDraw)
            {
                int n = Mathf.Min(InOneDraw, c.count - s);
                System.Array.Copy(c.rows, s, rowBuffer, 0, n);
                RenderParams look = Params(c.material, true);
                look.matProps = Block();
                look.matProps.SetVectorArray(RowsId, rowBuffer);
                Graphics.RenderMeshInstanced(look, Body(c.actor), 0, c.matrices, n, s);
            }
        }

        /// <summary>One draw per zombie colour, one per kind of human, one for all blob shadows.</summary>
        void Render()
        {
            if (zombieMesh == null) return;
            blocksUsed = 0;
            // up at once, down only when it has shrunk for good
            if (count >= (bodyStep >= 2 ? tinyFrom * 0.85f : tinyFrom)) bodyStep = 2;
            else bodyStep = count >= (bodyStep >= 1 ? lightFrom * 0.85f : lightFrom) ? 1 : 0;
            bool figures = Figures;
            for (int v = 0; v < variants; v++)
            {
                if (drawCounts[v] <= 0) continue;
                if (figures) DrawFigures(figureMaterials[v], Body(v < plainLooks ? zombie : (v == plainLooks ? (zombiePolice != null ? zombiePolice : zombie) : (zombieArmy != null ? zombieArmy : zombie))), v * stride, drawCounts[v]);
                else DrawMany(Params(zombieMaterials[v], true), zombieMesh, matrices, v * stride, drawCounts[v]);
            }
            for (int c = 0; casts != null && c < casts.Length; c++)
            {
                if (casts[c].count > 0) DrawFigures(casts[c]);
            }
            for (int k = 0; k < HumanKinds; k++)
            {
                for (int s = 0; s < humanDraw[k]; s += 1023) Graphics.RenderMeshInstanced(Params(humanMaterials[k], true), humanMeshes[k], 0, humanMatrices[k], Mathf.Min(1023, humanDraw[k] - s), s);
            }
            if (!realShadows && blobMaterial != null && blobCount > 0) DrawMany(Params(blobMaterial, false), blobMesh, blobs, 0, blobCount);
            if (threats != null) threats.Render();
            if (vehicles != null) vehicles.Render();
            if (buildings != null) buildings.Render();
            if (effects != null) effects.Render();
        }

        // ------------------------------------------------------------------ changes between frames

        void ApplyPending()
        {
            if (pendingControlToggle)
            {
                pendingControlToggle = false;
                SwitchControl();
            }
            if (pendingArea >= 0)
            {
                UseArea(pendingArea);
                pendingArea = -1;
                MoveAll(EntryPoint());
            }
            if (pendingAdd != 0)
            {
                if (pendingAdd > 0) Spawn(pendingAdd, Focus());
                else
                {
                    count = Mathf.Max(1, count + pendingAdd);
                    Recount();
                }
                pendingAdd = 0;
                targetCount = count;
            }
            if (pendingSplitToggle)
            {
                pendingSplitToggle = false;
                ApplySplit(!split);
            }
        }

        float2 Focus()
        {
            return control == HordeControl.Leader ? posA[0] : anchor;
        }

        /// <summary>
        /// Group control: the stick moves an unseen point and the horde gathers around it. In the open the horde is as fast as the
        /// point. When walls hold up a part of it the point goes on with the rest at full speed and the others stream after it; a
        /// soft leash slows it down when it gets too far ahead of them. It drifts back to the middle when the stick is released,
        /// so the group stops where it stands.
        /// </summary>
        void MoveSteeringPoint(float2 wish, bool steering, float radius, float dt)
        {
            float leash = PackRadius(count) * settings.groupLeash + 4f;
            if (buildings != null) leash += buildings.LeashBonus; // long enough to pull the horde off a building
            float2 fromCore = anchor - core;
            float away = math.length(fromCore), taut = 0f;
            if (steering && away > 0.01f) taut = math.smoothstep(leash * 0.5f, leash, away) * math.saturate(math.dot(fromCore / away, math.normalizesafe(wish)) * 1.5f);
            anchorVel = math.lerp(anchorVel, wish * (1f - settings.groupWait * taut), 1f - Mathf.Exp(-settings.leaderAccel * dt));
            anchor += anchorVel * dt;
            if (!steering)
            {
                // back to the middle, but slowly: when the horde is strung out the last ones come up to it, not the other way round
                float2 back = (core - anchor) * (1f - Mathf.Exp(-settings.groupRecenter * dt));
                float step = math.length(back), most = settings.leaderSpeed * 0.3f * dt;
                anchor += step > most ? back * (most / step) : back;
            }
            fromCore = anchor - core;
            away = math.length(fromCore);
            if (away > leash) anchor = core + fromCore / away * leash;

            // steering into an obstacle with open ground behind it: the point goes through, the zombies find their way around
            bool touching = grid.SampleDistance(distance, anchor).x < radius + 0.2f;
            if (!touching) passing = false;
            else if (!passing && steering && (buildings == null || !buildings.StandsAt(anchor, 1.5f)) && OpenGroundAhead(wish, radius)) passing = true;

            for (int it = 0; it < 2 && !passing; it++)
            {
                float3 s = grid.SampleDistance(distance, anchor);
                float pen = radius + 0.2f - s.x;
                float len = math.length(s.yz);
                if (pen <= 0f || len < 0.0001f) break;
                float2 n = s.yz / len;
                anchor += n * pen;
                // slide along the wall: the horde copies this speed, it should not press into the wall
                float into = math.dot(anchorVel, n);
                if (into < 0f) anchorVel -= n * into;
            }
            float2 margin = new float2(navCell * 2f, navCell * 2f);
            anchor = math.clamp(anchor, grid.origin + margin, grid.origin + new float2(worldSize.x, worldSize.y) - margin);
        }

        /// <summary>
        /// The free place this far ahead, or the last one before something too thick to go round, a building or the edge of the map.
        /// </summary>
        float2 Ahead(float2 from, float2 way, float far, float radius)
        {
            float2 best = from;
            float thick = 0f;
            for (float d = 1f; d <= far + settings.groupPassThrough; d += 0.5f)
            {
                float2 p = from + way * d;
                if (grid.SampleDistance(distance, p).x > radius + 0.3f)
                {
                    best = p;
                    thick = 0f;
                    if (d >= far) break;
                    continue;
                }
                thick += 0.5f;
                if (thick > settings.groupPassThrough || (buildings != null && buildings.StandsAt(p, 0.5f))) break;
            }
            return best;
        }

        bool OpenGroundAhead(float2 wish, float radius)
        {
            if (settings.groupPassThrough <= 0f || math.lengthsq(wish) < 0.01f) return false;
            float2 dir = math.normalize(wish);
            for (float d = 0.5f; d <= settings.groupPassThrough; d += 0.5f)
            {
                if (grid.SampleDistance(distance, anchor + dir * d).x > radius + 0.3f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ civilians

        /// <summary>Put somebody on the map. hunts: goes after the horde by himself instead of keeping his place.</summary>
        public void SetHuman(int at, byte kind, float2 p, float facing, bool hunts = false)
        {
            civPosA[at] = p;
            civHeadA[at] = facing;
            civAim[at] = default(float3);
            civCaught[at] = 0;
            civKind[at] = kind;
            civHome[at] = p;
            civHunts[at] = (byte)(hunts ? 1 : 0);
            civFright[at] = 0f;
        }

        public bool HumanRuns(int at) { return civFright[at] > 0f; }
        public byte HumanKind(int at) { return civKind[at]; }
        public float3 HumanAim(int at) { return civAim[at]; }
        public float2 HumanPosition(int at) { return civPosA[at]; }

        void AddCivilian(float2 awayFrom, float minDistance)
        {
            if (civCount >= CivilianSlots) return;
            int free = 0;
            while (free < CivilianSlots && civKind[free] != Nobody) free++;
            if (free >= CivilianSlots) return;
            float2 size = new float2(worldSize.x, worldSize.y);
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float2 p = grid.origin + random.NextFloat2() * size;
                if (gatherings != null && gatherings.childCount > 0 && attempt < 20 && random.NextFloat() < gathered)
                {
                    Vector3 spot = gatherings.GetChild(random.NextInt(0, gatherings.childCount)).position;
                    p = new float2(spot.x, spot.z) + random.NextFloat2Direction() * (Mathf.Sqrt(random.NextFloat()) * 5.5f);
                }
                if (distance[grid.IndexOf(p)] < 1f || math.distance(p, awayFrom) < minDistance) continue;
                SetHuman(free, 0, p, random.NextFloat(0f, 6.283f));
                civCount++;
                return;
            }
        }

        /// <summary>Everybody a zombie has reached becomes a zombie on the spot.</summary>
        void Infect()
        {
            bool any = false;
            for (int i = 0; i < humanSlots; i++)
            {
                if (civCaught[i] == 0 || civKind[i] == Nobody) continue;
                float2 p = civPosA[i];
                NewZombie(p, civHeadA[i], split && math.distancesq(p, targetB) < math.distancesq(p, targetA) ? 1 : 0, LookOf(civKind[i]));
                if (effects != null) effects.Bite(p);
                civKind[i] = Nobody;
                civCaught[i] = 0;
                if (i < CivilianSlots) civCount--;
                Infected++;
                any = true;
            }
            if (any) Recount();
        }

        void RespawnCivilians()
        {
            if (!civilianRespawn || civCount >= CivilianSlots) return;
            civRespawnTimer -= lastDt;
            if (civRespawnTimer > 0f) return;
            civRespawnTimer = civilianEvery;
            AddCivilian(Focus(), civilianDistance);
        }

        void AppendPeople()
        {
            for (int k = 0; k < HumanKinds; k++) humanDraw[k] = 0;
            for (int c = 0; casts != null && c < casts.Length; c++) casts[c].count = 0;
            bool figures = casts != null && detail != HordeDetail.Boxes;
            if (viewCamera != null) GeometryUtility.CalculateFrustumPlanes(viewCamera, view);
            for (int i = 0; i < humanSlots; i++)
            {
                int k = civKind[i];
                if (k == Nobody) continue;
                float2 p = civPosA[i];
                if (viewCamera != null && !InView(new Vector3(p.x, 0.7f, p.y)))
                {
                    humanWas[i] = p;
                    continue;
                }
                float half = civHeadA[i] * 0.5f;
                Quaternion turn = new Quaternion(0f, Mathf.Sin(half), 0f, Mathf.Cos(half));
                if (figures) AppendFigure(i, k, p, turn);
                else humanMatrices[k][humanDraw[k]++] = Matrix4x4.TRS(new Vector3(p.x, 0f, p.y), turn, Vector3.one);
                blobs[blobCount++] = Matrix4x4.Translate(new Vector3(p.x, 0.03f, p.y));
            }
        }

        /// <summary>With some room: the camera moves after this.</summary>
        bool InView(Vector3 p)
        {
            for (int i = 0; i < 6; i++) if (view[i].GetDistanceToPoint(p) < -3f) return false;
            return true;
        }

        /// <summary>One of the people: stands, walks, runs or shoots, and glides from one into the other.</summary>
        void AppendFigure(int i, int kind, float2 p, Quaternion turn)
        {
            Cast c = casts[kind == 0 ? i % citizens.Length : citizens.Length + kind - 1];
            float dt = Mathf.Max(lastDt, 0.0001f), fast = math.distance(p, humanWas[i]) / dt;
            humanWas[i] = p;
            if (fast > 12f) fast = 0f; // was put here just now
            float pace = humanPace[i] = Mathf.Lerp(humanPace[i], fast, 1f - Mathf.Exp(-10f * dt));
            humanPhase[i] = Mathf.Repeat(humanPhase[i] + dt * (0.55f + pace * 0.3f), 1f);
            Vector3 a = humanAct[i]; // x = now, y = before, z = how far from one to the other
            float next = kind != 0 && civAim[i].z > 0.5f ? 3f : (pace > (a.x == 2f ? 2.3f : 2.9f) ? 2f : (pace > (a.x == 1f ? 0.25f : 0.5f) ? 1f : 0f));
            a.z = Mathf.Min(a.z + dt * 7f, 1f);
            if (next != a.x && a.z >= 1f) a = new Vector3(next, a.x, 0f);
            humanAct[i] = a;
            c.rows[c.count] = new Vector4(PersonRow(c.actor, (HordeMove)(int)a.y, i), PersonRow(c.actor, (HordeMove)(int)a.x, i), Mathf.SmoothStep(0f, 1f, a.z), 0f);
            c.matrices[c.count++] = Matrix4x4.TRS(new Vector3(p.x, 0f, p.y), turn, Vector3.one);
        }

        float PersonRow(HordeActor actor, HordeMove move, int i)
        {
            Vector4 span = actor.Span(move);
            return span.x + span.y * (move == HordeMove.Walk || move == HordeMove.Run ? humanPhase[i] : Mathf.Repeat(Time.time / span.z + i * 0.37f, 1f));
        }

        void SwitchControl()
        {
            passing = false;
            if (control == HordeControl.Leader)
            {
                control = HordeControl.Group;
                anchor = posA[0];
                anchorVel = velA[0];
            }
            else
            {
                // the zombie nearest the steering point becomes the leader
                int nearest = 0;
                float best = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    float d = math.distancesq(posA[i], anchor);
                    if (d < best)
                    {
                        best = d;
                        nearest = i;
                    }
                }
                SwapZombies(0, nearest);
                control = HordeControl.Leader;
            }
            group[0] = 0;
            Recount();
            ApplyControlLook();
            flowDirty = true;
        }

        void SwapZombies(int a, int b)
        {
            if (a == b || count >= maxCount) return;
            CopyZombie(a, count); // the place behind the last one is free
            CopyZombie(b, a);
            CopyZombie(count, b);
        }

        void ApplyControlLook()
        {
            if (alpha != null) alpha.gameObject.SetActive(control == HordeControl.Leader);
        }

        void Spawn(int amount, float2 around)
        {
            amount = Mathf.Min(amount, maxCount - count);
            if (amount <= 0) return;
            float spread = PackRadius(count + amount);
            for (int k = 0; k < amount; k++) NewZombie(count == 0 ? around : FindSpot(around, spread), random.NextFloat(-0.6f, 0.6f), split ? (count & 1) : 0);
            Recount();
        }

        float2 FindSpot(float2 around, float spread)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float2 candidate = around + random.NextFloat2Direction() * Mathf.Sqrt(random.NextFloat()) * spread;
                if (distance[grid.IndexOf(candidate)] > settings.radius && Clear(around, candidate)) return candidate;
            }
            return around;
        }

        /// <summary>Colour of the zombie this human turns into: policemen and soldiers keep their uniform. -1 = any.</summary>
        int LookOf(byte kind)
        {
            return kind == 0 || kind == Nobody ? -1 : (kind == 1 ? plainLooks : plainLooks + 1);
        }

        void NewZombie(float2 p, float facing, int wing, int uniform = -1)
        {
            if (count >= maxCount) return;
            int i = count++;
            posA[i] = p;
            renderPos[i] = p;
            velA[i] = float2.zero;
            headA[i] = facing;
            heightA[i] = 0f;
            speedMul[i] = 1f + random.NextFloat(-1f, 1f) * settings.speedVariation;
            phase[i] = random.NextFloat(0f, 6.283f);
            calm[i] = 0f;
            chaseTimer[i] = 0f;
            chaseTarget[i] = -1;
            seed[i] = random.NextInt(0, 100000);
            look[i] = (byte)(uniform >= 0 ? uniform : random.NextInt(0, plainLooks));
            stun[i] = 0f;
            shove[i] = float2.zero;
            lift[i] = pace[i] = busy[i] = lie[i] = 0f;
            acts[i] = new float4(0f, 0f, 1f, 0f);
            room[i] = born[i] = 1f;
            group[i] = (byte)wing;
        }

        void CopyZombie(int from, int to)
        {
            posA[to] = posA[from];
            renderPos[to] = renderPos[from];
            velA[to] = velA[from];
            headA[to] = headA[from];
            heightA[to] = heightA[from];
            speedMul[to] = speedMul[from];
            phase[to] = phase[from];
            calm[to] = calm[from];
            chaseTimer[to] = chaseTimer[from];
            chaseTarget[to] = chaseTarget[from];
            seed[to] = seed[from];
            look[to] = look[from];
            stun[to] = stun[from];
            shove[to] = shove[from];
            lift[to] = lift[from];
            room[to] = room[from];
            pace[to] = pace[from];
            busy[to] = busy[from];
            lie[to] = lie[from];
            acts[to] = acts[from];
            born[to] = born[from];
            group[to] = group[from];
        }

        /// <summary>Put the whole horde somewhere else at once.</summary>
        void MoveAll(float2 to)
        {
            anchor = to;
            core = to;
            anchorVel = float2.zero;
            passing = false;
            float spread = PackRadius(count);
            for (int i = 0; i < count; i++)
            {
                float2 p = i == 0 ? to : FindSpot(to, spread);
                posA[i] = p;
                renderPos[i] = p;
                velA[i] = float2.zero;
                heightA[i] = 0f;
                calm[i] = 0f;
                chaseTimer[i] = 0f;
                stun[i] = 0f;
                shove[i] = float2.zero;
                lift[i] = busy[i] = lie[i] = 0f;
                born[i] = 1f;
            }
            if (buildings != null) buildings.RestoreAll();
            flowDirty = true;
            Jumps++;
        }

        void UseArea(int index)
        {
            Area = index;
            if (areas == null || index >= areas.Length) return;
            Transform path = areas[index].Find("Path");
            if (input != null && path != null) input.UsePath(path);
        }

        float2 EntryPoint()
        {
            Transform entry = areas != null && Area < areas.Length ? areas[Area].Find("Entry") : spawnPoint;
            Vector3 p = entry != null ? entry.position : transform.position;
            return new float2(p.x, p.z);
        }

        /// <summary>Reinforcements when the refill is on, and a fresh horde a moment after the last zombie has fallen.</summary>
        void KeepUp(float dt)
        {
            if (count <= (control == HordeControl.Leader ? 1 : 0))
            {
                if (!comeBack || targetCount <= 1) return; // the end, or somebody asked for a horde this small
                wipeTimer += dt;
                if (wipeTimer < 1.5f) return;
                wipeTimer = 0f;
                float2 at = EntryPoint();
                MoveAll(at);
                Spawn(targetCount - count, at);
                return;
            }
            wipeTimer = 0f;
            if (!refill || count >= targetCount)
            {
                refillDebt = 0f;
                return;
            }
            refillDebt += dt * 60f;
            int n = Mathf.Min((int)refillDebt, targetCount - count);
            refillDebt -= n;
            if (n > 0) Spawn(n, core);
        }

        // ------------------------------------------------------------------ hits

        /// <summary>Kill every zombie inside this shape on the next frame. The owner is the number of a car, or -1.</summary>
        public void QueueHit(HitShape shape, int owner)
        {
            if (shapeCount >= MaxShapes) return;
            shapeOwner[shapeCount] = owner;
            shapes[shapeCount++] = shape;
        }

        void ApplyHits()
        {
            if (shapesInJob <= 0) return;
            bool any = false;
            // from the back, so the zombie that moves into the gap has been looked at already
            for (int i = count - 1; i >= 0; i--)
            {
                int s = hit[i];
                if (s == 0) continue;
                if (effects != null) effects.Body(posA[i], headA[i], look[i], HordeMatrixJob.SizeOf(seed[i]), shapes[s - 1]);
                if (vehicles != null) vehicles.OnKill(shapeOwner[s - 1]);
                int last = --count;
                if (i != last) CopyZombie(last, i);
                Lost++;
                if (shapes[s - 1].plough != 0) LostToCars++;
                else if (shapes[s - 1].knockRadius > 0f) LostToBlasts++;
                else LostToGuns++;
                any = true;
            }
            shapeCount = 0;
            shapesInJob = 0;
            if (any) Recount();
        }

        public bool AnyZombieNear(float2 p, float reach)
        {
            for (int i = 0; i < count; i++)
            {
                if (math.distancesq(posA[i], p) < reach * reach) return true;
            }
            return false;
        }

        void ApplySplit(bool on)
        {
            split = on;
            if (on)
            {
                // cut the horde down the middle along the way the leader faces: right half and left half
                splitAxis = new float2(leaderForward.y, -leaderForward.x);
                float2 lp = Focus();
                List<float> sides = new List<float>(count);
                for (int i = 1; i < count; i++) sides.Add(math.dot(posA[i] - lp, splitAxis));
                List<float> ordered = new List<float>(sides);
                ordered.Sort();
                float median = ordered.Count > 0 ? ordered[ordered.Count / 2] : 0f;
                for (int i = 1; i < count; i++) group[i] = (byte)(sides[i - 1] >= median ? 0 : 1);
            }
            else
            {
                for (int i = 0; i < count; i++) group[i] = 0;
            }
            group[0] = 0;
            Recount();
            flowDirty = true;
        }

        void Recount()
        {
            countA = 0;
            countB = 0;
            for (int i = 0; i < count; i++)
            {
                if (i == LeaderIndex) continue;
                if (group[i] == 0) countA++;
                else countB++;
            }
        }

        /// <summary>Walk from a to b and stop just before the first wall.</summary>
        float2 March(float2 a, float2 b, float keep)
        {
            float len = math.distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (navCell * 0.5f)));
            float2 last = a;
            for (int s = 1; s <= steps; s++)
            {
                float2 p = math.lerp(a, b, s / (float)steps);
                if (grid.SampleDistance(distance, p).x < keep) break;
                last = p;
            }
            return last;
        }

        bool Clear(float2 a, float2 b)
        {
            float len = math.distance(a, b);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / (navCell * 0.8f)));
            for (int s = 1; s <= steps; s++)
            {
                if (distance[grid.IndexOf(math.lerp(a, b, s / (float)steps))] < settings.radius * 0.7f) return false;
            }
            return true;
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.5f);
            Gizmos.DrawWireCube(new Vector3(worldCenter.x, 0.5f, worldCenter.y), new Vector3(worldSize.x, 1f, worldSize.y));
            if (!blocked.IsCreated) return;
            Gizmos.color = new Color(1f, 0.25f, 0.2f, 0.45f);
            Vector3 size = new Vector3(navCell, 0.05f, navCell) * 0.9f;
            for (int y = 0; y < grid.height; y++)
            {
                for (int x = 0; x < grid.width; x++)
                {
                    if (blocked[y * grid.width + x] == 0) continue;
                    Gizmos.DrawCube(new Vector3(grid.origin.x + (x + 0.5f) * navCell, 0.05f, grid.origin.y + (y + 0.5f) * navCell), size);
                }
            }
        }
#endif
    }
}
