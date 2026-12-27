using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// Everything you see on a soldier: animator states, which gun is in the hand and where its barrel ends,
    /// squash / recoil springs, hit flash, blink, and being hidden in tall grass.
    /// </summary>
    public class SoldierVisual : MonoBehaviour
    {
        public Animator animator;
        [Tooltip("Scaled and nudged for squash and recoil.")]
        public Transform pivot;
        [Tooltip("Parent of the weapon meshes (right hand). Each gun has a child called Muzzle at the end of its barrel.")]
        public Transform weaponRoot;
        public HitFlash flash;
        public Renderer teamRing;
        [Tooltip("Ring on the ground that shows the medic's heal aura.")]
        public Renderer auraRing;
        [Tooltip("Circle around a downed soldier: a teammate has to stand in it. It fills up clockwise while he is being revived (LittleSoilders/ReviveRing shader).")]
        public Renderer reviveRing;

        /// <summary>The parts of the model one class wears (head, body, backpack).</summary>
        [System.Serializable]
        public class Look
        {
            public GameObject[] parts = new GameObject[0];
        }
        [Tooltip("One outfit per soldier class, in class order. The builder fills this from the asset pack's soldier variants.")]
        public Look[] looks = new Look[0];
        [Header("Armor: light, combat, heavy")]
        public GameObject[] vests = new GameObject[0];
        public GameObject[] helmets = new GameObject[0];

        [Header("Team look (materials with the LittleSoilders/Soldier shader)")]
        [Tooltip("Glow on the outline of everyone on the player's side...")]
        [ColorUsage(false, true)] public Color friendRim = new Color(0.15f, 0.8f, 2.2f, 1f);
        [Tooltip("...and of everyone else.")]
        [ColorUsage(false, true)] public Color foeRim = new Color(2.4f, 0.3f, 0.2f, 1f);
        [Tooltip("How much of the team color is mixed into the uniform itself.")]
        [Range(0f, 1f)] public float teamTint = 0.1f;
        [Tooltip("Ring under the feet of friends and of foes.")]
        public Color friendRing = new Color(0.27f, 0.71f, 1f, 0.95f);
        public Color foeRing = new Color(1f, 0.29f, 0.24f, 0.95f);
        [Tooltip("The ring of the person playing: brighter than his teammates'.")]
        public Color ownRing = new Color(0.45f, 1f, 0.95f, 1f);

        [Header("Hidden in tall grass (friends only: enemies are not drawn at all)")]
        [Tooltip("See-through material (LittleSoilders/SoldierGhost) the model wears while it is hidden.")]
        public Material ghostMaterial;
        [Range(0.1f, 1f)] public float ghostAlpha = 0.55f;

        [Header("Head")]
        [Tooltip("Head bone. It is tipped back a little, so the top-down camera sees a face and not only a helmet.")]
        public Transform head;
        [Tooltip("Degrees the head is tipped back.")]
        public float headTilt = 22f;

        public float runAnimSpeed = 1.15f;
        [Tooltip("How far the gun jumps back in the hand per shot (meters).")]
        public float gunKickDistance = 0.09f;
        [Tooltip("How far the barrel flips up per shot (degrees).")]
        public float gunKickAngle = 7f;

        /// <summary>Barrel end of the gun in the hand (null when the gun has no Muzzle child).</summary>
        public Transform CurrentMuzzle { get; private set; }
        /// <summary>The gun mesh that is currently shown.</summary>
        public Transform CurrentGun { get; private set; }

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int Loco0 = Animator.StringToHash("Loco0");
        static readonly int Loco1 = Animator.StringToHash("Loco1");
        static readonly int Fire0 = Animator.StringToHash("Fire0");
        static readonly int Fire1 = Animator.StringToHash("Fire1");
        // pistols (anim set 2): one-handed stance and a single-shot kick
        static readonly int Loco2 = Animator.StringToHash("Loco2");
        static readonly int Fire2 = Animator.StringToHash("Fire2");
        static readonly int Death = Animator.StringToHash("Death");

        int animSet;
        float upperWeight;
        float fireHoldUntil;
        float preparedAt = -9f;
        Vector3 squash = Vector3.one, squashVel;
        float recoil, recoilVel;
        float gunKick, gunKickVel;
        Transform gunParts;
        Vector3 gunScale = Vector3.one;
        float blinkUntil;
        bool renderersHidden;
        bool concealed;
        bool visible = true;
        bool downed;
        MaterialPropertyBlock reviveBlock;
        static readonly int FillId = Shader.PropertyToID("_Fill");
        float auraRadius;
        Renderer[] allRenderers;
        // ---- team look and the see-through state
        static readonly int TeamColorId = Shader.PropertyToID("_TeamColor");
        static readonly int TeamTintId = Shader.PropertyToID("_TeamTint");
        static readonly int GhostAlphaId = Shader.PropertyToID("_Alpha");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        MaterialPropertyBlock teamBlock, ringBlock;
        bool wantGhost, ghostOn;
        Material[][] ghostNormal, ghostSets;
        readonly System.Collections.Generic.Dictionary<Material, Material> ghosts = new System.Collections.Generic.Dictionary<Material, Material>();
        // ---- head
        Quaternion headPlain, headTipped;
        bool headTouched, dead;

        // the bodies he leaves behind
        readonly Ragdoll[] corpses = new Ragdoll[2];

        void Awake()
        {
            allRenderers = GetComponentsInChildren<Renderer>(true);
        }

        void Start()
        {
            // made now, while the model wears its own materials (not the white of a hit, not the see-through one of tall grass)
            corpses[0] = Ragdoll.Create(animator, weaponRoot);
        }

        /// <summary>
        /// He falls over like a rag doll: a copy of the model takes over the pose, the model itself is not drawn anymore.
        /// Returns the body, or null when this model cannot do that.
        /// </summary>
        public Ragdoll Collapse(Vector3 velocity, bool showGun)
        {
            if (corpses[0] == null) return null;
            if (corpses[1] == null && corpses[0].Active) corpses[1] = corpses[0].Twin();
            Ragdoll body = corpses[0];
            if (corpses[1] != null && corpses[0].Active && (!corpses[1].Active || corpses[1].Age > corpses[0].Age)) body = corpses[1];
            dead = true;
            fireHoldUntil = 0f;
            body.Fall(velocity, showGun);
            LastBody = body;
            SetVisible(false);
            return body;
        }

        /// <summary>His body from the last time he died (it may have sunk away already, see Active).</summary>
        public Ragdoll LastBody { get; private set; }

        void OnDestroy()
        {
            foreach (var pair in ghosts)
            {
                if (pair.Value != null) Destroy(pair.Value);
            }
        }

        /// <summary>
        /// Friend or foe at a glance: the outline glows in the team color, the uniform takes a little of it, and so does the ring.
        /// <paramref name="friend"/>: on the side of the person playing. <paramref name="own"/>: the person playing himself.
        /// </summary>
        public void SetTeamLook(bool friend, bool own)
        {
            Renderer[] rs = flash != null ? flash.renderers : null;
            if (rs != null)
            {
                if (teamBlock == null) teamBlock = new MaterialPropertyBlock();
                for (int i = 0; i < rs.Length; i++)
                {
                    if (rs[i] == null) continue;
                    rs[i].GetPropertyBlock(teamBlock);
                    teamBlock.SetColor(TeamColorId, friend ? friendRim : foeRim);
                    teamBlock.SetFloat(TeamTintId, teamTint);
                    teamBlock.SetFloat(GhostAlphaId, ghostAlpha);
                    rs[i].SetPropertyBlock(teamBlock);
                }
            }
            if (teamRing != null)
            {
                if (ringBlock == null) ringBlock = new MaterialPropertyBlock();
                teamRing.GetPropertyBlock(ringBlock);
                ringBlock.SetColor(BaseColorId, own ? ownRing : (friend ? friendRing : foeRing));
                teamRing.SetPropertyBlock(ringBlock);
            }
        }

        /// <summary>See-through: hidden in tall grass, but shown to his own side (and to himself).</summary>
        public void SetGhost(bool value)
        {
            wantGhost = value;
        }

        Material GhostOf(Material source)
        {
            if (source == null) return ghostMaterial;
            Material g;
            if (ghosts.TryGetValue(source, out g) && g != null) return g;
            g = new Material(ghostMaterial);
            g.name = source.name + " (ghost)";
            if (source.HasProperty(BaseMapId)) g.SetTexture(BaseMapId, source.GetTexture(BaseMapId));
            if (source.HasProperty(BaseColorId)) g.SetColor(BaseColorId, source.GetColor(BaseColorId));
            ghosts[source] = g;
            return g;
        }

        void ApplyGhost(bool on)
        {
            ghostOn = on;
            Renderer[] rs = flash != null ? flash.renderers : null;
            if (rs == null || ghostMaterial == null) return;
            if (ghostNormal == null || ghostNormal.Length != rs.Length)
            {
                ghostNormal = new Material[rs.Length][];
                ghostSets = new Material[rs.Length][];
            }
            for (int i = 0; i < rs.Length; i++)
            {
                Renderer r = rs[i];
                if (r == null) continue;
                if (on)
                {
                    Material[] now = r.sharedMaterials;
                    ghostNormal[i] = now;
                    if (ghostSets[i] == null || ghostSets[i].Length != now.Length) ghostSets[i] = new Material[now.Length];
                    for (int k = 0; k < now.Length; k++) ghostSets[i][k] = GhostOf(now[k]);
                    r.sharedMaterials = ghostSets[i];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                else if (ghostNormal[i] != null)
                {
                    r.sharedMaterials = ghostNormal[i];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    ghostNormal[i] = null;
                }
            }
        }

        /// <summary>Walk / idle state for an animation set (falls back to the rifle one when the controller has no such state).</summary>
        int LocoState(int set)
        {
            if (set == 1) return Loco1;
            if (set == 2 && animator != null && animator.HasState(0, Loco2)) return Loco2;
            return Loco0;
        }

        bool PistolSet(WeaponDefinition def)
        {
            return def != null && def.animSet == 2 && animator != null && animator.HasState(1, Fire2);
        }

        public void SetWeapon(WeaponDefinition def)
        {
            if (def == null) return;
            ResetGunPose();
            CurrentGun = null;
            CurrentMuzzle = null;
            gunParts = null;
            if (weaponRoot != null)
            {
                for (int i = 0; i < weaponRoot.childCount; i++)
                {
                    Transform c = weaponRoot.GetChild(i);
                    bool isGun = c.name == def.handModel;
                    bool isParts = c.name == def.handModel + "_parts";
                    c.gameObject.SetActive(isGun || isParts);
                    if (isGun)
                    {
                        CurrentGun = c;
                        CurrentMuzzle = c.Find("Muzzle");
                        gunScale = c.localScale;
                    }
                    else if (isParts) gunParts = c;
                }
            }
            animSet = def.animSet;
            if (animator != null && animator.isActiveAndEnabled)
                animator.CrossFadeInFixedTime(LocoState(animSet), 0.12f, 0);
            Punch(0.22f);
        }

        public void SetSpeed(float speed01)
        {
            if (animator == null || !animator.isActiveAndEnabled) return;
            animator.SetFloat(SpeedId, speed01, 0.07f, Time.deltaTime);
        }

        /// <summary>
        /// Snap into the firing pose right now, before the shot is created, so the bullet can start at the real barrel end.
        /// </summary>
        public void PrepareShot(WeaponDefinition def)
        {
            if (def == null || animator == null || !animator.isActiveAndEnabled) return;
            preparedAt = Time.time;
            bool alreadyFiring = Time.time < fireHoldUntil && upperWeight > 0.95f;
            bool pistol = PistolSet(def);
            if (def.animSet == 1)
            {
                animator.Play(Fire1, 1, 0.12f);
                fireHoldUntil = Time.time + 0.55f;
            }
            else if (pistol)
            {
                // every pistol shot is its own little animation
                animator.Play(Fire2, 1, 0.05f);
                fireHoldUntil = Time.time + 0.42f;
            }
            else
            {
                if (!alreadyFiring) animator.Play(Fire0, 1, 0f);
                fireHoldUntil = Time.time + 0.32f;
            }
            if (alreadyFiring && def.animSet != 1 && !pistol) return;
            upperWeight = 1f;
            animator.SetLayerWeight(1, 1f);
            ResetGunPose();
            animator.Update(0f);
        }

        /// <summary>One shot left the barrel: kick the gun and the body.</summary>
        public void Shoot(WeaponDefinition def)
        {
            if (def == null) return;
            fireHoldUntil = Mathf.Max(fireHoldUntil, Time.time + (def.animSet == 1 ? 0.55f : def.animSet == 2 ? 0.42f : 0.32f));
            // the next round of a pistol magazine: nobody prepared this shot, so play its kick here
            if (Time.time - preparedAt > 0.1f && animator != null && animator.isActiveAndEnabled && PistolSet(def)) animator.Play(Fire2, 1, 0.05f);
            recoilVel -= 2.2f + def.recoil * 2.5f;
            gunKickVel += 14f + def.recoil * 6f;
        }

        public void Hit(float strength)
        {
            if (flash != null) flash.Flash(1f);
            Punch(-0.18f * Mathf.Clamp(strength, 0.5f, 2f));
        }

        /// <summary>A longer white flash than a hit gives (the killing hit).</summary>
        public void FlashLong(float seconds)
        {
            if (flash != null) flash.Flash(Color.white, 1f, seconds);
        }

        /// <summary>Positive = stretch up, negative = squash down.</summary>
        public void Punch(float amount)
        {
            squashVel += new Vector3(-amount, amount, -amount) * 20f;
        }

        /// <param name="alreadyDown">He was lying on the ground already (downed): do not play the fall again.</param>
        public void Die(bool alreadyDown = false)
        {
            dead = true;
            fireHoldUntil = 0f;
            if (!alreadyDown && animator != null && animator.isActiveAndEnabled) animator.CrossFadeInFixedTime(Death, 0.05f, 0, 0f);
        }

        public void ResetVisual()
        {
            fireHoldUntil = 0f;
            upperWeight = 0f;
            squash = Vector3.one;
            squashVel = Vector3.zero;
            recoil = 0f;
            recoilVel = 0f;
            gunKick = 0f;
            gunKickVel = 0f;
            concealed = false;
            dead = false;
            wantGhost = false;
            SetVisible(true);
            if (animator != null && animator.isActiveAndEnabled)
            {
                animator.Rebind();
                animator.Update(0f);
                animator.Play(LocoState(animSet), 0, 0f);
            }
        }

        /// <summary>Wear the outfit of a class.</summary>
        public void SetLook(int index)
        {
            if (looks == null || looks.Length == 0) return;
            index = Mathf.Clamp(index, 0, looks.Length - 1);
            for (int i = 0; i < looks.Length; i++)
            {
                if (i == index || looks[i] == null) continue;
                foreach (GameObject part in looks[i].parts) if (part != null) part.SetActive(false);
            }
            // after the others are off: outfits share parts (the same backpack)
            if (looks[index] != null)
            {
                foreach (GameObject part in looks[index].parts) if (part != null) part.SetActive(true);
            }
        }

        /// <summary>Show the vest and the helmet of these levels (0 = none).</summary>
        public void SetGear(int vest, int helmet)
        {
            for (int i = 0; i < vests.Length; i++) if (vests[i] != null) vests[i].SetActive(i == vest - 1);
            for (int i = 0; i < helmets.Length; i++) if (helmets[i] != null) helmets[i].SetActive(i == helmet - 1);
        }

        /// <summary>Lie down (the death pose, held) or get back up.</summary>
        public void SetDowned(bool value)
        {
            downed = value;
            fireHoldUntil = 0f;
            if (animator != null && animator.isActiveAndEnabled)
            {
                if (value)
                {
                    animator.SetLayerWeight(1, 0f);
                    upperWeight = 0f;
                    animator.CrossFadeInFixedTime(Death, 0.08f, 0, 0f);
                }
                else
                {
                    animator.Rebind();
                    animator.Update(0f);
                    animator.Play(LocoState(animSet), 0, 0f);
                }
            }
            if (reviveRing != null)
            {
                reviveRing.transform.localScale = Vector3.one * ReviveRules.Radius * 2f;
                reviveRing.gameObject.SetActive(value && visible);
            }
            if (value) SetRevive(0f, false);
            else Punch(0.35f);
        }

        /// <summary>How far the revive is (0..1): the circle fills up clockwise with it.</summary>
        public void SetRevive(float progress, bool helping)
        {
            if (reviveRing == null || !downed) return;
            if (reviveBlock == null) reviveBlock = new MaterialPropertyBlock();
            reviveRing.GetPropertyBlock(reviveBlock);
            reviveBlock.SetFloat(FillId, Mathf.Clamp01(progress));
            reviveRing.SetPropertyBlock(reviveBlock);
            // the circle pulses while nobody is helping, and it does not turn with the crawling soldier
            float pulse = helping ? 1f : 1f + Mathf.Sin(Time.time * 5f) * 0.04f;
            reviveRing.transform.localScale = Vector3.one * ReviveRules.Radius * 2f * pulse;
            reviveRing.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        }

        public void HideRevive()
        {
            downed = false;
            if (reviveRing != null) reviveRing.gameObject.SetActive(false);
        }

        /// <summary>Show the heal aura ring with this radius in meters; 0 hides it.</summary>
        public void SetAura(float radius)
        {
            auraRadius = radius;
            if (auraRing == null) return;
            auraRing.transform.localScale = Vector3.one * Mathf.Max(0.1f, radius * 2f);
            auraRing.gameObject.SetActive(radius > 0f && visible);
        }

        public void SetVisible(bool value)
        {
            visible = value;
            if (pivot != null) pivot.gameObject.SetActive(value);
            if (teamRing != null) teamRing.gameObject.SetActive(value);
            if (auraRing != null) auraRing.gameObject.SetActive(value && auraRadius > 0f);
            if (reviveRing != null) reviveRing.gameObject.SetActive(value && downed);
            if (value) ApplyRenderers(false);
        }

        /// <summary>Blink for a while (spawn protection).</summary>
        public void Blink(float seconds)
        {
            blinkUntil = Time.time + seconds;
        }

        /// <summary>Hidden in tall grass from whoever is watching this screen.</summary>
        public void SetConcealed(bool value)
        {
            concealed = value;
        }

        void ApplyRenderers(bool hide)
        {
            if (hide == renderersHidden || allRenderers == null) return;
            renderersHidden = hide;
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] != null) allRenderers[i].enabled = !hide;
            }
        }

        void ResetGunPose()
        {
            if (CurrentGun != null)
            {
                CurrentGun.localPosition = Vector3.zero;
                CurrentGun.localRotation = Quaternion.identity;
            }
            if (gunParts != null)
            {
                gunParts.localPosition = Vector3.zero;
                gunParts.localRotation = Quaternion.identity;
            }
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (animator != null && animator.isActiveAndEnabled)
            {
                upperWeight = Mathf.MoveTowards(upperWeight, Time.time < fireHoldUntil ? 1f : 0f, dt * 9f);
                animator.SetLayerWeight(1, upperWeight);
            }

            if (pivot != null)
            {
                squash = MathUtil.Spring(squash, Vector3.one, ref squashVel, 300f, 18f, dt);
                recoil = MathUtil.Spring(recoil, 0f, ref recoilVel, 240f, 20f, dt);
                pivot.localScale = squash;
                pivot.localPosition = new Vector3(0f, 0f, Mathf.Clamp(recoil, -0.5f, 0.5f));
            }

            // the gun jumps back and flips up in the hand (the barrel is local +Z, "up" for the gun is local -X)
            gunKick = MathUtil.Spring(gunKick, 0f, ref gunKickVel, 420f, 24f, dt);
            if (CurrentGun != null)
            {
                float k = Mathf.Clamp(gunKick, -0.4f, 1.2f);
                Vector3 pos = new Vector3(0f, 0f, -k * gunKickDistance / Mathf.Max(0.01f, weaponRoot.lossyScale.z));
                Quaternion rot = Quaternion.Euler(0f, -k * gunKickAngle, 0f);
                CurrentGun.localPosition = pos;
                CurrentGun.localRotation = rot;
                if (gunParts != null)
                {
                    gunParts.localPosition = pos;
                    gunParts.localRotation = rot;
                }
            }

            if (visible)
            {
                bool blink = Time.time < blinkUntil && Mathf.Repeat(Time.time * 9f, 1f) < 0.4f;
                ApplyRenderers(blink || concealed);
            }

            // the materials belong to the hit flash while it lasts; the see-through look waits for it
            if (wantGhost != ghostOn && (flash == null || !flash.Flashing)) ApplyGhost(wantGhost);

            // chin up: the animation has set the bone for this frame, tip it back on top of that.
            // (If nothing animated the bone since last frame, start again from where it was, or the tilt would pile up.)
            if (head != null)
            {
                if (headTouched && head.localRotation == headTipped) head.localRotation = headPlain;
                headPlain = head.localRotation;
                if (headTilt != 0f && !dead && !downed)
                {
                    head.rotation = Quaternion.AngleAxis(-headTilt, transform.right) * head.rotation;
                    headTipped = head.localRotation;
                    headTouched = true;
                }
                else headTouched = false;
            }
        }
    }
}
