using System.Collections.Generic;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Anything a soldier can climb into with the action button and drive: the tank, the helicopter.
    /// The player controller talks to this class only, so a new vehicle needs no changes there.
    /// </summary>
    public abstract class Vehicle : MonoBehaviour, IInteractable
    {
        public static readonly List<Vehicle> All = new List<Vehicle>();

        [Header("Parts")]
        public Health health;
        public WeaponHolder holder;
        public Targetable targetable;
        public HitFlash flash;

        [Header("Seat")]
        public float enterRange = 3.4f;
        public float respawnDelay = 10f;
        [Tooltip("Shown on the HUD and over the health bar.")]
        public string displayName = "TANK";
        [Tooltip("Label of the action button when nobody sits in it.")]
        public string enterPrompt = "DRIVE";
        [Tooltip("Height of the floating health bar above the vehicle.")]
        public float barHeight = 3.4f;
        [Tooltip("Camera pulls back by this factor while driving.")]
        public float cameraZoom = 1.16f;

        [Tooltip("Off: a wreck is taken away instead of coming back (vehicles that a mission drops).")]
        public bool respawns = true;

        /// <summary>Nobody can climb in (a mission: it has to be claimed first).</summary>
        public bool Locked { get; set; }
        /// <summary>Only this team can climb in until <see cref="OwnedUntil"/> (Teams.Neutral = anybody).</summary>
        public int OwnerTeam { get; set; } = Teams.Neutral;
        public float OwnedUntil { get; set; }

        public Soldier Driver { get; protected set; }
        public bool IsOccupied { get { return Driver != null; } }
        public bool IsWreck { get; protected set; }

        /// <summary>Flat direction the gun points.</summary>
        public abstract Vector3 AimForward { get; }
        /// <summary>Where auto-aim looks from.</summary>
        public virtual Vector3 AimOrigin { get { return transform.position + Vector3.up * 1.2f; } }
        /// <summary>Flying: the camera keeps looking at the ground under it.</summary>
        public virtual bool Airborne { get { return false; } }
        /// <summary>Radius in which tall grass is pressed down around it (0 = none).</summary>
        public virtual float GrassPushRadius { get { return 0f; } }

        public abstract void SetDrive(Vector3 moveXZ);
        public abstract void Aim(Vector3 dirXZ);
        /// <summary>Manual shot along a flat direction; strength 0..1 is how far the aim stick was pulled.</summary>
        public abstract bool FireDirection(Vector3 dirXZ, float strength);
        /// <summary>Auto-aim shot at a world point.</summary>
        public abstract bool FireAtPoint(Vector3 point);
        /// <summary>Start an attack on a target (auto-aim), or keep the one that is running on it. Guns that can follow a target override this.</summary>
        public virtual bool FireAtTarget(Targetable target)
        {
            return target != null && FireAtPoint(target.AimPoint);
        }
        public abstract void Enter(Soldier who);
        public abstract void Exit();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
        }

        protected virtual void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
            if (!WeaponPickup.Interactables.Contains(this)) WeaponPickup.Interactables.Add(this);
        }

        protected virtual void OnDisable()
        {
            All.Remove(this);
            WeaponPickup.Interactables.Remove(this);
        }

        /// <summary>The hidden driver rides along, so everything that asks where that fighter is gets the vehicle's position.</summary>
        protected virtual void LateUpdate()
        {
            // the hit flash wipes the renderers' property blocks when it ends, so a wreck keeps putting its burnt color back
            if (tintOn) ApplyTint();
            Cover();
            if (Driver == null) return;
            Driver.transform.position = transform.position;
            // an engineer at the wheel keeps patching the vehicle up
            float repair = Driver.Stats.vehicleRepair;
            if (repair > 0f && health != null && health.IsAlive && health.Normalized < 1f) health.Heal(repair * Time.deltaTime);
        }

        Renderer[] drawn;
        bool covered;

        /// <summary>Under a fog one can look through: with an enemy at the wheel it is not drawn while nobody of the player's side sees it.</summary>
        void Cover()
        {
            GameManager gm = GameManager.I;
            bool enemy = Driver != null && gm != null && gm.player != null && Driver.team != gm.player.team;
            bool hide = enemy && FogRules.SeeThrough && FogOfWar.HiddenFromPlayer(transform.position);
            if (hide == covered) return;
            // looked up when it is needed: a rotor or a smoke trail may have been added since
            if (hide || drawn == null) drawn = GetComponentsInChildren<Renderer>(true);
            covered = FogOfWar.Cover(drawn, hide, covered);
        }

        // ---- IInteractable
        public virtual string Prompt { get { return IsOccupied ? "EXIT" : enterPrompt; } }
        public Vector3 Position { get { return transform.position; } }
        public float Range { get { return enterRange; } }

        public virtual bool CanInteract(Soldier who)
        {
            if (IsWreck || who == null || who.CarryingFlag) return false;
            if (Driver == who) return true;
            if (IsOccupied || Locked) return false;
            return OwnerTeam == Teams.Neutral || OwnerTeam == who.team || Time.time >= OwnedUntil;
        }

        public void Interact(Soldier who)
        {
            if (Driver == who) Exit();
            else Enter(who);
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock tintBlock;
        bool tintOn;
        Color tintColor;

        /// <summary>Tint every renderer (burnt wreck) or clear the tint again.</summary>
        protected void SetTint(Color c, bool on)
        {
            tintOn = on;
            tintColor = c;
            if (flash == null || flash.renderers == null) return;
            if (on)
            {
                ApplyTint();
                return;
            }
            for (int i = 0; i < flash.renderers.Length; i++)
            {
                if (flash.renderers[i] != null) flash.renderers[i].SetPropertyBlock(null);
            }
        }

        void ApplyTint()
        {
            if (flash == null || flash.renderers == null) return;
            if (tintBlock == null) tintBlock = new MaterialPropertyBlock();
            for (int i = 0; i < flash.renderers.Length; i++)
            {
                Renderer r = flash.renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(tintBlock);
                tintBlock.SetColor(BaseColorId, tintColor);
                r.SetPropertyBlock(tintBlock);
            }
        }

        /// <summary>A free spot on the ground next to the vehicle for whoever climbs out.</summary>
        protected Vector3 FindExitPoint(float side, float back)
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            Vector3 basePos = transform.position;
            if (terrain != null) basePos.y = terrain.SampleHeight(basePos);
            Vector3 right = MathUtil.Flat(transform.right).normalized, forward = MathUtil.Flat(transform.forward).normalized;
            Vector3[] dirs = { right, -right, -forward, forward };
            float[] dists = { side, side, back, back };
            for (int i = 0; i < dirs.Length; i++)
            {
                Vector3 p = basePos + dirs[i] * dists[i];
                if (terrain != null) p.y = terrain.SampleHeight(p);
                if (Mathf.Abs(p.y - basePos.y) > 1.6f) continue;
                if (terrain != null && (terrain.IsSolidWall(p.x, p.z) || terrain.IsHazard(p.x, p.z))) continue;
                if (Physics.CheckCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.2f, 0.4f, GameLayers.StructureMask, QueryTriggerInteraction.Ignore)) continue;
                return p + Vector3.up * 0.1f;
            }
            return basePos + Vector3.up * 0.3f;
        }
    }
}
