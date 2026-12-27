using System;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum TeamOrder
    {
        /// <summary>No order: everyone does his own job.</summary>
        Free,
        /// <summary>Stay close to the person playing.</summary>
        Follow,
        /// <summary>Stand where he stood when he said it.</summary>
        Hold,
        /// <summary>Go for the enemy flag and bring it home (without flags: look for a fight).</summary>
        Attack,
        /// <summary>Guard the own flag.</summary>
        Defend,
        /// <summary>Claim the tank or the helicopter and drive it. Over as soon as that is settled.</summary>
        Vehicle
    }

    /// <summary>
    /// What the person playing told his teammates to do (the text box under the map, see TeamOrderBox). One order for all of them;
    /// it stands until the next one. A flag on somebody's back still goes home first, and so does getting a downed teammate up.
    /// </summary>
    public static class TeamOrders
    {
        public static TeamOrder Current { get; private set; }
        /// <summary>Where he stood when he gave the order.</summary>
        public static Vector3 Spot { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = TeamOrder.Free;
        }

        static Soldier Leader { get { return GameManager.I != null ? GameManager.I.player : null; } }

        /// <summary>A new match, or an order that is done.</summary>
        public static void Clear()
        {
            Current = TeamOrder.Free;
        }

        public static void Give(TeamOrder order)
        {
            if (Leader == null) return;
            Current = order;
            Spot = Leader.transform.position;
        }

        /// <summary>The order that counts for this fighter. Free for enemies and for the person playing himself.</summary>
        public static TeamOrder For(Soldier s)
        {
            Soldier leader = Leader;
            if (Current == TeamOrder.Free || s == null || leader == null || s == leader || s.team != leader.team) return TeamOrder.Free;
            return Current;
        }

        /// <summary>
        /// Follow me and hold this spot: where this one has to stand. False = he has no such order.
        /// <paramref name="hurry"/>: he is far away; run, shoot on the way, do not stop for a fight.
        /// </summary>
        public static bool Place(Soldier s, out Vector3 goal, out float stopDistance, out bool hurry)
        {
            goal = s != null ? s.transform.position : Vector3.zero;
            stopDistance = 1f;
            hurry = false;
            TeamOrder order = For(s);
            if (order != TeamOrder.Follow && order != TeamOrder.Hold) return false;
            Vector3 center = order == TeamOrder.Follow ? Leader.transform.position : Spot;
            // each has his own place beside and a little behind him, always the same one, so they do not run around him when he turns
            int number = NumberOf(s);
            float wide = order == TeamOrder.Follow && Leader.InVehicle ? 2f : 1f;
            goal = center + new Vector3(s.team == Teams.Player ? -1.4f : 1.4f, 0f, (number % 2 == 0 ? 2.1f : -2.1f) * (1 + number / 2)) * wide;
            NavGrid nav = NavGrid.I;
            if (nav != null && nav.IsBlocked(goal))
            {
                goal = center;
                stopDistance = 2.2f * wide;
            }
            hurry = MathUtil.Flat(s.transform.position - center).magnitude > 8f * wide;
            return true;
        }

        /// <summary>The how-manieth teammate this is (0, 1, ...).</summary>
        static int NumberOf(Soldier s)
        {
            GameManager gm = GameManager.I;
            int n = 0;
            for (int i = 0; gm != null && i < gm.bots.Length; i++)
            {
                if (gm.bots[i] == s) return n;
                if (gm.bots[i] != null && gm.bots[i].team == s.team) n++;
            }
            return n;
        }
    }
}
