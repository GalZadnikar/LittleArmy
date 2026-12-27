using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Battle royale (27 Dec 2026). Everyone alone, everyone somewhere else every time, all with a pistol and nothing on. Crates hold better
    /// guns, vests and helmets, and whoever falls leaves what he had. No respawns, the last one standing wins.
    /// A storm closes in: it stands still for a while (the map shows where the next circle will be), then moves there. Outside it hurts,
    /// a little at first and a lot at the end, and no vest helps.
    /// </summary>
    public class RoyaleMatch : GameMode
    {
        public static new RoyaleMatch I { get; private set; }

        [System.Serializable]
        public class Stage
        {
            [Tooltip("Seconds the storm stands still.")]
            public float wait = 30f;
            [Tooltip("Seconds it takes to move to the next circle.")]
            public float move = 20f;
            [Tooltip("Radius of the next circle (meters).")]
            public float radius = 30f;
            [Tooltip("Health a second it costs to stand outside during this stage.")]
            public float damage = 40f;
        }

        [Tooltip("Places to start; everybody gets one at random. At least as many as fighters.")]
        public Transform[] starts = new Transform[0];
        public float firstRadius = 66f;
        public Stage[] stages = new Stage[0];
        public StormWall wall;
        [Tooltip("How far a bot walks for loot.")]
        public float lootRange = 24f;

        public Vector3 Center { get; private set; }
        public float Radius { get; private set; }
        public Vector3 NextCenter { get; private set; }
        public float NextRadius { get; private set; }
        public bool Moving { get; private set; }
        /// <summary>Seconds until the storm starts or stops moving.</summary>
        public float Left { get; private set; }
        public int Total { get; private set; }

        public override bool RespawnsEnabled { get { return false; } }
        public override float LootRange { get { return lootRange; } }
        public override bool OwnNames { get { return true; } }

        [Tooltip("Share of the damage bots do to each other.")]
        [Range(0.2f, 1f)] public float botAgainstBot = 0.5f;
        public override float BotAgainstBot { get { return botAgainstBot; } }

        [Tooltip("The first seconds are for looking around: bots do not look for a fight yet.")]
        public float calm = 28f;

        public override float SightOf(Soldier s, float normal)
        {
            float t = Time.time - started;
            if (t < calm) return Mathf.Min(normal, 3f);
            // then only whoever is close, for as long again (and longer with nothing but the pistol)
            if (t < calm * (s.holder.Unlimited ? 3f : 2f)) return Mathf.Min(normal, 9f);
            return normal;
        }

        int stage = -1;
        Vector3 fromCenter;
        float fromRadius, nextHurt, started;
        readonly Dictionary<BotController, Vector3> roam = new Dictionary<BotController, Vector3>();
        readonly Dictionary<BotController, float> roamUntil = new Dictionary<BotController, float>();

        protected override void Awake()
        {
            base.Awake();
            I = this;
            Radius = NextRadius = firstRadius;
        }

        protected override void OnDestroy()
        {
            if (I == this) I = null;
            base.OnDestroy();
        }

        void Start()
        {
            started = Time.time;
            GameManager gm = GameManager.I;
            Total = gm != null ? gm.FighterCount : 0;
            Scatter(gm);
            Center = NextCenter = DestructibleTerrain.I != null ? MathUtil.Flat(DestructibleTerrain.I.transform.position) : Vector3.zero;
            NextStage();
            Say("LAST ONE STANDING", Gold);
        }

        /// <summary>Everybody somewhere else.</summary>
        void Scatter(GameManager gm)
        {
            if (gm == null || starts.Length == 0) return;
            var free = new List<Transform>(starts);
            for (int i = 0; i < Total && free.Count > 0; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null) continue;
                int k = Random.Range(0, free.Count);
                Transform at = free[k];
                free.RemoveAt(k);
                Vector3 p = at.position;
                if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p) + 0.1f;
                s.motor.Teleport(p);
                s.transform.rotation = Quaternion.LookRotation(MathUtil.Flat(-p).sqrMagnitude > 0.1f ? MathUtil.Flat(-p) : Vector3.forward);
            }
            if (gm.player != null && GameCamera.I != null) GameCamera.I.SetTarget(gm.player.transform, true);
        }

        void NextStage()
        {
            stage++;
            Moving = false;
            Center = NextCenter;
            Radius = NextRadius;
            if (stage >= stages.Length)
            {
                Left = 0f;
                return;
            }
            Stage s = stages[stage];
            Left = s.wait;
            NextRadius = s.radius;
            // somewhere inside this circle, and on the part of the map one can walk on
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector3 c = Center;
            // the last ones do not fight it out in the lake
            for (int tries = 0; tries < 16; tries++)
            {
                Vector2 r = Random.insideUnitCircle * Mathf.Max(0f, Radius - NextRadius) * 0.85f;
                c = Center + new Vector3(r.x, 0f, r.y);
                if (NextRadius > 24f || terrain == null || terrain.SampleHeight(c) > -0.6f) break;
            }
            if (terrain != null)
            {
                Vector2 half = terrain.HalfSize - Vector2.one * (terrain.rimWidth + Mathf.Min(10f, NextRadius * 0.5f));
                c.x = Mathf.Clamp(c.x, -half.x, half.x);
                c.z = Mathf.Clamp(c.z, -half.y, half.y);
            }
            NextCenter = c;
        }

        /// <summary>Meters outside the circle (negative = inside).</summary>
        public float Outside(Vector3 p)
        {
            return MathUtil.Flat(p - Center).magnitude - Radius;
        }

        public override bool LootHere(Vector3 point)
        {
            // not in the storm, and not where it will be in a moment
            if (Outside(point) > -1.5f) return false;
            return !(Moving || Left < 8f) || MathUtil.Flat(point - NextCenter).magnitude < NextRadius;
        }

        int Alive()
        {
            GameManager gm = GameManager.I;
            int n = 0;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s != null && s.health.IsAlive) n++;
            }
            return n;
        }

        void Update()
        {
            if (!Over) RunStorm();
            if (wall != null) wall.Set(Center, Radius);
            if (Over) return;
            HurtOutside();
            int alive = Alive();
            Soldier player = Player;
            string status;
            if (player != null && player.IsAlive && Outside(player.transform.position) > 0f) status = "<color=#FF6A5E>YOU ARE IN THE STORM - GET OUT</color>";
            else if (stage >= stages.Length) status = "FINAL FIGHT";
            else if (Moving) status = "THE STORM IS MOVING  " + Clock(Left);
            else status = "STORM MOVES IN  " + Clock(Left);
            Show("ALIVE " + alive, status);
            if (player != null && player.health.IsAlive && alive <= 1) Finish(true, 1);
        }

        void RunStorm()
        {
            if (stage >= stages.Length) return;
            Left -= Time.deltaTime;
            Stage s = stages[stage];
            if (!Moving)
            {
                if (Left > 0f) return;
                Moving = true;
                Left = s.move;
                fromCenter = Center;
                fromRadius = Radius;
                Say("THE STORM IS MOVING", new Color(0.8f, 0.6f, 1f));
                Sfx.Play(SfxId.Alert, Player != null ? Player.transform.position : Center, 0.8f, 0.8f);
                return;
            }
            float k = 1f - Mathf.Clamp01(Left / Mathf.Max(0.1f, s.move));
            Center = Vector3.Lerp(fromCenter, NextCenter, k);
            Radius = Mathf.Lerp(fromRadius, NextRadius, k);
            if (Left <= 0f) NextStage();
        }

        void HurtOutside()
        {
            if (Time.time < nextHurt) return;
            nextHurt = Time.time + 0.5f;
            GameManager gm = GameManager.I;
            float perSecond = stages.Length > 0 ? stages[Mathf.Clamp(stage, 0, stages.Length - 1)].damage : 50f;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.IsAlive || Outside(s.transform.position) <= 0f) continue;
                DamageInfo info = new DamageInfo();
                info.amount = perSecond * 0.5f;
                info.point = s.Center;
                info.team = Teams.Neutral;
                info.explosive = true;
                info.pure = true;
                s.health.TakeDamage(info);
                if (Over) return;
            }
        }

        public override bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 1f;
            urgent = false;
            if (Over) return false;
            Vector3 p = MathUtil.Flat(s.transform.position);
            Vector3 toNext = NextCenter - p;
            float beyondNext = toNext.magnitude - NextRadius;
            bool storm = Outside(p) > -2.5f;
            // as long as it takes to walk there, and a little more
            bool go = beyondNext > 0f && (Moving || Left < beyondNext / 2.6f + 3f);
            if (storm || go)
            {
                goal = beyondNext > 0f ? p + toNext.normalized * (beyondNext + Mathf.Min(4f, NextRadius * 0.6f)) : NextCenter;
                urgent = storm;
                return true;
            }
            // otherwise walk around where the next circle is, or go and look for somebody
            Vector3 at;
            float until;
            if (!roam.TryGetValue(bot, out at) || !roamUntil.TryGetValue(bot, out until) || Time.time > until || MathUtil.Flat(at - p).magnitude < 2f)
            {
                at = Somewhere(s);
                roam[bot] = at;
                roamUntil[bot] = Time.time + Random.Range(8f, 14f);
            }
            goal = at;
            return true;
        }

        Vector3 Somewhere(Soldier s)
        {
            // once half of them are gone they start to look for each other
            if (Alive() <= Mathf.Max(3, Total / 2) && Random.value < 0.6f)
            {
                Soldier near = null;
                float best = float.MaxValue;
                GameManager gm = GameManager.I;
                for (int i = 0; i < gm.FighterCount; i++)
                {
                    Soldier o = gm.Fighter(i);
                    if (o == null || o == s || !o.IsAlive) continue;
                    float d = MathUtil.Flat(o.transform.position - s.transform.position).sqrMagnitude * Random.Range(0.6f, 1.6f);
                    if (d >= best) continue;
                    best = d;
                    near = o;
                }
                if (near != null)
                {
                    Vector2 off = Random.insideUnitCircle * 5f;
                    return Dry(near.transform.position + new Vector3(off.x, 0f, off.y));
                }
            }
            Vector2 r = Random.insideUnitCircle * (NextRadius * 0.8f);
            return Dry(NextCenter + new Vector3(r.x, 0f, r.y));
        }

        static Vector3 Dry(Vector3 p)
        {
            Vector3 open;
            DestructibleTerrain t = DestructibleTerrain.I;
            if (t != null)
            {
                Vector2 half = t.HalfSize - Vector2.one * (t.rimWidth + 1f);
                p.x = Mathf.Clamp(p.x, -half.x, half.x);
                p.z = Mathf.Clamp(p.z, -half.y, half.y);
            }
            return NavGrid.I != null && NavGrid.I.NearestOpen(p, out open) ? open : p;
        }

        /// <summary>Badly hurt: away from whoever did it, but not into the storm.</summary>
        public override bool Refuge(Soldier s, out Vector3 point)
        {
            Vector3 p = s.transform.position;
            Vector3 away = s.LastAttacker != null ? MathUtil.Flat(p - s.LastAttacker.transform.position) : MathUtil.Flat(NextCenter - p);
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            point = p + away * 9f;
            Vector3 fromMiddle = MathUtil.Flat(point - Center);
            float room = Mathf.Max(1f, Radius - 3f);
            if (fromMiddle.magnitude > room) point = Center + fromMiddle.normalized * room;
            point = Dry(point);
            return true;
        }

        public override void OnSoldierDied(Soldier s, DamageInfo info)
        {
            if (Over) return;
            int alive = Alive();
            if (s.isPlayer) Finish(false, alive + 1);
            else if (Player != null && Player.health.IsAlive)
            {
                if (alive <= 1) Finish(true, 1);
                else if (alive <= 5) Say(alive + " LEFT", Gold);
            }
        }

        void Finish(bool won, int place)
        {
            if (Over) return;
            Over = true;
            Won = won;
            int kills = GameManager.I != null && Player != null ? GameManager.I.ScoreOf(Player).kills : 0;
            ResultTitle = won ? "VICTORY!" : "#" + place + " OF " + Total;
            ResultLine = (won ? "LAST ONE STANDING" : "YOU ARE OUT") + "   -   " + kills + (kills == 1 ? " KILL" : " KILLS") + "   -   " + Clock(Time.time - started);
            Show("", "");
            GameFeel.SlowMotion(0.3f, 1.4f);
            if (won) Sfx.Play(SfxId.LootEpic, Player.transform.position);
            StartCoroutine(RestartAfter(restartDelay));
        }
    }
}
