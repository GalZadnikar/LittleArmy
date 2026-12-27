using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A ladder up to high ground. Stand it at the foot of a cliff, facing the cliff: it measures the cliff itself and
    /// reaches exactly to the top. Walking into it climbs; there is no way down it, you just jump off the edge.
    /// If the cliff it leans on is blown away, the ladder is gone with it.
    /// </summary>
    [ExecuteAlways]
    public class Ladder : MonoBehaviour
    {
        public float climbSpeed = 4.4f;
        [Tooltip("How close to the foot a fighter has to be, walking toward the cliff, to start climbing.")]
        public float useRadius = 0.85f;
        [Tooltip("Lowest cliff worth a ladder, in meters.")]
        public float minHeight = 0.9f;

        [Header("Model (laid out by this script to fit the cliff)")]
        public Transform visual;
        public Transform railLeft;
        public Transform railRight;
        public Transform[] rungs = new Transform[0];
        public float rungSpacing = 0.36f;
        public float width = 0.62f;

        /// <summary>The cliff is there and high enough.</summary>
        public bool Usable { get; private set; }
        public Vector3 Foot { get; private set; }
        /// <summary>Where a climber steps onto the high ground.</summary>
        public Vector3 Landing { get; private set; }

        Vector3 topEdge;
        float nextProbe;
        bool wasUsable;
        NavLink up, down;

        void OnEnable()
        {
            Probe();
            if (!Application.isPlaying) return;
            up = new NavLink { kind = NavLinkKind.Ladder, owner = this, cost = 5f };
            down = new NavLink { kind = NavLinkKind.Drop, owner = this, cost = 3f };
            NavGrid.Links.Add(up);
            NavGrid.Links.Add(down);
            UpdateLinks();
        }

        void OnDisable()
        {
            // the bots' grid keeps its copy until the next refresh: tell it right away
            if (up != null) up.usable = false;
            if (down != null) down.usable = false;
            if (up != null) NavGrid.Links.Remove(up);
            if (down != null) NavGrid.Links.Remove(down);
            up = null;
            down = null;
        }

        void Start()
        {
            Probe();
            wasUsable = Usable;
            UpdateLinks();
        }

        /// <summary>Measure the cliff in front of the ladder and fit the model to it.</summary>
        public void Probe()
        {
            DestructibleTerrain terrain = GetComponentInParent<DestructibleTerrain>();
            if (terrain == null) terrain = DestructibleTerrain.I;
            Vector3 fwd = MathUtil.Flat(transform.forward);
            fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
            Vector3 foot = transform.position;
            float height = 2.2f, edgeDist = 0.75f;
            bool found = false;
            if (terrain != null && terrain.Ready)
            {
                foot.y = terrain.SampleHeight(foot);
                // the highest ground within reach, then the first spot that is (nearly) that high
                float best = foot.y;
                for (float d = 0.2f; d <= 3.2f; d += 0.1f) best = Mathf.Max(best, terrain.SampleHeight(foot + fwd * d));
                if (best - foot.y >= minHeight)
                {
                    for (float d = 0.1f; d <= 3.2f; d += 0.05f)
                    {
                        if (terrain.SampleHeight(foot + fwd * d) < best - 0.12f) continue;
                        edgeDist = d;
                        found = true;
                        break;
                    }
                    height = best - foot.y;
                }
            }
            Usable = found;
            Foot = foot;
            topEdge = foot + fwd * edgeDist + Vector3.up * height;
            Landing = foot + fwd * (edgeDist + 0.95f) + Vector3.up * height;
            if (terrain != null && terrain.Ready && found) Landing = new Vector3(Landing.x, terrain.SampleHeight(Landing), Landing.z);
            Layout(fwd);
        }

        void Layout(Vector3 fwd)
        {
            if (visual == null) return;
            Vector3 top = topEdge + Vector3.up * 0.55f - fwd * 0.05f;
            Vector3 along = top - Foot;
            float len = along.magnitude;
            if (len < 0.2f) return;
            visual.position = Foot + Vector3.up * 0.02f;
            visual.rotation = Quaternion.LookRotation(along / len, -fwd);
            float half = width * 0.5f;
            if (railLeft != null)
            {
                railLeft.localPosition = new Vector3(-half, 0f, len * 0.5f);
                railLeft.localScale = new Vector3(0.09f, 0.09f, len);
            }
            if (railRight != null)
            {
                railRight.localPosition = new Vector3(half, 0f, len * 0.5f);
                railRight.localScale = new Vector3(0.09f, 0.09f, len);
            }
            for (int i = 0; i < rungs.Length; i++)
            {
                if (rungs[i] == null) continue;
                float z = 0.3f + i * rungSpacing;
                bool on = z < len - 0.12f;
                if (rungs[i].gameObject.activeSelf != on) rungs[i].gameObject.SetActive(on);
                if (on) rungs[i].localPosition = new Vector3(0f, 0f, z);
            }
        }

        void UpdateLinks()
        {
            if (up == null) return;
            Vector3 fwd = MathUtil.Flat(transform.forward).normalized;
            up.usable = Usable;
            down.usable = Usable;
            up.from = Foot - fwd * 0.45f;
            up.to = Landing + fwd * 0.9f;
            down.from = up.to;
            down.to = Foot - fwd * 1.1f;
        }

        void Update()
        {
            if (!Application.isPlaying)
            {
                // editor: follow the ground and the handle
                Probe();
                return;
            }
            if (Time.time >= nextProbe)
            {
                nextProbe = Time.time + 0.5f;
                Probe();
                UpdateLinks();
                if (wasUsable && !Usable)
                {
                    Collapse();
                    return;
                }
                wasUsable = Usable;
            }
            if (!Usable) return;

            GameManager gm = GameManager.I;
            if (gm == null) return;
            Vector3 fwd = MathUtil.Flat(transform.forward).normalized;
            for (int i = 0; i < gm.FighterCount; i++)
            {
                Soldier s = gm.Fighter(i);
                if (s == null || !s.CanAct || s.motor.OnRail) continue;
                if (Vector3.Dot(s.motor.Desired, fwd) < 0.35f) continue;
                TryUse(s, false);
            }
        }

        /// <summary>Start climbing if the fighter stands at the foot. <paramref name="force"/>: a bot that came here to climb (a little more reach).</summary>
        public bool TryUse(Soldier s, bool force)
        {
            if (!Usable || s == null || !s.CanAct || s.motor.OnRail) return false;
            Vector3 p = s.transform.position;
            if (Mathf.Abs(p.y - Foot.y) > 0.9f) return false;
            float reach = force ? 1.6f : useRadius;
            if (MathUtil.Flat(p - Foot).sqrMagnitude > reach * reach) return false;
            Vector3 fwd = MathUtil.Flat(transform.forward).normalized;
            Vector3 a = Foot + fwd * 0.1f + Vector3.up * 0.05f;
            Vector3 b = topEdge - fwd * 0.1f + Vector3.up * 0.15f;
            Vector3 c = Landing + Vector3.up * 0.08f;
            s.motor.BeginRail(a, b, c, climbSpeed, fwd);
            Sfx.Play(SfxId.EnterVehicle, Foot, 0.5f, 1.6f);
            return true;
        }

        /// <summary>The cliff is gone: so is the ladder.</summary>
        void Collapse()
        {
            Vfx.Spawn(VfxId.GibsWood, Foot + Vector3.up * 0.8f, Quaternion.identity, 1.2f);
            Vfx.Spawn(VfxId.DustPoof, Foot + Vector3.up * 0.2f, Quaternion.identity, 1.2f);
            gameObject.SetActive(false);
        }
    }
}
