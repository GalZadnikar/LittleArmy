using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    public enum FireKind { Bullet, Rocket, Lob }

    /// <summary>All the numbers for one weapon. Tweak these assets (Assets/_Project/ScriptableObjects/Weapons) to tune the feel.</summary>
    [CreateAssetMenu(menuName = "LittleSoilders/Weapon", fileName = "Weapon")]
    public class WeaponDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Rifle";
        [Range(1, 4)] public int tier = 1;
        public Color tierColor = Color.white;
        public FireKind kind = FireKind.Bullet;
        [Tooltip("Name of the weapon mesh under the soldier's right hand.")]
        public string handModel = "w_ak47";
        [Tooltip("0 = rifle animations, 1 = launcher animations.")]
        public int animSet = 0;
        [Tooltip("Model shown on the ground pickup.")]
        public GameObject pickupModel;
        [Tooltip("Picture of the gun for the gun cards on the HUD (the builder renders it from the pickup model).")]
        public Sprite icon;
        [Tooltip("Big gun: the HUD shows a large reload countdown. Pair it with a low Move Speed Mul and a long reload.")]
        public bool heavy;
        [Tooltip("One-time item (hand grenade): picked up on touch whatever you carry, used straight from the hands, and when it is gone the gun you had before is back.")]
        public bool consumable;

        [Header("Attack (one tap = one burst)")]
        public float damage = 100f;
        [Tooltip("Projectiles per shot (shotgun).")]
        public int pellets = 1;
        public int burstCount = 3;
        public float burstInterval = 0.08f;
        public float spreadDeg = 3f;
        [Tooltip("Spread pellets evenly across the cone instead of randomly.")]
        public bool evenSpread;
        public float projectileSpeed = 34f;
        [Tooltip("Random difference in bullet speed, as a share (shotgun: the pellets do not fly in one row).")]
        [Range(0f, 0.4f)] public float speedJitter = 0f;
        public float projectileRadius = 0.12f;
        [Tooltip("How far a shot goes, in meters from whoever fires it: the radius of the dashed circle around the player.")]
        public float range = 11f;
        [Tooltip("Pause after a burst before the next one.")]
        public float cooldown = 0.25f;
        public GameObject projectilePrefab;
        [Tooltip("Bullets keep full damage up to this share of the range...")]
        [Range(0f, 1f)] public float falloffStart = 1f;
        [Tooltip("...and reach this multiplier at full range. Below 1 = weaker far away (SMG, shotgun), above 1 = stronger far away (sniper).")]
        public float falloffEnd = 1f;

        [Header("Critical hits")]
        [Tooltip("Chance that a round hits critically. Rolled once per round: all the pellets of a shotgun blast together.")]
        [Range(0f, 1f)] public float critChance = 0f;
        [Tooltip("Damage multiplier of a critical hit (fighters and vehicles only, walls do not care).")]
        public float critMul = 1.7f;

        [Header("Stream (automatic guns)")]
        [Tooltip("Automatic: it keeps firing for as long as the aim stick or the fire button is held, every round goes where the aim points at that moment, and one bar runs straight into the next. One ammo bar = Burst Count rounds.")]
        public bool automatic;
        [Tooltip("How fast the stream can swing to a new direction while it fires (degrees per second). 0 = at once. Heavy guns sweep slower.")]
        public float aimTurnSpeed = 0f;
        [Tooltip("Auto-aimed bullets bend toward their target this fast (degrees per second). 0 = dead straight. Manual shots never bend.")]
        public float homing = 0f;

        [Header("Ammo (Brawl style bars)")]
        public int ammoMax = 3;
        [Tooltip("Seconds to reload one bar.")]
        public float reloadTime = 1.3f;
        [Tooltip("Attacks this gun has in total. When they are gone the soldier falls back to the starter gun until more ammo or another gun is found. 0 = unlimited (starter gun, vehicles).")]
        public int reserveShots = 0;

        [Header("Magazine (controls where the trigger is held: Stop and shoot, Run and gun)")]
        [Tooltip("Rounds in one magazine. 0 = this gun always uses its ammo bars.")]
        public int magazineSize = 0;
        [Tooltip("Seconds between two rounds while the trigger is held.")]
        public float magazineInterval = 0.1f;
        [Tooltip("Seconds to change the magazine.")]
        public float magazineReload = 1.4f;
        [Tooltip("Degrees of spread added at a full run (Run and gun).")]
        public float runSpreadDeg = 12f;

        [Header("Impact")]
        [Tooltip("Effect when a bullet hits a fighter. It points along the shot.")]
        public VfxId hitVfx = VfxId.HitBullet;
        public float knockback = 1.5f;
        [Tooltip("Size of the bite a single bullet takes out of the ground.")]
        public float chipRadius = 0.5f;
        public float chipDepth = 0.14f;
        public float structureDamageMul = 1f;
        [Tooltip("How many fighters a bullet passes through before it stops (sniper, shotgun).")]
        public int pierce = 0;
        [Tooltip("What is left of the damage after each fighter it has passed through.")]
        [Range(0f, 1f)] public float pierceDamageMul = 1f;
        public bool explosive;
        public ExplosionSpec explosion = new ExplosionSpec();

        [Header("Lob")]
        public float lobHeight = 4f;
        public float lobMinTime = 0.45f;
        public float lobMaxTime = 1f;
        [Tooltip("With several pellets: how far apart lobbed shots land (cluster bombs).")]
        public float lobScatter = 1.2f;
        [Tooltip("Grenade that bounces: seconds from its first touch of the ground (or a wall) to the explosion. 0 = it explodes where it lands.")]
        public float fuseTime = 0f;
        [Tooltip("Grenade with a fuse that comes down right on somebody goes off at once and does this much on top. 0 = it bounces off him.")]
        public float directDamage = 0f;
        [Tooltip("Share of its speed a bouncing grenade keeps, up and along the ground.")]
        [Range(0f, 0.9f)] public float bounce = 0.44f;

        [Header("Feel")]
        public VfxId muzzleVfx = VfxId.MuzzleRifle;
        public float muzzleScale = 1f;
        [Tooltip("Second effect at the barrel (smoke puff, shock ring).")]
        public VfxId muzzleExtraVfx = VfxId.None;
        public float muzzleExtraScale = 1f;
        [Tooltip("Size of the impact effects of a bullet.")]
        public float impactScale = 1f;
        [Tooltip("Extra effect where a bullet lands, on top of the dust / sparks / hit puff (shock ring, heavy spark).")]
        public VfxId impactExtraVfx = VfxId.None;
        public float impactExtraScale = 1f;
        [Tooltip("When the player's bullet hits a fighter: freeze for this long...")]
        public float hitStop = 0f;
        [Tooltip("...and shake the camera this much.")]
        [Range(0f, 1f)] public float hitShake = 0f;
        [Tooltip("Spent case thrown out of the gun on every shot.")]
        public VfxId casingVfx = VfxId.None;
        [Tooltip("Effect behind the shooter (rocket launcher back blast).")]
        public VfxId backBlastVfx = VfxId.None;
        [Tooltip("Brightness of the light pop at the muzzle. 0 = none.")]
        public float muzzleLight = 2.2f;
        public SfxId fireSfx = SfxId.ShotRifle;
        public float firePitch = 1f;
        public float fireVolume = 1f;
        [Tooltip("Camera push against the shot direction.")]
        public float cameraKick = 0.12f;
        [Range(0f, 1f)] public float cameraShake = 0.06f;
        [Tooltip("How hard the shooter is pushed back.")]
        public float recoil = 0.6f;
        public float moveSpeedMul = 1f;
        [Tooltip("Width of the manual aim strip.")]
        public float aimWidth = 0.5f;

        public float BurstDuration { get { return Mathf.Max(0, burstCount - 1) * burstInterval; } }
    }
}
