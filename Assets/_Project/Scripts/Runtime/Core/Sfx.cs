using System;
using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum SfxId
    {
        None = 0,
        ShotRifle, ShotShotgun, ShotMachineGun, ShotRocket, ShotGrenade, ShotTank,
        ExplosionSmall, ExplosionBig, ExplosionHuge,
        ImpactDirt, ImpactHard, HitBody,
        Pickup, Death, BrickBreak, CrateBreak,
        EnterVehicle, ExitVehicle, Empty, Respawn, Heal, Kill,
        // added later: keep new ids at the end, the numbers are saved in assets
        ShotSmg, ShotSniper, ShotMinigun, Throw, Revive, ShotPistol,
        Crit, FuseTick, Splash, Alert, Claimed, TreeFall,
        // what a crate had in it; a step up in the gun race; the storm
        LootCommon, LootRare, LootEpic, StepUp, StepDown, Click
    }

    [Serializable]
    public class SfxEntry
    {
        public SfxId id;
        public AudioClip[] clips;
        [Range(0f, 1.5f)] public float volume = 1f;
        public float pitchMin = 0.95f;
        public float pitchMax = 1.05f;
        [Tooltip("Minimum seconds between two plays, so stacked hits do not blow the speakers.")]
        public float minInterval = 0.03f;
        [NonSerialized] public float lastTime = -10f;
    }

    /// <summary>One-shot sound player with a small voice pool and distance fade relative to the camera focus.</summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx I { get; private set; }

        public SfxEntry[] entries = new SfxEntry[0];
        [Range(0f, 1f)] public float masterVolume = 0.7f;
        public int voices = 20;
        public float hearingRange = 38f;

        AudioSource[] sources;
        int next;
        readonly Dictionary<SfxId, SfxEntry> map = new Dictionary<SfxId, SfxEntry>();

        void Awake()
        {
            I = this;
            sources = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                sources[i] = s;
            }
            map.Clear();
            foreach (var e in entries)
            {
                if (e == null) continue;
                e.lastTime = -10f;
                map[e.id] = e;
            }
        }

        public static void Play(SfxId id, Vector3 position, float volumeMul = 1f, float pitchMul = 1f)
        {
            if (I != null) I.PlayInternal(id, position, volumeMul, pitchMul);
        }

        void PlayInternal(SfxId id, Vector3 position, float volumeMul, float pitchMul)
        {
            SfxEntry e;
            if (id == SfxId.None || !map.TryGetValue(id, out e)) return;
            if (e.clips == null || e.clips.Length == 0) return;
            float now = Time.unscaledTime;
            if (now - e.lastTime < e.minInterval) return;
            e.lastTime = now;

            AudioClip clip = e.clips[UnityEngine.Random.Range(0, e.clips.Length)];
            if (clip == null) return;

            float fade = 1f, pan = 0f;
            if (GameCamera.I != null)
            {
                Vector3 d = position - GameCamera.I.Focus;
                d.y = 0f;
                fade = 1f - Mathf.Clamp01(d.magnitude / hearingRange);
                fade = fade * fade * 0.85f + 0.15f * fade;
                pan = Mathf.Clamp(d.x / 16f, -0.7f, 0.7f);
            }
            float vol = e.volume * volumeMul * masterVolume * fade;
            if (vol < 0.01f) return;

            AudioSource s = sources[next];
            next = (next + 1) % sources.Length;
            s.Stop();
            s.clip = clip;
            s.volume = Mathf.Clamp01(vol);
            s.pitch = UnityEngine.Random.Range(e.pitchMin, e.pitchMax) * pitchMul;
            s.panStereo = pan;
            s.Play();
        }
    }
}
