using System;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum VfxId
    {
        None = 0,
        MuzzleRifle, MuzzleShotgun, MuzzleRocket, MuzzleGrenade, MuzzleTank,
        ImpactDirt, ImpactHard, ImpactBody,
        ExplosionSmall, ExplosionMedium, ExplosionBig, ExplosionHuge,
        DustPoof, DustStep, SmokeBurst,
        GibsDirt, GibsStone, GibsWood, GibsMetal,
        DeathPoof, PickupCollect, Respawn, Heal,
        ScorchDecal, Sparks, DirtBurst, BrickDust,
        // added later: keep new ids at the end, the numbers are saved in assets
        Casing, ShellCasing, BackBlast, GrassBurst, LavaBurn, Capture, MuzzleFlash, Sparkle,
        MuzzleSmall, MuzzleHeavy, ImpactHeavy, ShockRing, HitFlash, Fireball, SmokeBig, MetalBurst, MuzzleSmoke, ReviveBurst,
        // the toon bullets: solid shapes that read on light ground
        HitBullet, HitBlue, ShotgunBlast, ToonPuff,
        // a fighter is killed: a gold star with a ring and sparks; a flag is taken or brought home
        KillBurst, FlagBurst,
        // a critical hit; wading and splashing; a tree or a tower comes down
        CritHit, WaterStep, WaterSplash, Leaves
    }

    [Serializable]
    public class VfxEntry
    {
        public VfxId id;
        public GameObject prefab;
        public float scale = 1f;
        public float lifetime = 2f;
        [Tooltip("Lift above the spawn point, in meters.")]
        public float yOffset = 0f;
    }

    /// <summary>Pooled particle effects by id. Strips audio, lights and helper scripts from imported effect prefabs so they pool cleanly.</summary>
    public class Vfx : MonoBehaviour
    {
        public static Vfx I { get; private set; }

        public VfxEntry[] entries = new VfxEntry[0];

        class Live
        {
            public GameObject go;
            public VfxId id;
            public float dieAt;
            public ParticleSystem[] systems;
        }

        readonly Dictionary<VfxId, VfxEntry> map = new Dictionary<VfxId, VfxEntry>();
        readonly Dictionary<VfxId, Stack<Live>> free = new Dictionary<VfxId, Stack<Live>>();
        readonly List<Live> live = new List<Live>();

        void Awake()
        {
            I = this;
            map.Clear();
            foreach (var e in entries)
            {
                if (e != null && e.prefab != null) map[e.id] = e;
            }
        }

        public static GameObject Spawn(VfxId id, Vector3 position)
        {
            return Spawn(id, position, Quaternion.identity, 1f);
        }

        public static GameObject Spawn(VfxId id, Vector3 position, Quaternion rotation, float scaleMul = 1f)
        {
            return I != null ? I.SpawnInternal(id, position, rotation, scaleMul) : null;
        }

        /// <summary>Spawn and tint every particle system (start color multiply).</summary>
        public static GameObject SpawnTinted(VfxId id, Vector3 position, Quaternion rotation, float scaleMul, Color tint)
        {
            if (I == null) return null;
            GameObject go = I.SpawnInternal(id, position, rotation, scaleMul);
            if (go == null) return null;
            var systems = go.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                var main = systems[i].main;
                main.startColor = tint;
            }
            return go;
        }

        GameObject SpawnInternal(VfxId id, Vector3 position, Quaternion rotation, float scaleMul)
        {
            VfxEntry e;
            if (id == VfxId.None || !map.TryGetValue(id, out e)) return null;

            Live l = null;
            Stack<Live> stack;
            if (free.TryGetValue(id, out stack))
            {
                while (stack.Count > 0 && (l == null || l.go == null)) l = stack.Pop();
                if (l != null && l.go == null) l = null;
            }
            if (l == null)
            {
                l = new Live();
                l.id = id;
                l.go = Instantiate(e.prefab, transform);
                Prepare(l);
            }

            Transform t = l.go.transform;
            t.SetPositionAndRotation(position + Vector3.up * e.yOffset, rotation);
            t.localScale = Vector3.one * (e.scale * scaleMul);
            l.go.SetActive(true);
            for (int i = 0; i < l.systems.Length; i++)
            {
                l.systems[i].Clear(false);
                l.systems[i].Play(false);
            }
            l.dieAt = Time.time + e.lifetime;
            live.Add(l);
            return l.go;
        }

        static void Prepare(Live l)
        {
            foreach (var a in l.go.GetComponentsInChildren<AudioSource>(true)) Destroy(a);
            foreach (var b in l.go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (b != null && b.GetType().Name.StartsWith("ETFX")) Destroy(b);
            }
            foreach (var li in l.go.GetComponentsInChildren<Light>(true)) Destroy(li);
            l.systems = l.go.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < l.systems.Length; i++)
            {
                var main = l.systems[i].main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.playOnAwake = false;
                main.stopAction = ParticleSystemStopAction.None;
            }
        }

        void Update()
        {
            float now = Time.time;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                Live l = live[i];
                if (l.go == null)
                {
                    live.RemoveAt(i);
                    continue;
                }
                if (now < l.dieAt) continue;
                l.go.SetActive(false);
                live.RemoveAt(i);
                Stack<Live> stack;
                if (!free.TryGetValue(l.id, out stack))
                {
                    stack = new Stack<Live>();
                    free[l.id] = stack;
                }
                stack.Push(l);
            }
        }
    }
}
