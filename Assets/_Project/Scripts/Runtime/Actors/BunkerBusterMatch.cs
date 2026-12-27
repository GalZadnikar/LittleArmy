using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Bunker buster: one team has a short time to break into a walled bunker and destroy the core, the other defends.
    /// Then the sides swap. Whoever destroys the core (or does it faster) wins.
    /// Round 1: the player's team attacks. Round 2: the player's team defends.
    /// </summary>
    [DefaultExecutionOrder(-75)]
    public class BunkerBusterMatch : GameMode
    {
        public BunkerCore core;
        public float roundTime = 90f;
        [Tooltip("Where the attacking team starts and respawns (outside).")]
        public Transform[] attackSpawns = new Transform[0];
        [Tooltip("Where the defending team starts and respawns (inside the bunker).")]
        public Transform[] defendSpawns = new Transform[0];
        public float nextRoundDelay = 4f;

        // kept across the scene reload between the two rounds
        static int round;
        static readonly float[] result = { -1f, -1f };

        int attackers;
        float timeLeft;

        public bool PlayerAttacks { get { return Player != null && Player.team == attackers; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRounds()
        {
            round = 0;
            result[0] = -1f;
            result[1] = -1f;
        }

        protected override void Awake()
        {
            base.Awake();
            // came here from another scene: start with round 1 again
            if (GameManager.SceneChanged) ResetRounds();
            attackers = round == 0 ? Teams.Player : Teams.Enemy;
            // the "behind the player" cameras look the way the player's side is heading
            GameCamera.FlipBehind = attackers != Teams.Player;
        }

        void OnDisable()
        {
            GameCamera.FlipBehind = false;
        }

        void Start()
        {
            timeLeft = roundTime;
            int defenders = attackers == Teams.Player ? Teams.Enemy : Teams.Player;
            if (core != null)
            {
                core.SetTeam(defenders, defenders == Teams.Player ? new Color(0.25f, 0.6f, 1f) : new Color(1f, 0.3f, 0.25f));
                core.Destroyed += OnCoreDestroyed;
            }

            // put everyone on their side for this round
            GameManager gm = GameManager.I;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            int a = 0, d = 0;
            for (int i = 0; gm != null && i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null) continue;
                bool attacks = s.team == attackers;
                Transform[] list = attacks ? attackSpawns : defendSpawns;
                if (list.Length == 0) continue;
                Transform spawn = list[(attacks ? a++ : d++) % list.Length];
                s.homeSpawn = spawn;
                Vector3 p = spawn.position;
                if (terrain != null) p.y = terrain.SampleHeight(p) + 0.1f;
                s.motor.Teleport(p);
                s.transform.rotation = spawn.rotation;
                BotController bot = s.GetComponent<BotController>();
                if (bot != null) bot.role = attacks ? BotRole.Attacker : BotRole.Defender;
            }
            if (GameCamera.I != null && Player != null) GameCamera.I.SetTarget(Player.transform, true);
            Say(PlayerAttacks ? "ATTACK! DESTROY THE CORE" : "DEFEND THE CORE!", PlayerAttacks ? Gold : Blue);
        }

        void Update()
        {
            if (Over) return;
            timeLeft -= Time.deltaTime;
            string job = PlayerAttacks ? "BREAK IN AND DESTROY THE CORE" : "KEEP THEM AWAY FROM THE CORE";
            Show(Clock(timeLeft), "ROUND " + (round + 1) + " OF 2  -  " + job);
            if (timeLeft <= 0f) EndRound(false);
        }

        void OnCoreDestroyed()
        {
            EndRound(true);
        }

        void EndRound(bool destroyed)
        {
            if (Over) return;
            Over = true;
            float used = roundTime - Mathf.Max(0f, timeLeft);
            result[round] = destroyed ? used : -1f;
            GameFeel.SlowMotion(0.35f, 1.2f);

            if (round == 0)
            {
                Say(destroyed ? "CORE DESTROYED IN " + Clock(used) : "THE BUNKER HELD", destroyed ? Gold : Red);
                Show(destroyed ? Clock(used) : "HELD", "NEXT: YOU DEFEND");
                round = 1;
                StartCoroutine(RestartAfter(nextRoundDelay));
                return;
            }

            // both rounds played: result[0] = the player's attack, result[1] = the enemy's attack
            float mine = result[0], theirs = result[1];
            int outcome;
            if (mine >= 0f && (theirs < 0f || mine < theirs)) outcome = 1;
            else if (theirs >= 0f && (mine < 0f || theirs < mine)) outcome = -1;
            else outcome = 0;
            string detail = "YOU: " + (mine >= 0f ? Clock(mine) : "FAILED") + "   THEM: " + (theirs >= 0f ? Clock(theirs) : "FAILED");
            Show(outcome > 0 ? "YOU WIN" : (outcome < 0 ? "YOU LOSE" : "DRAW"), detail);
            Say(outcome > 0 ? "VICTORY!" : (outcome < 0 ? "DEFEAT" : "DRAW"), outcome > 0 ? Gold : (outcome < 0 ? Red : Blue));
            ResetRounds();
            StartCoroutine(RestartAfter(restartDelay));
        }

        public override bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 0.4f;
            urgent = false;
            if (Over || core == null || !core.Alive) return false;
            if (s.team == attackers)
            {
                goal = core.transform.position;
                stopDistance = 3f;
                return true;
            }
            goal = bot.GuardPoint(core.transform.position);
            stopDistance = 0.9f;
            return true;
        }
    }
}
