using UnityEngine;

namespace DawnOfPlay.LittleSoilders
{
    /// <summary>
    /// A dead soldier: a copy of his model with a body in every limb, thrown by the hit that killed him. It falls, tumbles, lies
    /// there for a while and sinks into the ground. Every soldier owns up to two of them (SoldierVisual), used again and again.
    /// The limbs are on the Debris layer but only touch ground and walls: nobody stumbles over a body, and blasts still throw it.
    /// </summary>
    public class Ragdoll : MonoBehaviour
    {
        /// <summary>Seconds a body lies there before it sinks away.</summary>
        public static float lieTime = 7f;
        const float SinkTime = 1.1f;

        [SerializeField] Transform[] source;
        [SerializeField] Transform[] mine;
        [SerializeField] Rigidbody[] bodies;
        [SerializeField] Renderer[] renderers;
        [SerializeField] Transform hips;
        [SerializeField] Transform hand;
        [SerializeField] float modelScale = 1f;

        float age;
        float nextFogCheck;
        bool landed, sinking;
        int bornFrame = -1;

        /// <summary>Lying around right now.</summary>
        public bool Active { get { return gameObject.activeSelf; } }
        public float Age { get { return age; } }
        /// <summary>The middle of the body: the camera follows this when the person playing dies.</summary>
        public Transform Center { get { return hips; } }
        /// <summary>Made by the very blast that is being worked out: it has its push already.</summary>
        public bool BornThisFrame { get { return bornFrame == Time.frameCount; } }

        // ------------------------------------------------------------------ making one

        /// <summary>Copy the model of a soldier and give it bones that fall. Null when the model is not a human one.</summary>
        public static Ragdoll Create(Animator animator, Transform weaponRoot)
        {
            if (animator == null || !animator.isHuman) return null;
            // under a switched-off parent nothing in the copy wakes up before it has been taken apart
            var holder = new GameObject("[Body being made]");
            holder.SetActive(false);
            GameObject go = Instantiate(animator.gameObject, holder.transform);
            go.name = "Body of " + animator.transform.root.name;
            var r = go.AddComponent<Ragdoll>();
            r.source = animator.GetComponentsInChildren<Transform>(true);
            r.mine = go.GetComponentsInChildren<Transform>(true);
            r.modelScale = animator.transform.localScale.x;
            bool ok = r.mine.Length == r.source.Length && r.AddBodies(animator);
            if (ok && weaponRoot != null) r.hand = r.Mine(weaponRoot);
            foreach (Animator a in go.GetComponentsInChildren<Animator>(true)) DestroyImmediate(a);
            r.renderers = go.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer rend in r.renderers)
            {
                var skin = rend as SkinnedMeshRenderer;
                // the limbs leave the place where the model stood: its bounds have to go with them
                if (skin != null) skin.updateWhenOffscreen = true;
            }
            go.SetActive(false);
            go.transform.SetParent(null, false);
            Destroy(holder);
            if (ok) return r;
            Destroy(go);
            return null;
        }

        /// <summary>The transform of this copy that stands for one of the original.</summary>
        Transform Mine(Transform original)
        {
            for (int i = 0; i < source.Length; i++)
            {
                if (source[i] == original) return mine[i];
            }
            return null;
        }

        bool AddBodies(Animator a)
        {
            Transform pelvis = a.GetBoneTransform(HumanBodyBones.Hips), spine = a.GetBoneTransform(HumanBodyBones.Spine), head = a.GetBoneTransform(HumanBodyBones.Head);
            if (pelvis == null || spine == null || head == null) return false;
            var list = new System.Collections.Generic.List<Rigidbody>();
            Vector3 up = (head.position - pelvis.position).normalized;
            Rigidbody hip = Ball(pelvis, up * 0.04f, 0.24f, 3f);
            hips = hip.transform;
            list.Add(hip);
            Rigidbody chest = Bone(spine, spine.position, head.position - up * 0.1f, 0.25f, 3f);
            Join(chest, hip, 15f, 28f);
            list.Add(chest);
            Rigidbody skull = Ball(head, up * 0.2f, 0.27f, 1.4f);
            Join(skull, chest, 30f, 38f);
            list.Add(skull);
            for (int s = 0; s < 2; s++)
            {
                bool left = s == 0;
                Limb(a, list, chest, left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm, left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm,
                    left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand, 0.11f, 0.6f, 85f, 80f);
                Limb(a, list, hip, left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg, left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg,
                    left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot, 0.13f, 0.9f, 60f, 60f);
            }
            bodies = list.ToArray();
            return true;
        }

