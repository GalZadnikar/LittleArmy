using System.Collections;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Rules of one way to play (capture the flag, flood royale, bunker buster, buried loot).
    /// One of these sits in a scene next to the GameManager. A scene without one is a free sandbox.
    /// </summary>
    [DefaultExecutionOrder(-75)]
    public abstract class GameMode : MonoBehaviour
    {
        public static GameMode I { get; private set; }

        [Tooltip("Seconds between the result and the restart (long enough to read the scores).")]
        public float restartDelay = 8f;

        public bool Over { get; protected set; }
        /// <summary>Dead fighters come back (off in last-one-standing modes).</summary>
        public virtual bool RespawnsEnabled { get { return true; } }

        protected static readonly Color Blue = new Color(0.4f, 0.75f, 1f);
        protected static readonly Color Red = new Color(1f, 0.4f, 0.35f);
        protected static readonly Color Gold = new Color(1f, 0.85f, 0.3f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null;
        }

        protected virtual void Awake()
        {
            I = this;
        }

        protected virtual void OnDestroy()
        {
            if (I == this) I = null;
        }

        /// <summary>
        /// Where a bot with a job should go right now. Return false for "no job" (the bot then roams or guards on its own).
        /// A mode may also hand the bot something to shoot at through <paramref name="forcedTarget"/>.
        /// </summary>
        public virtual bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 0.4f;
            urgent = false;
            return false;
        }

        /// <summary>Where this fighter comes back after a death. Null = the mode has no opinion: his own spawn point.</summary>
        public virtual Transform PickSpawn(Soldier s)
        {
            return null;
        }

        /// <summary>Where a badly hurt bot runs to. False = back to where it last spawned.</summary>
        public virtual bool Refuge(Soldier s, out Vector3 point)
        {
            point = Vector3.zero;
            return false;
        }

        /// <summary>Called for every fighter that dies, before respawn is decided.</summary>
        public virtual void OnSoldierDied(Soldier s, DamageInfo info)
        {
        }

        // ---- what a mode can change about guns, loot and the score

        /// <summary>The gun this fighter has when he comes to life in this mode. Null = the usual start gun.</summary>
        public virtual WeaponDefinition StartGun(Soldier s) { return null; }
        /// <summary>Guns change hands: found on the ground, dropped by the dead, two of them carried.</summary>
        public virtual bool DropsGuns { get { return true; } }
        /// <summary>Above 0: bots go this far for a crate, a better gun or a better vest (battle royale).</summary>
        public virtual float LootRange { get { return 0f; } }
        /// <summary>A bot may go for loot that lies here (false = in the storm).</summary>
        public virtual bool LootHere(Vector3 point) { return true; }
        /// <summary>Everybody alone: bots go by their own names instead of their class.</summary>
        public virtual bool OwnNames { get { return false; } }
        /// <summary>Share of the damage bots do to each other. Less than 1: their fights last long enough for somebody else to walk in on.</summary>
        public virtual float BotAgainstBot { get { return 1f; } }
        /// <summary>How far a bot looks for somebody to shoot at (meters). Whoever shoots at it is always seen.</summary>
        public virtual float SightOf(Soldier s, float normal) { return normal; }
        /// <summary>What the leaderboard counts and sorts by.</summary>
        public virtual int PointsOf(Soldier s, int kills) { return kills; }
        /// <summary>Heading of that column.</summary>
        public virtual string PointsName { get { return "KILLS"; } }
        /// <summary>The big line on the result screen, and the smaller one under it.</summary>
        public string ResultTitle { get; protected set; }
        public string ResultLine { get; protected set; }
        public bool Won { get; protected set; }

        protected static Soldier Player { get { return GameManager.I != null ? GameManager.I.player : null; } }

        protected static bool IsPlayers(int team)
        {
            return Player != null && Player.team == team;
        }

        protected static void Say(string text, Color color)
        {
            if (Hud.I != null) Hud.I.Toast(text, color);
        }

        /// <summary>Text for the mode panel at the top of the HUD.</summary>
        protected static void Show(string title, string status)
        {
            if (Hud.I != null) Hud.I.SetMode(title, status);
        }

        protected static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        protected IEnumerator RestartAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (GameManager.I != null) GameManager.I.ResetArena();
        }
    }
}
