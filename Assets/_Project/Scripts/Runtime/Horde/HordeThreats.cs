using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.Horde
{
    [System.Serializable]
    public class HordeGunStats
    {
        [Tooltip("How far he shoots, in metres. Shown on the ground when the horde comes near.")]
        public float range = 9.5f;
        [Tooltip("Seconds between two shots, or between two bursts.")]
        public float pause = 1.1f;
        [Tooltip("Shots in one go.")]
        public int burst = 1;
        [Range(0f, 1f)] public float accuracy = 0.55f;
        [Tooltip("A zombie closer than this makes him run away.")]
        public float fear = 4.5f;
        [Tooltip("Share of them that runs. The others stand their ground.")]
        [Range(0f, 1f)] public float runners = 0.65f;
        public float walkSpeed = 2.6f;
        public float runSpeed = 4.3f;
    }

    /// <summary>
    /// Policemen with pistols, soldiers with rifles, soldiers with bazookas. They only shoot at what is inside their range and in
    /// sight, and most of them back off when the horde gets close; that part, walking and looking, runs in HumanJob. This script
    /// decides when they shoot, moves the rockets and shows the ranges and the place a rocket will hit. In the test areas they
    /// stand at the <see cref="HordePost"/> objects, in a stage they come out of the cars and hunt the horde.
    /// </summary>
    public class HordeThreats : MonoBehaviour
    {
        [Tooltip("Test areas only: the HordePost objects.")]
        public Transform postsRoot;

        public HordeGunStats pistol = new HordeGunStats();
        public HordeGunStats rifle = new HordeGunStats { range = 12f, pause = 1.9f, burst = 3, accuracy = 0.6f, fear = 5.5f, runners = 0.7f, runSpeed = 4.2f };
        public HordeGunStats bazooka = new HordeGunStats { range = 17f, pause = 5f, accuracy = 1f, fear = 6.5f, runners = 0.8f, walkSpeed = 2.3f, runSpeed = 3.9f };

        [Header("Rockets")]
        public float rocketSpeed = 13f;
        [Tooltip("Inside this some of the zombies die. The others are thrown over.")]
        public float killRadius = 1.7f;
        [Range(0f, 1f)] public float killShare = 0.3f;
        [Tooltip("Inside this everybody is thrown over.")]
        public float knockRadius = 3.6f;
        [Tooltip("He does not shoot at anything closer than this.")]
        public float bazookaNear = 6f;
        [Tooltip("How many rockets can be in the air at once, all together.")]
        public int mostRockets = 2;
        [Tooltip("Seconds he takes aim before the shot.")]
        public float aimTime = 0.45f;

        [Header("Calm")]
        [Tooltip("Shortest time between two shots of the whole force. Keeps it readable when there are many.")]
        public float shotGap = 0.09f;
        [Tooltip("In the test areas a new one takes the post after this many seconds.")]
        public float respawn = 9f;

        class Soldier
        {
            public HordePost post;
            public float cooldown, aiming, away;
            public int left;
        }

        struct Rocket { public float2 from, to; public float t, duration; }

        HordeManager m;
        Soldier[] soldiers = new Soldier[0];
        readonly Rocket[] rockets = new Rocket[12];
        int rocketCount;
        float quiet;
        uint salts = 500000;
        HordeBatch rocketBatch;
        Mesh cube;
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x77a1u);
        readonly int[] alive = new int[HordeManager.HumanKinds];

        /// <summary>Metres between the edge of the horde and the nearest place that somebody can shoot at. Below zero = in range.</summary>
        public float Closest { get; private set; } = 999f;

        /// <summary>How many of this kind there are (1 = police, 2 = rifle, 3 = bazooka).</summary>
        public int Alive(int kind) { return alive[kind]; }

        /// <summary>Called by the manager once its arrays exist.</summary>
        public void Init(HordeManager manager)
        {
            m = manager;
            soldiers = new Soldier[m.SoldierSlots];
            for (int i = 0; i < soldiers.Length; i++) soldiers[i] = new Soldier();
            cube = HordeMeshes.Cube(0);
            rocketBatch = new HordeBatch(cube, m.Tint("Rocket", new Color(1f, 0.42f, 0.16f), Color.white, Color.black, 0.7f), rockets.Length);
        }

        void OnDestroy()
        {
            if (cube != null) Destroy(cube);
            if (rocketBatch != null) rocketBatch.Free();
        }

        /// <summary>Everybody gone. In the test areas every post gets its man again.</summary>
        public void Clear()
        {
            rocketCount = 0;
            for (int k = 0; k < alive.Length; k++) alive[k] = 0;
            for (int i = 0; i < soldiers.Length; i++)
            {
                soldiers[i].post = null;
                soldiers[i].away = soldiers[i].aiming = 0f;
                m.SetHuman(m.CivilianSlots + i, HordeManager.Nobody, new float2(1e4f, 1e4f), 0f);
            }
            if (postsRoot == null) return;
            int next = 0;
            foreach (HordePost post in postsRoot.GetComponentsInChildren<HordePost>())
            {
                if (post.IsCar || next >= soldiers.Length) continue;
                soldiers[next].post = post;
                Man(next++);
            }
        }

        void Man(int i)
        {
            HordePost post = soldiers[i].post;
            if (!m.Allowed((int)post.kind))
            {
                soldiers[i].away = respawn - 0.5f; // back soon after he is switched on again
                return;
            }
            Ready(soldiers[i]);
            m.SetHuman(m.CivilianSlots + i, (byte)post.kind, new float2(post.transform.position.x, post.transform.position.z), post.transform.eulerAngles.y * Mathf.Deg2Rad);
        }

        void Ready(Soldier s)
        {
            s.cooldown = random.NextFloat(0.4f, 1.3f);
            s.aiming = 0f;
            s.away = 0f;
            s.left = 0;
        }

        /// <summary>Somebody gets out of a car and goes after the horde. kind: 1 = police, 2 = rifle, 3 = bazooka.</summary>
        public bool Drop(byte kind, float2 at, float facing)
        {
            int slot = m.FreeSoldier();
            if (slot < 0) return false;
            Ready(soldiers[slot - m.CivilianSlots]);
            m.SetHuman(slot, kind, at, facing, true);
            return true;
        }

        HordeGunStats StatsOf(int kind)
        {
            return kind == 1 ? pistol : (kind == 2 ? rifle : bazooka);
        }

        public void FillStats(NativeArray<HumanStats> stats)
        {
            for (int k = 1; k < HordeManager.HumanKinds; k++)
            {
                HordeGunStats s = StatsOf(k);
                stats[k] = new HumanStats { range = s.range, flee = s.fear, fleeShare = s.runners, walk = s.walkSpeed, run = s.runSpeed };
            }
        }

        /// <summary>One step, on the main thread, after the horde jobs of this frame are done.</summary>
        public void Step(float dt)
        {
            quiet -= dt;
            for (int k = 0; k < alive.Length; k++) alive[k] = 0;
            Closest = 999f;
            for (int i = 0; i < soldiers.Length; i++)
            {
                int slot = m.CivilianSlots + i;
                byte kind = m.HumanKind(slot);
                Soldier s = soldiers[i];
                if (kind != HordeManager.Nobody && !m.Allowed(kind))
                {
                    if (m.effects != null) m.effects.AddPuff(HordePuff.Smoke, new Vector3(m.HumanPosition(slot).x, 0.7f, m.HumanPosition(slot).y), Vector3.up, 1.2f, 0.5f);
                    m.SetHuman(slot, HordeManager.Nobody, new float2(1e4f, 1e4f), 0f);
                    kind = HordeManager.Nobody;
                    s.away = respawn - 0.5f;
                }
                if (kind == HordeManager.Nobody)
                {
                    if (s.post != null) ComeBack(i, dt);
                    continue;
                }
                alive[kind]++;
                HordeGunStats gun = StatsOf(kind);
                float2 at = m.HumanPosition(slot);
                bool runs = m.HumanRuns(slot);

                // his range shows as soon as the horde comes near it
                float edge = math.distance(at, m.Middle) - m.Radius - gun.range;
                Closest = Mathf.Min(Closest, edge);
                if (m.effects != null && edge < 8f) m.effects.ShowRange(at, gun.range, kind == 3, math.saturate(1f - edge / 8f) * (runs ? 0.35f : 1f));

                s.cooldown -= dt;
                float3 aim = m.HumanAim(slot);
                float2 to = aim.xy - at;
                float far = math.length(to);
                if (runs || aim.z < 0.5f || far < 0.1f)
                {
                    s.aiming = 0f;
                    s.left = 0;
                    continue;
                }
                float2 dir = to / far;
                if (kind == 3) Bazooka(s, gun, at, dir, aim.xy, far, dt);
                else Gun(s, gun, at, dir, aim.xy, kind == 2);
            }
            StepRockets(dt);
        }

        void ComeBack(int i, float dt)
        {
            Soldier s = soldiers[i];
            s.away += dt;
            if (s.away < respawn) return;
            if (m.AnyZombieNear(new float2(s.post.transform.position.x, s.post.transform.position.z), 7f)) s.away = respawn - 1f;
            else Man(i);
        }

        void Gun(Soldier s, HordeGunStats gun, float2 at, float2 dir, float2 target, bool isRifle)
        {
            if (s.cooldown > 0f || quiet > 0f) return;
            if (s.left <= 0) s.left = Mathf.Max(1, gun.burst);
            s.left--;
            s.cooldown = s.left > 0 ? 0.1f : gun.pause * random.NextFloat(0.85f, 1.2f);
            quiet = shotGap;
            float2 hit = target;
            if (random.NextFloat() < gun.accuracy) m.QueueHit(new HitShape { a = hit, b = hit, radius = 0.42f, killShare = 1f, power = isRifle ? 4.5f : 3.5f, push = dir, top = 3f, salt = ++salts }, -1);
            else hit += random.NextFloat2Direction() * 0.9f;
            Vector3 muzzle = new Vector3(at.x + dir.x * 0.95f, 0.72f, at.y + dir.y * 0.95f);
            if (m.effects != null)
            {
                m.effects.AddTracer(muzzle, new Vector3(hit.x, 0.6f, hit.y));
                m.effects.AddPuff(HordePuff.Fire, muzzle, Vector3.zero, 0.3f, 0.06f);
            }
            HordeSound.Play(isRifle ? SfxId.ShotRifle : SfxId.ShotPistol, muzzle, 0.45f);
        }

        void Bazooka(Soldier s, HordeGunStats gun, float2 at, float2 dir, float2 target, float far, float dt)
        {
            if (far < bazookaNear || (s.aiming <= 0f && (s.cooldown > 0f || rocketCount >= mostRockets)))
            {
                s.aiming = 0f;
                return;
            }
            Vector3 muzzle = new Vector3(at.x + dir.x * 0.9f, 1f, at.y + dir.y * 0.9f);
            s.aiming += dt;
            if (m.effects != null) m.effects.ShowAim(muzzle, new Vector3(target.x, 0.5f, target.y));
            if (s.aiming < aimTime) return;
            s.aiming = 0f;
            s.cooldown = gun.pause * random.NextFloat(0.85f, 1.2f);
            if (rocketCount >= rockets.Length) return;
            rockets[rocketCount++] = new Rocket { from = at + dir * 0.9f, to = target, duration = far / rocketSpeed };
            if (m.effects != null) m.effects.AddPuff(HordePuff.Smoke, new Vector3(at.x - dir.x, 1f, at.y - dir.y), new Vector3(-dir.x, 0.4f, -dir.y) * 2f, 0.8f, 0.4f);
            HordeSound.Play(SfxId.ShotRocket, muzzle, 0.7f);
        }

        void StepRockets(float dt)
        {
            for (int i = rocketCount - 1; i >= 0; i--)
            {
                Rocket r = rockets[i];
                r.t += dt / math.max(r.duration, 0.05f);
                if (r.t >= 1f)
                {
                    m.QueueHit(new HitShape { a = r.to, b = r.to, radius = killRadius, killShare = killShare, knockRadius = knockRadius, knockShare = 0.9f, power = 8.5f, top = 3f, salt = ++salts }, -1);
                    if (m.effects != null) m.effects.Explode(r.to, killRadius * 1.35f);
                    rockets[i] = rockets[--rocketCount];
                    continue;
                }
                rockets[i] = r;
                if (m.effects == null) continue;
                m.effects.ShowMark(r.to, killRadius + 0.3f, r.t);
                m.effects.AddPuff(HordePuff.Smoke, Place(r, r.t), new Vector3(0f, 0.3f, 0f), 0.3f, 0.3f);
            }
        }

        static Vector3 Place(Rocket r, float t)
        {
            float2 p = math.lerp(r.from, r.to, t);
            return new Vector3(p.x, Mathf.Lerp(1f, 0.4f, t) + Mathf.Sin(t * Mathf.PI) * 1.6f, p.y);
        }

        public void Render()
        {
            if (m == null) return;
            rocketBatch.count = 0;
            for (int i = 0; i < rocketCount; i++)
            {
                Vector3 p = Place(rockets[i], rockets[i].t);
                Vector3 ahead = Place(rockets[i], rockets[i].t + 0.02f) - p;
                rocketBatch.Add(Matrix4x4.TRS(p, Quaternion.LookRotation(ahead.sqrMagnitude > 1e-6f ? ahead : Vector3.forward), new Vector3(0.26f, 0.26f, 0.85f)));
            }
            rocketBatch.Draw(m);
        }
    }
}
