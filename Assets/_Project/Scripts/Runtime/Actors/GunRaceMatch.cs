using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Gun race (27 Dec 2026). Everyone against everyone with the same list of guns, starting at the pistol. A kill gives you the next gun,
    /// a death puts you one back. Whoever kills with the last gun of the list wins. Nothing lies around, nobody drops anything.
    /// </summary>
    public class GunRaceMatch : GameMode
    {
        public static new GunRaceMatch I { get; private set; }

        [Tooltip("The list, from the first gun to the last.")]
        public WeaponDefinition[] guns = new WeaponDefinition[0];
        [Tooltip("Where fighters come back: the place farthest from everybody else is taken.")]
        public Transform[] starts = new Transform[0];

        readonly Dictionary<Soldier, int> steps = new Dictionary<Soldier, int>();
        readonly Dictionary<BotController, float> thinkAt = new Dictionary<BotController, float>();
        readonly Dictionary<BotController, Soldier> prey = new Dictionary<BotController, Soldier>();
        bool lastGunCalled;
        float started;

        public override bool DropsGuns { get { return false; } }
        public override bool OwnNames { get { return true; } }
        public override string PointsName { get { return "GUN"; } }
        public override int PointsOf(Soldier s, int kills) { return StepOf(s) + 1; }
        public Soldier Winner { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            I = this;
        }

        protected override void OnDestroy()
        {
            if (I == this) I = null;
            base.OnDestroy();
        }

        void Start()
        {
            started = Time.time;
            Scatter();
            Say("A KILL = THE NEXT GUN", Gold);
        }

        /// <summary>Everybody starts somewhere else every time, no two in the same place.</summary>
        void Scatter()
        {
            GameManager gm = GameManager.I;
            if (gm == null || starts.Length < gm.FighterCount) return;
            var free = new List<Transform>(starts);
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                int k = Random.Range(0, free.Count);
                Vector3 p = free[k].position;
                free.RemoveAt(k);
                if (s == null) continue;
                if (DestructibleTerrain.I != null) p.y = DestructibleTerrain.I.SampleHeight(p) + 0.1f;
                s.motor.Teleport(p);
                Vector3 inward = MathUtil.Flat(-p);
                s.transform.rotation = Quaternion.LookRotation(inward.sqrMagnitude > 0.1f ? inward : Vector3.forward);
            }
            if (gm.player != null && GameCamera.I != null) GameCamera.I.SetTarget(gm.player.transform, true);
        }

        public int StepOf(Soldier s)
        {
            int n;
            return s != null && steps.TryGetValue(s, out n) ? n : 0;
        }

        public override WeaponDefinition StartGun(Soldier s)
        {
            return guns.Length == 0 ? null : guns[Mathf.Clamp(StepOf(s), 0, guns.Length - 1)];
        }

        /// <summary>The best of the others: who, and how far.</summary>
        public Soldier Leader(Soldier except, out int step)
        {
            GameManager gm = GameManager.I;
            Soldier best = null;
            step = -1;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || s == except || StepOf(s) <= step) continue;
                step = StepOf(s);
                best = s;
            }
            return best;
        }

        void Update()
        {
            if (Over || Player == null) return;
            int far;
            Soldier lead = Leader(Player, out far);
            int mine = StepOf(Player);
            string status = lead == null ? "" : far > mine ? lead.displayName + " IS AHEAD: GUN " + (far + 1) + " OF " + guns.Length : far == mine ? "NECK AND NECK WITH " + lead.displayName : "YOU ARE IN THE LEAD";
            Show("", status);
        }

        public override void OnSoldierDied(Soldier s, DamageInfo info)
        {
            if (Over) return;
            Soldier killer = GameManager.Killer(info);
            // one back, whoever did it
            int was = StepOf(s);
            if (was > 0) steps[s] = was - 1;
            if (s.isPlayer && was > 0 && Hud.I != null) Sfx.Play(SfxId.StepDown, s.transform.position);
            if (killer == null || killer == s || killer.team == s.team) return;
            int next = StepOf(killer) + 1;
            if (next >= guns.Length)
            {
                Finish(killer);
                return;
            }
            steps[killer] = next;
            // killed by somebody who is dead himself by now: he comes back with the new gun
            if (killer.IsAlive) killer.holder.EquipUnlimited(guns[next]);
            if (killer.isPlayer)
            {
                Sfx.Play(SfxId.StepUp, killer.transform.position, 1f, 1f + next * 0.04f);
                Vfx.SpawnTinted(VfxId.FlagBurst, killer.transform.position + Vector3.up * 0.3f, Quaternion.identity, 0.7f, guns[next].tierColor);
            }
            if (next == guns.Length - 1)
            {
                if (killer.isPlayer) Say("LAST GUN! ONE MORE KILL", Gold);
                else if (!lastGunCalled)
                {
                    lastGunCalled = true;
                    Say(killer.displayName + " HAS THE LAST GUN!", Red);
                }
                Sfx.Play(SfxId.Alert, Player != null ? Player.transform.position : killer.transform.position);
            }
        }

        public override Transform PickSpawn(Soldier s)
        {
            GameManager gm = GameManager.I;
            Transform best = null;
            float bestD = -1f;
            for (int i = 0; i < starts.Length; i++)
            {
                if (starts[i] == null) continue;
                float near = 60f;
                for (int k = 0; gm != null && k < gm.FighterCount; k++)
                {
                    Soldier o = gm.Fighter(k);
                    if (o == null || o == s || !o.IsAlive) continue;
                    near = Mathf.Min(near, MathUtil.Flat(o.transform.position - starts[i].position).magnitude);
                }
                near += Random.value * 5f;
                if (near <= bestD) continue;
                bestD = near;
                best = starts[i];
            }
            return best;
        }

        /// <summary>Nobody hides in this mode: every bot goes for the nearest of the others.</summary>
        public override bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 2f;
            urgent = false;
            if (Over) return false;
            float at;
            Soldier who;
            if (!thinkAt.TryGetValue(bot, out at) || Time.time > at || !prey.TryGetValue(bot, out who) || who == null || !who.IsAlive)
            {
                thinkAt[bot] = Time.time + Random.Range(3f, 6f);
                who = null;
                float best = float.MaxValue;
                GameManager gm = GameManager.I;
                for (int i = 0; i < gm.FighterCount; i++)
                {
                    Soldier o = gm.Fighter(i);
                    if (o == null || o == s || !o.IsAlive) continue;
                    float d = MathUtil.Flat(o.transform.position - s.transform.position).magnitude * Random.Range(0.6f, 1.7f);
                    if (d >= best) continue;
                    best = d;
                    who = o;
                }
                prey[bot] = who;
            }
            if (who == null) return false;
            goal = who.transform.position;
            return true;
        }

        void Finish(Soldier winner)
        {
            Over = true;
            Winner = winner;
            Won = winner.isPlayer;
            steps[winner] = guns.Length - 1;
            int place = 1;
            GameManager gm = GameManager.I;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier o = gm.Fighter(i);
                if (o != null && o != Player && (o == winner || StepOf(o) > StepOf(Player))) place++;
            }
            ResultTitle = Won ? "VICTORY!" : winner.displayName + " WINS";
            ResultLine = Won ? "THE WHOLE LIST IN " + Clock(Time.time - started) : "YOU GOT TO GUN " + (StepOf(Player) + 1) + " OF " + guns.Length + "   -   #" + place;
            Show("", "");
            GameFeel.SlowMotion(0.3f, 1.4f);
            if (Won) Sfx.Play(SfxId.LootEpic, Player.transform.position);
            StartCoroutine(RestartAfter(restartDelay));
        }
    }
}
