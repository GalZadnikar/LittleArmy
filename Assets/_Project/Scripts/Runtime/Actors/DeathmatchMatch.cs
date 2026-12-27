using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Team deathmatch: blue (the player's side) against red, first team to the kill limit wins.
    /// Used by the "buried loot" scene, where everyone starts with the basic gun and the better guns have to be dug out.
    /// </summary>
    [DefaultExecutionOrder(-75)]
    public class DeathmatchMatch : GameMode
    {
        public int scoreToWin = 8;
        [Tooltip("Shown under the score.")]
        public string hint = "DIG UP THE X MARKS FOR BETTER GUNS";

        public int[] Score { get; private set; }
        int shownBlue = -1, shownRed = -1;

        protected override void Awake()
        {
            base.Awake();
            Score = new int[2];
        }

        void Update()
        {
            if (Score[0] == shownBlue && Score[1] == shownRed) return;
            shownBlue = Score[0];
            shownRed = Score[1];
            Show("<color=#45B6FF>" + shownBlue + "</color>  :  <color=#FF4B3E>" + shownRed + "</color>", "FIRST TO " + scoreToWin + "  -  " + hint);
        }

        /// <summary>
        /// A bot that still carries the starter gun goes digging: first to a gun that already lies in the open nearby,
        /// otherwise to the nearest X, which it bombs as soon as its bomb is ready. Enemies it meets on the way come first.
        /// </summary>
        public override bool GetObjective(BotController bot, Soldier s, ref Targetable forcedTarget, out Vector3 goal, out float stopDistance, out bool urgent)
        {
            goal = s.transform.position;
            stopDistance = 0.4f;
            urgent = false;
            if (Over || !s.HasSuper || s.holder.weapon == null || s.holder.weapon.tier > 1) return false;
            Vector3 p = MathUtil.Flat(s.transform.position);
            // the player's own team leaves the loot around the player alone: it is his to dig up and take
            Soldier player = Player;
            bool givesWay = player != null && player.health.IsAlive && player.team == s.team;
            Vector3 pp = givesWay ? MathUtil.Flat(player.transform.position) : Vector3.zero;

            WeaponPickup gun = null;
            float gunD = 12f * 12f;
            for (int i = 0; i < WeaponPickup.Interactables.Count; i++)
            {
                WeaponPickup w = WeaponPickup.Interactables[i] as WeaponPickup;
                if (w == null || w.weapon == null || w.weapon.tier <= s.holder.weapon.tier) continue;
                Vector3 wp = MathUtil.Flat(w.transform.position);
                if (givesWay && (wp - pp).sqrMagnitude < 9f * 9f) continue;
                float d = (wp - p).sqrMagnitude;
                if (d >= gunD) continue;
                gunD = d;
                gun = w;
            }
            if (gun != null)
            {
                goal = gun.transform.position;
                stopDistance = 0.2f;
                return true;
            }

            BuriedCache cache = null;
            float cacheD = float.MaxValue;
            for (int i = 0; i < BuriedCache.All.Count; i++)
            {
                Vector3 cp = MathUtil.Flat(BuriedCache.All[i].transform.position);
                if (givesWay && (cp - pp).sqrMagnitude < 11f * 11f) continue;
                float d = (cp - p).sqrMagnitude;
                if (d >= cacheD) continue;
                cacheD = d;
                cache = BuriedCache.All[i];
            }
            if (cache == null) return false;
            Vector3 c = cache.transform.position;
            float dist = Mathf.Sqrt(cacheD);
            if (s.SuperReady && dist > 2.4f && dist < s.SuperRange * 0.85f) s.UseSuper(c);
            goal = c;
            stopDistance = 4.2f;
            return true;
        }

        public override void OnSoldierDied(Soldier s, DamageInfo info)
        {
            if (Over || s.team < 0 || s.team > 1) return;
            // every death is a point for the other side, whoever caused it
            int scorer = 1 - s.team;
            Score[scorer]++;
            if (Score[scorer] < scoreToWin) return;
            Over = true;
            bool ours = IsPlayers(scorer);
            Say(ours ? "VICTORY!" : "DEFEAT", ours ? Gold : Red);
            GameFeel.SlowMotion(0.3f, 1.6f);
            StartCoroutine(RestartAfter(restartDelay));
        }
    }
}
