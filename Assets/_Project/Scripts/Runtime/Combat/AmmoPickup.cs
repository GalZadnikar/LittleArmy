using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Ammo box. It is only there while guns can run dry (WeaponRules.limitedAmmo, off by default since the night of 26 Dec).
    /// Walking over it refills the gun in your hands (only found guns need it; the starter gun never runs out).
    /// Boxes placed in a level come back after a while; boxes dropped from crates are used once.
    /// </summary>
    public class AmmoPickup : MonoBehaviour
    {
        [Tooltip("Share of the gun's full ammo one box gives.")]
        [Range(0.1f, 1f)] public float refill = 0.6f;
        public bool respawns = true;
        public float respawnTime = 14f;
        public Transform model;
        public GameObject visuals;
        public TMPro.TextMeshPro label;
        public float bobHeight = 0.12f;
        public float spinSpeed = 70f;

        float availableAt;
        Vector3 rest;

        void Start()
        {
            rest = transform.position;
            if (!WeaponRules.limitedAmmo && visuals != null) visuals.SetActive(false);
        }

        void Update()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null)
            {
                rest.y = Mathf.MoveTowards(rest.y, terrain.SampleHeight(rest), 6f * Time.deltaTime);
                transform.position = rest;
            }
            bool on = WeaponRules.limitedAmmo && Time.time >= availableAt;
            if (visuals != null && visuals.activeSelf != on)
            {
                visuals.SetActive(on);
                if (on) Vfx.Spawn(VfxId.Respawn, transform.position + Vector3.up * 0.3f, Quaternion.identity, 0.6f);
            }
            if (!on) return;
            if (model != null)
            {
                model.localPosition = new Vector3(0f, 0.55f + Mathf.Sin(Time.time * 2.4f) * bobHeight, 0f);
                model.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            }
            if (label != null && GameCamera.I != null) label.transform.rotation = GameCamera.I.transform.rotation;
        }

        void OnTriggerStay(Collider other)
        {
            if (!WeaponRules.limitedAmmo || Time.time < availableAt) return;
            Soldier s = other.GetComponentInParent<Soldier>();
            if (s == null || !s.IsAlive || s.holder.weapon == null) return;
            // for the found gun he carries, wherever it is: in the hands, or on the back while he holds his own gun
            if (!s.holder.AddReserveAny(refill)) return;

            Vfx.Spawn(VfxId.PickupCollect, transform.position + Vector3.up * 0.5f, Quaternion.identity, 0.8f);
            Sfx.Play(SfxId.Pickup, transform.position, 0.8f, 1.25f);
            if (s.isPlayer && Hud.I != null) Hud.I.Toast("AMMO", new Color(1f, 0.75f, 0.25f));
            if (respawns) availableAt = Time.time + respawnTime;
            else Destroy(gameObject);
        }
    }
}