        /// <summary>Two bones of an arm or a leg.</summary>
        void Limb(Animator a, System.Collections.Generic.List<Rigidbody> list, Rigidbody trunk, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, float radius, float mass, float swingUpper, float swingLower)
        {
            Transform u = a.GetBoneTransform(upper), l = a.GetBoneTransform(lower), e = a.GetBoneTransform(end);
            if (u == null || l == null || e == null) return;
            Rigidbody first = Bone(u, u.position, l.position, radius, mass);
            Join(first, trunk, 25f, swingUpper);
            list.Add(first);
            // boots and fists stick out past the last joint
            Rigidbody second = Bone(l, l.position, e.position + (e.position - l.position).normalized * 0.12f, radius * 0.92f, mass * 0.8f);
            Join(second, first, 8f, swingLower);
            list.Add(second);
        }

        Rigidbody Body(Transform bone, float mass)
        {
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.12f;
            rb.angularDamping = 1.1f;
            rb.maxAngularVelocity = 13f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = 10;
            rb.solverVelocityIterations = 2;
            return rb;
        }

        static void Loose(Collider c)
        {
            c.gameObject.layer = GameLayers.Debris;
            // ground and walls only: no bricks, no other bodies, not even its own other limbs
            c.excludeLayers = ~(GameLayers.GroundMask | GameLayers.StructureMask);
        }

        Rigidbody Ball(Transform original, Vector3 offset, float radius, float mass)
        {
            Transform bone = Mine(original);
            var c = bone.gameObject.AddComponent<SphereCollider>();
            float scale = Mathf.Max(0.001f, original.lossyScale.x);
            c.center = original.InverseTransformVector(offset);
            c.radius = radius / scale;
            Loose(c);
            return Body(bone, mass);
        }

        Rigidbody Bone(Transform original, Vector3 from, Vector3 to, float radius, float mass)
        {
            Transform bone = Mine(original);
            var c = bone.gameObject.AddComponent<CapsuleCollider>();
            float scale = Mathf.Max(0.001f, original.lossyScale.x);
            Vector3 along = original.InverseTransformVector(to - from);
            c.direction = LongAxis(along);
            c.center = original.InverseTransformPoint((from + to) * 0.5f);
            c.radius = radius / scale;
            c.height = along.magnitude + radius * 1.4f / scale;
            Loose(c);
            return Body(bone, mass);
        }

        static int LongAxis(Vector3 v)
        {
            v = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            return v.x >= v.y && v.x >= v.z ? 0 : v.y >= v.z ? 1 : 2;
        }

        static void Join(Rigidbody part, Rigidbody to, float twist, float swing)
        {
            var j = part.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = to;
            j.anchor = Vector3.zero;
            // the bones of this rig run along one of their own axes: that is the one a limb twists around
            var capsule = part.GetComponent<CapsuleCollider>();
            int axis = capsule != null ? capsule.direction : 0;
            j.axis = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
            j.swingAxis = axis == 0 ? Vector3.up : axis == 1 ? Vector3.forward : Vector3.right;
            j.lowTwistLimit = Limit(-twist);
            j.highTwistLimit = Limit(twist);
            j.swing1Limit = Limit(swing);
            j.swing2Limit = Limit(swing);
            j.enableProjection = true;
            j.projectionDistance = 0.05f;
            j.projectionAngle = 12f;
            j.enablePreprocessing = false;
        }

        static SoftJointLimit Limit(float degrees)
        {
            var l = new SoftJointLimit();
            l.limit = degrees;
            l.contactDistance = 4f;
            return l;
        }

        /// <summary>A second one for the same soldier.</summary>
        public Ragdoll Twin()
        {
            bool was = gameObject.activeSelf;
            if (was) gameObject.SetActive(false);
            Ragdoll r = Instantiate(this);
            r.gameObject.SetActive(false);
            if (was) gameObject.SetActive(true);
            return r;
        }

        // ------------------------------------------------------------------ falling

