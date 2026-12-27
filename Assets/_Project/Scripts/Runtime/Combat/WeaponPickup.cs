using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Weapon lying on the ground. Walking over it takes it when there is room for it (the person playing carries two guns:
    /// his own and one found gun) or when it is better (higher tier) than the found gun he has;
    /// anything else can be swapped with the action button. Dead fighters and loot crates spawn these.
    /// </summary>
    public class WeaponPickup : MonoBehaviour, IInteractable
    {
        public static readonly List<IInteractable> Interactables = new List<IInteractable>();

        public WeaponDefinition weapon;
        [Tooltip("Attacks left in this gun. Negative = full.")]
        public int ammo = -1;
        public Transform modelRoot;
        [Tooltip("Ground ring tinted with the tier color.")]
        public Renderer ring;
        public Renderer glow;
        [Tooltip("Column of light over a good gun.")]
        public LootBeam beam;
        public TMPro.TextMeshPro label;
        [Tooltip("Small ammo icon + number over the gun: how many attacks are in it.")]
        public Transform ammoRoot;
        public TMPro.TextMeshPro ammoLabel;
        public float bobHeight = 0.18f;
        public float spinSpeed = 110f;
        public float interactRange = 1.7f;
        [Tooltip("Seconds after spawning before it can be taken.")]
        public float grace = 0.45f;

        /// <summary>Whoever dropped this by swapping; they will not auto-grab it again until they step away.</summary>
        [System.NonSerialized] public Soldier droppedBy;

        float spawnTime;
        Vector3 restPos;
        bool popping;
        Vector3 popFrom;
        float popT;
        float popTime = 0.45f, popHeight = 1.6f;
        bool flung;
        bool taken;
        GameObject modelInstance;
        MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Interactables.Clear();
        }

        /// <summary>Attacks this pickup holds: what is left in a dropped gun, a full reserve in a fresh one. -1 = never runs dry.</summary>
        public int Shots
        {
            get
            {
                if (weapon == null || weapon.reserveShots <= 0) return -1;
                return ammo >= 0 ? Mathf.Min(ammo, weapon.reserveShots) : weapon.reserveShots;
            }
        }

        void OnEnable()
        {
            if (!Interactables.Contains(this)) Interactables.Add(this);
        }

        void OnDisable()
        {
            Interactables.Remove(this);
        }

        void Start()
        {
            if (modelInstance == null && weapon != null) Setup(weapon, transform.position, false, transform.position);
        }

        public void Setup(WeaponDefinition def, Vector3 position, bool pop, Vector3 from)
        {
            weapon = def;
            taken = false;
            spawnTime = Time.time;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (terrain != null) position.y = terrain.SampleHeight(position);
            restPos = position;
            popping = pop;
            popFrom = from;
            popT = 0f;
            transform.position = pop ? from : restPos;

            if (modelInstance != null) Destroy(modelInstance);
            if (def.pickupModel != null && modelRoot != null)
            {
                modelInstance = Instantiate(def.pickupModel, modelRoot);
                modelInstance.transform.localPosition = Vector3.zero;
                modelInstance.transform.localRotation = Quaternion.identity;
            }
            if (block == null) block = new MaterialPropertyBlock();
            Tint(ring, def.tierColor, 0.9f);
            Tint(glow, def.tierColor, 0.35f);
            if (label != null)
            {
                label.text = def.displayName.ToUpperInvariant();
                label.color = Color.Lerp(def.tierColor, Color.white, 0.35f);
            }
            RefreshAmmo();
        }

        /// <summary>Out of a loot crate: higher, longer, turning fast, and it lands with a thump.</summary>
        public void Fling(float height, float time)
        {
            popHeight = height;
            popTime = Mathf.Max(0.1f, time);
            flung = true;
        }

        void Landed()
        {
            popping = false;
            if (beam != null && weapon != null) beam.Show(weapon.tierColor, weapon.tier);
            if (!flung || weapon == null || FogOfWar.HiddenFromPlayer(restPos)) return;
            flung = false;
            Vfx.Spawn(VfxId.DustPoof, restPos + Vector3.up * 0.1f, Quaternion.identity, 0.7f + weapon.tier * 0.12f);
            Vfx.SpawnTinted(VfxId.FlagBurst, restPos + Vector3.up * 0.3f, Quaternion.identity, 0.3f + weapon.tier * 0.08f, weapon.tierColor);
            Sfx.Play(SfxId.ImpactHard, restPos, 0.8f, 0.7f);
            if (weapon.tier >= 3) GameCamera.ShakeAt(restPos, 0.1f + 0.05f * weapon.tier, 10f);
        }

        bool shownLimited;

        void RefreshAmmo()
        {
            int shots = Shots;
            shownLimited = WeaponRules.limitedAmmo;
            // a one-time item needs no count, and neither does a gun that never runs dry
            if (!shownLimited || (weapon != null && weapon.consumable)) shots = -1;
            if (ammoRoot != null) ammoRoot.gameObject.SetActive(shots >= 0);
            if (ammoLabel != null && shots >= 0)
            {
                ammoLabel.text = shots.ToString();
                // nearly empty guns say so in red
                ammoLabel.color = weapon != null && shots <= Mathf.Max(1, weapon.reserveShots / 4) && weapon.reserveShots > 1 ? new Color(1f, 0.5f, 0.4f) : Color.white;
            }
        }

        void Tint(Renderer r, Color c, float alpha)
        {
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetColor(BaseColorId, new Color(c.r, c.g, c.b, alpha));
            r.SetPropertyBlock(block);
        }

        void Update()
        {
            if (popping)
            {
                popT += Time.deltaTime / popTime;
                float t = Mathf.Clamp01(popT);
                Vector3 p = Vector3.Lerp(popFrom, restPos, t);
                p.y += popHeight * 4f * t * (1f - t);
                transform.position = p;
                if (t >= 1f) Landed();
            }
            else
            {
                // follow the ground if it gets blown away under the pickup
                DestructibleTerrain terrain = DestructibleTerrain.I;
                if (terrain != null)
                {
                    float y = terrain.SampleHeight(restPos);
                    restPos.y = Mathf.MoveTowards(restPos.y, y, 6f * Time.deltaTime);
                }
                transform.position = restPos;
            }

            if (shownLimited != WeaponRules.limitedAmmo) RefreshAmmo();
            if (modelRoot != null)
            {
                float age = Time.time - spawnTime;
                modelRoot.localPosition = new Vector3(0f, 0.75f + Mathf.Sin(age * 2.6f) * bobHeight, 0f);
                modelRoot.Rotate(0f, (popping && flung ? 1100f : spinSpeed) * Time.deltaTime, 0f, Space.World);
                // it grows out of the crate
                modelRoot.localScale = Vector3.one * (popping && flung ? Mathf.Lerp(0.5f, 1.35f, Mathf.Clamp01(popT * 2.2f)) : Mathf.MoveTowards(modelRoot.localScale.x, 1f, Time.deltaTime * 2.5f));
            }
            if (GameCamera.I != null)
            {
                Quaternion face = GameCamera.I.transform.rotation;
                if (label != null) label.transform.rotation = face;
                if (ammoRoot != null) ammoRoot.rotation = face;
            }
        }

        void OnTriggerStay(Collider other)
        {
            if (taken || popping || Time.time - spawnTime < grace) return;
            Soldier s = other.GetComponentInParent<Soldier>();
            if (s == null || !s.CanAct || s.holder.weapon == null) return;
            if (s == droppedBy) return;
            if (s.holder.Carries(weapon))
            {
                // same gun (in the hands or on the back): take its ammo, if guns can run dry at all
                if (!WeaponRules.limitedAmmo) return;
                int amount = ammo >= 0 ? ammo : weapon.reserveShots;
                if (amount > 0 && s.holder.AddReserveTo(weapon, amount))
                {
                    taken = true;
                    Vfx.Spawn(VfxId.PickupCollect, transform.position + Vector3.up * 0.5f, Quaternion.identity, 0.8f);
                    Sfx.Play(SfxId.Pickup, transform.position, 0.8f, 1.25f);
                    if (s.isPlayer && Hud.I != null) Hud.I.Toast("AMMO", new Color(1f, 0.75f, 0.25f));
                    Destroy(gameObject);
                }
                return;
            }
            // a one-time item goes straight into the hands, whatever gun is there; with the hands full nothing else is picked up
            if (weapon.consumable)
            {
                if (!s.holder.HoldingConsumable) Take(s, false);
                return;
            }
            if (s.holder.HoldingConsumable) return;
            // room for a second gun: it is his. Otherwise only a better gun than the found one he has is taken without asking
            // (a bot carries one gun: while that is its own, any gun it walks over is a gain)
            WeaponDefinition found = s.holder.twoGuns ? s.holder.FoundGun : (s.holder.Unlimited ? null : s.holder.weapon);
            if (s.holder.HasFreeSlot || found == null || weapon.tier > found.tier) Take(s, false);
        }

        void OnTriggerExit(Collider other)
        {
            if (droppedBy == null) return;
            Soldier s = other.GetComponentInParent<Soldier>();
            if (s == droppedBy) droppedBy = null;
        }

        void Take(Soldier s, bool manual)
        {
            if (taken) return;
            taken = true;
            WeaponDefinition old;
            int oldAmmo;
            Vector3 at = transform.position;
            s.GiveWeapon(weapon, ammo, out old, out oldAmmo);
            Vfx.Spawn(VfxId.PickupCollect, at + Vector3.up * 0.5f, Quaternion.identity, 1f);
            Sfx.Play(SfxId.Pickup, at);
            if (weapon.consumable)
            {
                // the gun from before is kept, nothing is dropped
                Destroy(gameObject);
                return;
            }
            // the old gun is left behind with whatever ammo it still had. An empty one is not worth dropping,
            // and a starter gun (it never runs dry, and he falls back to it anyway) is not his to give away
            if (old != null && GameManager.I != null && (manual || old.tier >= 2) && oldAmmo > 0)
            {
                Vector2 r = Random.insideUnitCircle.normalized * 1.6f;
                WeaponPickup dropped = GameManager.I.SpawnPickup(old, at + new Vector3(r.x, 0f, r.y), at + Vector3.up * 0.5f, oldAmmo);
                if (dropped != null) dropped.droppedBy = s;
            }
            Destroy(gameObject);
        }

        // ---- IInteractable (manual swap)
        public string Prompt { get { return weapon != null ? "TAKE\n" + weapon.displayName.ToUpperInvariant() : "TAKE"; } }
        public Vector3 Position { get { return transform.position; } }
        public float Range { get { return interactRange; } }

        public bool CanInteract(Soldier who)
        {
            if (who == null || !who.CanAct || who.holder.HoldingConsumable || (weapon != null && weapon.consumable)) return false;
            return !taken && !popping && weapon != null && !who.holder.Carries(weapon) && Time.time - spawnTime >= grace;
        }

        public void Interact(Soldier who)
        {
            Take(who, true);
        }
    }
}
