using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// The thing inside the bunker that the attackers have to destroy.
    /// </summary>
    public class BunkerCore : MonoBehaviour
    {
        public Health health;
        public Targetable targetable;
        public HitFlash flash;
        [Tooltip("Parts tinted with the color of the team that defends it.")]
        public Renderer[] teamRenderers;
        public ExplosionSpec deathExplosion = new ExplosionSpec();

        public bool Alive { get { return health != null && health.IsAlive; } }
        public event System.Action Destroyed;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;

        void Awake()
        {
            if (health == null) health = GetComponent<Health>();
            if (targetable == null) targetable = GetComponent<Targetable>();
        }

        void Start()
        {
            health.Damaged += OnDamaged;
            health.Died += OnDied;
            if (WorldBars.I != null) WorldBars.I.RegisterObject(transform, health, 3.9f, "CORE");
        }

        public void SetTeam(int team, Color color)
        {
            health.team = team;
            if (targetable != null)
            {
                targetable.team = team;
                targetable.health = health;
            }
            if (block == null) block = new MaterialPropertyBlock();
            for (int i = 0; teamRenderers != null && i < teamRenderers.Length; i++)
            {
                if (teamRenderers[i] == null) continue;
                teamRenderers[i].GetPropertyBlock(block);
                block.SetColor(BaseColorId, color);
                block.SetColor(EmissionId, color * 0.9f);
                teamRenderers[i].SetPropertyBlock(block);
            }
        }

        void OnDamaged(DamageInfo info)
        {
            if (flash != null) flash.Flash(1f);
            DamageNumbers.Hit(transform, 3.2f, info.amount, info.explosive ? DamageNumbers.Style.Explosive : DamageNumbers.Style.Normal);
            Sfx.Play(SfxId.ImpactHard, transform.position, 0.8f);
        }

        void OnDied(DamageInfo info)
        {
            if (targetable != null) targetable.enabled = false;
            Explosion.Detonate(transform.position + Vector3.up, deathExplosion, null, Teams.Neutral, null);
            if (Destroyed != null) Destroyed();
            gameObject.SetActive(false);
        }
    }
}
