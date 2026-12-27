using TMPro;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A vest or a helmet on the ground. Whoever walks over it puts it on when it is better than what he wears; there is nothing to press.
    /// Comes out of crates and off the dead (a used vest with what is left of it).
    /// </summary>
    public class GearPickup : MonoBehaviour, IInteractable
    {
        [Tooltip("Vest 1, 2, 3, helmet 1, 2, 3.")]
        public GameObject[] models = new GameObject[0];
        public Transform modelRoot;
        public Renderer ring, glow;
        public TextMeshPro label;
        public LootBeam beam;
        public float spinSpeed = 90f;
        public float grace = 0.35f;

        public GearKind Kind { get; private set; }
        public int Level { get; private set; }
        float points = -1f;

        float born, popT, popTime = 0.6f, popHeight = 2.4f;
        bool popping, taken;
        Vector3 from, rest;
        float nextNo;
        MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void OnEnable()
        {
            if (!WeaponPickup.Interactables.Contains(this)) WeaponPickup.Interactables.Add(this);
        }

        void OnDisable()
        {
            WeaponPickup.Interactables.Remove(this);
        }

        public bool Improves(Soldier s)
        {
            return !taken && s != null && s.GearImproves(Kind, Level, points);
        }

        public void Setup(GearKind kind, int level, float left, Vector3 position, Vector3 popFrom)
        {
            Kind = kind;
            Level = Mathf.Clamp(level, 1, 3);
            points = left;
            if (DestructibleTerrain.I != null) position.y = DestructibleTerrain.I.SampleHeight(position);
            rest = position;
            from = popFrom;
            popping = true;
            popT = 0f;
            born = Time.time;
            int index = (kind == GearKind.Vest ? 0 : 3) + Level - 1;
            for (int i = 0; i < models.Length; i++) if (models[i] != null) models[i].SetActive(i == index);
            Color c = GearRules.ColorOf(Level);
            if (block == null) block = new MaterialPropertyBlock();
            Tint(ring, c, 0.9f);
            Tint(glow, c, 0.35f);
            if (label != null)
            {
                bool used = kind == GearKind.Vest && left >= 0f && left < GearRules.VestPoints(Level) - 1f;
                label.text = GearRules.Name(kind, Level) + (used ? "  " + Mathf.CeilToInt(left) : "");
                label.color = Color.Lerp(c, Color.white, 0.35f);
            }
            if (ring != null) ring.enabled = false;
            transform.position = from;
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
                Vector3 p = Vector3.Lerp(from, rest, t);
                p.y += popHeight * 4f * t * (1f - t);
                transform.position = p;
                if (t >= 1f)
                {
                    popping = false;
                    if (ring != null) ring.enabled = true;
                    if (beam != null) beam.Show(GearRules.ColorOf(Level), Level + 1);
                    if (!FogOfWar.HiddenFromPlayer(rest))
                    {
                        Vfx.Spawn(VfxId.DustPoof, rest + Vector3.up * 0.1f, Quaternion.identity, 0.6f);
                        Sfx.Play(SfxId.ImpactHard, rest, 0.6f, 0.8f);
                    }
                }
            }
            else
            {
                if (DestructibleTerrain.I != null) rest.y = Mathf.MoveTowards(rest.y, DestructibleTerrain.I.SampleHeight(rest), 6f * Time.deltaTime);
                transform.position = rest;
            }
            if (modelRoot != null)
            {
                modelRoot.localPosition = new Vector3(0f, 0.8f + Mathf.Sin((Time.time - born) * 2.6f) * 0.12f, 0f);
                modelRoot.Rotate(0f, (popping ? 900f : spinSpeed) * Time.deltaTime, 0f, Space.World);
            }
            if (label != null && GameCamera.I != null) label.transform.rotation = GameCamera.I.transform.rotation;
        }

        void OnTriggerStay(Collider other)
        {
            if (taken || popping || Time.time - born < grace) return;
            Soldier s = other.GetComponentInParent<Soldier>();
            if (s == null || !s.CanAct) return;
            if (!Improves(s))
            {
                if (s.isPlayer && Time.time >= nextNo)
                {
                    nextNo = Time.time + 2.5f;
                    DamageNumbers.ShowText(transform.position + Vector3.up * 1.6f, "YOURS IS BETTER", DamageNumbers.Style.Normal, 0.75f);
                }
                return;
            }
            taken = true;
            s.Wear(Kind, Level, points);
            if (!s.HiddenFromPlayer)
            {
                Vfx.SpawnTinted(VfxId.FlagBurst, transform.position + Vector3.up * 0.7f, Quaternion.identity, 0.6f, GearRules.ColorOf(Level));
                Sfx.Play(SfxId.EnterVehicle, transform.position, 0.8f, 1.5f);
                Sfx.Play(SfxId.Pickup, transform.position, 0.8f, 0.9f + Level * 0.1f);
            }
            Destroy(gameObject);
        }

        // ---- it shares the list of things on the ground with the guns, but there is nothing to press
        public string Prompt { get { return ""; } }
        public Vector3 Position { get { return transform.position; } }
        public float Range { get { return 0f; } }
        public bool CanInteract(Soldier who) { return false; }
        public void Interact(Soldier who) { }
    }
}