        /// <summary>
        /// Take over the pose the soldier has right now and fall. <paramref name="velocity"/>: how fast he is thrown.
        /// <paramref name="showGun"/>: the gun stays in his hand (it did not drop on the ground as something to pick up).
        /// </summary>
        public void Fall(Vector3 velocity, bool showGun)
        {
            gameObject.SetActive(false);
            Transform model = source[0];
            if (model == null) return;
            transform.SetPositionAndRotation(model.position, model.rotation);
            transform.localScale = Vector3.one * modelScale;
            for (int i = 1; i < mine.Length; i++)
            {
                Transform from = source[i], to = mine[i];
                if (from == null || to == null) continue;
                to.localPosition = from.localPosition;
                to.localRotation = from.localRotation;
                to.localScale = from.localScale;
                if (to.gameObject.activeSelf != from.gameObject.activeSelf) to.gameObject.SetActive(from.gameObject.activeSelf);
            }
            if (!showGun && hand != null)
            {
                for (int i = 0; i < hand.childCount; i++) hand.GetChild(i).gameObject.SetActive(false);
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) renderers[i].enabled = true;
            }
            for (int i = 0; i < bodies.Length; i++) bodies[i].isKinematic = false;
            age = 0f;
            landed = false;
            sinking = false;
            nextFogCheck = 0f;
            bornFrame = Time.frameCount;
            // the joints take the pose they wake up in as their middle position, so nothing snaps
            gameObject.SetActive(true);

            Vector3 flat = MathUtil.Flat(velocity);
            Vector3 way = flat.sqrMagnitude > 0.01f ? flat.normalized : -transform.forward;
            // head over heels in the direction of the shot
            Vector3 topple = Vector3.Cross(Vector3.up, way);
            float middle = hips.position.y;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody rb = bodies[i];
                float above = Mathf.Clamp(rb.worldCenterOfMass.y - middle, -0.6f, 0.8f);
                rb.linearVelocity = velocity * Random.Range(0.9f, 1.1f) + way * (above * 3.4f) + Random.insideUnitSphere * 0.7f;
                rb.angularVelocity = topple * Random.Range(2f, 5f) + Random.insideUnitSphere * 5f;
            }
        }

        void Update()
        {
            age += Time.deltaTime;
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (!sinking)
            {
                Vector3 p = hips.position;
                float ground = terrain != null ? terrain.SampleHeight(p) : 0f;
                if (!landed && age > 0.2f && p.y - ground < 0.45f && bodies[0].linearVelocity.y > -1.5f)
                {
                    landed = true;
                    Vfx.Spawn(VfxId.DustPoof, new Vector3(p.x, ground + 0.1f, p.z), Quaternion.identity, 0.9f);
                    Sfx.Play(SfxId.ImpactDirt, p, 0.9f, 0.65f);
                }
                // slipped through the ground (a crater was dug under him in the same moment): lift him back up
                if (p.y < ground - 0.8f)
                {
                    for (int i = 0; i < bodies.Length; i++)
                    {
                        bodies[i].position += Vector3.up * (ground - p.y + 0.4f);
                        bodies[i].linearVelocity = Vector3.zero;
                    }
                }
                if (age > lieTime)
                {
                    sinking = true;
                    for (int i = 0; i < bodies.Length; i++) bodies[i].isKinematic = true;
                }
            }
            else
            {
                float t = (age - lieTime) / SinkTime;
                transform.position += Vector3.down * (0.75f / SinkTime * Time.deltaTime);
                if (t >= 1f)
                {
                    gameObject.SetActive(false);
                    return;
                }
            }
            if (Time.time >= nextFogCheck)
            {
                nextFogCheck = Time.time + 0.15f;
                bool hide = FogOfWar.HiddenFromPlayer(hips.position) && age > 0.6f;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null && renderers[i].enabled == hide) renderers[i].enabled = !hide;
                }
            }
        }

        /// <summary>Bodies float.</summary>
        void FixedUpdate()
        {
            DestructibleTerrain terrain = DestructibleTerrain.I;
            if (sinking || terrain == null || HoleRules.mode != HoleMode.Water) return;
            float level = terrain.LiquidLevel;
            for (int i = 0; i < bodies.Length; i++)
            {
                Rigidbody rb = bodies[i];
                Vector3 p = rb.position;
                float under = level - p.y;
                if (under <= 0f || terrain.WaterDepth(p.x, p.z) <= 0.05f) continue;
                rb.AddForce(Vector3.up * Mathf.Min(under * 45f, 17f), ForceMode.Acceleration);
                rb.linearVelocity *= 0.95f;
            }
        }
    }
}
