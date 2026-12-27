using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Flood royale: everyone for themselves, no respawns, last one standing wins.
    /// The zone is made of water. Holes deeper than the water line flood, bombs keep falling and dig more holes,
    /// and from early on the water line itself rises: first the flat ground goes under, then the hills one by one.
    /// Standing in water hurts and slows; a match lasts about a minute.
    /// </summary>
    [DefaultExecutionOrder(-75)]
    public class FloodRoyaleMatch : GameMode
    {
        [Header("Bombs from the sky")]
        [Tooltip("Quiet seconds at the start to grab guns.")]
        public float calmTime = 5f;
        public float bombInterval = 2.2f;
        [Tooltip("Interval by the time the flood is over.")]
        public float bombIntervalEnd = 1f;
        [Tooltip("Seconds the red ring is shown before the bomb lands.")]
        public float bombWarning = 1.5f;
        public ExplosionSpec bomb = new ExplosionSpec();
        public GameObject markerPrefab;

        [Header("Water")]
        [Tooltip("Holes deeper than this flood from the first second.")]
        public float startLiquidDepth = 0.6f;
        [Tooltip("Second at which the water line starts to rise.")]
        public float floodStart = 12f;
        public float floodDuration = 45f;
        [Tooltip("Where the water ends up, in meters above the flat ground.")]
        public float endLiquidHeight = 1.6f;
        public float waterDamagePerSecond = 110f;

        [Header("Fights (slower than in the team modes, so the flood gets to matter)")]
        [Tooltip("Everyone's health is multiplied by this.")]
        public float healthMul = 2f;
        public float botSightRange = 11f;
        public float botAimErrorDeg = 10f;
        public float botAttackPauseMin = 0.9f;
        public float botAttackPauseMax = 1.9f;

        public override bool RespawnsEnabled { get { return false; } }

        float started;
        float nextBomb;
        float nextApply;
        bool announcedBombs, announcedFlood;
        int total;

        void Start()
        {
            started = Time.time;
            nextBomb = calmTime;
            HoleRules.mode = HoleMode.Water;
            HoleRules.liquidDepth = startLiquidDepth;
            HoleRules.waterDamagePerSecond = waterDamagePerSecond;
            HoleRules.Apply();
            GameManager gm = GameManager.I;
            total = gm != null ? gm.FighterCount : 0;
            for (int i = 0; i < total; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null) continue;
                s.modeHealthMul = healthMul;
                s.ApplyClass(false);
                s.health.ResetHealth();
                BotController bot = s.GetComponent<BotController>();
                if (bot == null) continue;
                bot.sightRange = botSightRange;
                bot.aimErrorDeg = botAimErrorDeg;
                bot.attackPauseMin = botAttackPauseMin;
                bot.attackPauseMax = botAttackPauseMax;
            }
            Say("LAST ONE STANDING", Gold);
        }

        int AliveCount()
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
            if (Over) return;
            float t = Time.time - started;
            int alive = AliveCount();

            // ---- bombs
            if (t >= nextBomb)
            {
                float k = Mathf.Clamp01((t - calmTime) / Mathf.Max(1f, floodStart + floodDuration - calmTime));
                nextBomb = t + Mathf.Lerp(bombInterval, bombIntervalEnd, k) * Random.Range(0.75f, 1.25f);
                if (!announcedBombs)
                {
                    announcedBombs = true;
                    Say("INCOMING!", Red);
                }
                StartCoroutine(DropBomb());
            }

            // ---- rising water
            if (t >= floodStart)
            {
                if (!announcedFlood)
                {
                    announcedFlood = true;
                    Say("THE WATER IS RISING!", Blue);
                    GameCamera.Shake(0.3f);
                }
                if (Time.time >= nextApply)
                {
                    nextApply = Time.time + 0.15f;
                    float k = Mathf.Clamp01((t - floodStart) / Mathf.Max(1f, floodDuration));
                    HoleRules.liquidDepth = Mathf.Lerp(startLiquidDepth, -endLiquidHeight, k);
                    HoleRules.Apply();
                }
            }

            string status;
            if (t < calmTime) status = "GRAB A GUN - BOMBS IN " + Clock(calmTime - t);
            else if (t < floodStart) status = "DEEP HOLES FLOOD - WATER RISES IN " + Clock(floodStart - t);
            else status = "GET TO HIGH GROUND - WATER HURTS";
            Show("ALIVE " + alive + " / " + total, status);

            Soldier player = Player;
            if (player != null && player.health.IsAlive && alive <= 1) Finish(true, 1);
        }

        IEnumerator DropBomb()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain == null) yield break;
            Vector2 half = terrain.HalfSize;
            float margin = terrain.rimWidth + 2f;
            Vector3 c = terrain.transform.position;
            Vector3 p = new Vector3(c.x + Random.Range(-half.x + margin, half.x - margin), 0f, c.z + Random.Range(-half.y + margin, half.y - margin));
            // half of the bombs go near somebody, so standing still is never safe
            GameManager gm = GameManager.I;
            if (gm != null && Random.value < 0.5f)
            {
                Soldier s = gm.Fighter(Random.Range(0, gm.FighterCount));
                if (s != null && s.health.IsAlive)
                {
                    Vector2 r = Random.insideUnitCircle * 5f;
                    p = s.transform.position + new Vector3(r.x, 0f, r.y);
                    p.x = Mathf.Clamp(p.x, c.x - half.x + margin, c.x + half.x - margin);
                    p.z = Mathf.Clamp(p.z, c.z - half.y + margin, c.z + half.y - margin);
                }
            }
            p.y = Mathf.Max(terrain.SampleHeight(p), terrain.LiquidLevel);

            GameObject marker = null;
            if (markerPrefab != null)
            {
                marker = Pool.Spawn(markerPrefab, p + Vector3.up * 0.14f, Quaternion.identity);
                float size = bomb.radius * 2f;
                marker.transform.localScale = new Vector3(size, size, size);
            }
            yield return new WaitForSeconds(bombWarning);
            if (marker != null) Pool.Despawn(marker);
            if (Over) yield break;
            p.y = terrain.SampleHeight(p);
            Explosion.Detonate(p + Vector3.up * 0.2f, bomb, null, Teams.Neutral, null);
        }

        public override void OnSoldierDied(Soldier s, DamageInfo info)
        {
            if (Over) return;
            int alive = AliveCount();
            if (s.isPlayer) Finish(false, alive + 1);
            else if (Player != null && Player.health.IsAlive)
            {
                if (alive <= 1) Finish(true, 1);
                else Say(alive + " LEFT", Gold);
            }
        }

        void Finish(bool won, int place)
        {
            if (Over) return;
            Over = true;
            Show(won ? "WINNER" : "#" + place + " OF " + total, "");
            Say(won ? "VICTORY ROYALE!" : "DEFEAT - #" + place, won ? Gold : Red);
            GameFeel.SlowMotion(0.3f, 1.6f);
            StartCoroutine(RestartAfter(restartDelay));
        }
    }
}
