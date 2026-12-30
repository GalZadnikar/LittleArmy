using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DawnOfPlay.LittleSoilders.Horde
{
    /// <summary>
    /// A demo, off until the HELI button (or key 5) is pressed. A police or an army helicopter flies over the streets and shoots at
    /// the horde from above. To shoot it has to hover low in one place, over the green ring on the ground, and that is the moment to
    /// get it: push the horde under it and they climb on each other, a tower of zombies that grows until it reaches the helicopter
    /// and pulls it out of the sky. A horde that is too small only builds half a tower.
    /// Nothing else needs this. To throw it out delete this file, the object "Helicopter (demo)" in both horde scenes, and the
    /// Helicopter method with its one call in HordeSceneKit.
    /// </summary>
    public class HordeHelicopter : MonoBehaviour
    {
        public HordeManager horde;
        public HordeHud hud;
        public bool on;

        [Header("Looks")]
        public Mesh body;
        public Mesh rotor;
        public Mesh tailRotor;
        public Material policeLook;
        public Material armyLook;
        public float size = 4.2f;

        [Header("Flight")]
        [Tooltip("It comes when the horde is this big. A smaller one could not reach it.")]
        public int comesFrom = 45;
        [Tooltip("Height of its skids while it hovers, in metres.")]
        public float low = 5.4f;
        [Tooltip("Height on its way.")]
        public float high = 11f;
        public float speed = 11f;
        [Tooltip("Seconds it stays in one place and shoots, before it looks for another one.")]
        public float hoverFor = 8f;
        [Tooltip("Seconds until the next one comes.")]
        public float nextAfter = 8f;

        [Header("Gun")]
        [Tooltip("Seconds between two shots, seconds of shooting, seconds of rest.")]
        public Vector3 burst = new Vector3(0.085f, 1.1f, 1.2f);
        [Tooltip("The bullets land this far around the light, in metres.")]
        public float spread = 1.7f;
        [Tooltip("Chance of a zombie to die when a bullet lands next to it.")]
        [Range(0f, 1f)] public float deadly = 0.22f;

        [Header("The tower of zombies")]
        [Tooltip("How fast it grows, m/s.")]
        public float grow = 2.4f;
        [Tooltip("Zombies it takes for every metre. That decides how big the horde has to be.")]
        public float perMetre = 5.5f;
        [Tooltip("How fast it tries to get away upwards once they climb, m/s.")]
        public float flees = 0.25f;
        [Tooltip("People in it. They join the horde.")]
        public int crew = 4;

        enum State { Away, Come, Hover, Caught, Crash, Wreck }

        State state;
        float time, wait = 1f, alt, fall, yaw, cool, shooting, tower, letGo = 99f, held, spin, wash, clank;
        float2 at, vel, spot, light_;
        bool army, grabbing, wild;
        int index = -1, jumps, turn, shots;
        uint salts = 900000;
        Vector2 lean;
        Transform craft, model, mainRotor, tail;
        HordeCamera eye;
        MeshRenderer[] parts;
        MaterialPropertyBlock burnt;
        Mesh circle, ring, beam, cube;
        Material glow, glowLine, ray, here, shade, red, blue;
        AudioSource sound;
        AudioClip chop;
        Unity.Mathematics.Random random = new Unity.Mathematics.Random(0x4b1du);

        void Start()
        {
            if (horde == null || body == null || horde.effects == null)
            {
                enabled = false;
                return;
            }
            horde.Planning += Plan;
            eye = horde.cameraTransform != null ? horde.cameraTransform.GetComponent<HordeCamera>() : null;
            if (hud != null) hud.AddSwitch("HELI", () => on, Toggle);

            craft = new GameObject("Craft").transform;
            craft.SetParent(transform, false);
            model = new GameObject("Model").transform;
            model.SetParent(craft, false);
            model.localRotation = Quaternion.Euler(0f, 270f, 0f); // its nose along +z
            model.localScale = Vector3.one * size;
            parts = new[] { Part("Body", body, Vector3.zero), Part("Rotor", rotor, new Vector3(0f, 0.57f, 0f)), Part("Tail Rotor", tailRotor, new Vector3(-0.92f, 0.47f, -0.05f)) };
            mainRotor = parts[1].transform;
            tail = parts[2].transform;
            burnt = new MaterialPropertyBlock();
            burnt.SetColor("_BaseColor", new Color(0.13f, 0.12f, 0.12f));
            craft.gameObject.SetActive(false);

            circle = HordeMeshes.Circle(28);
            ring = HordeMeshes.Ring(40);
            cube = HordeMeshes.Cube(0);
            beam = new Mesh { name = "Beam", vertices = new[] { new Vector3(-0.1f, 0f, 0f), new Vector3(0.1f, 0f, 0f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f) }, uv = new Vector2[4], triangles = new[] { 0, 2, 1, 0, 3, 2 } };
            glow = Mark(new Color(1f, 0.96f, 0.78f, 0.17f), 0f, 0f, 2998);
            glowLine = Mark(new Color(1f, 0.96f, 0.78f, 0.5f), 0.12f, 0f, 2998);
            ray = Mark(new Color(1f, 0.96f, 0.8f, 0.1f), 0f, 0f, 3050);
            here = Mark(new Color(0.45f, 1f, 0.4f, 0.95f), 0.26f, 0.9f, 2999);
            shade = Mark(new Color(0.02f, 0.02f, 0.05f, 0.45f), 0f, 0f, 2989);
            red = horde.Tint("Heli Red", new Color(1f, 0.2f, 0.15f), Color.white, Color.black, 1f);
            blue = horde.Tint("Heli Blue", new Color(0.25f, 0.5f, 1f), Color.white, Color.black, 1f);

            sound = gameObject.AddComponent<AudioSource>();
            sound.clip = chop = Chop();
            sound.loop = true;
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
            jumps = horde.Jumps;
        }

        void OnDestroy()
        {
            if (horde != null) horde.Planning -= Plan;
            foreach (Object o in new Object[] { circle, ring, beam, cube, glow, glowLine, ray, here, shade, red, blue, chop }) if (o != null) Destroy(o);
        }

        MeshRenderer Part(string partName, Mesh mesh, Vector3 place)
        {
            GameObject part = new GameObject(partName);
            part.transform.SetParent(model, false);
            part.transform.localPosition = place;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            return part.AddComponent<MeshRenderer>();
        }

        Material Mark(Color color, float width, float dash, int queue)
        {
            Material material = new Material(horde.effects.zoneMaterial) { name = "Heli Mark", renderQueue = queue };
            material.SetColor("_Color", color);
            material.SetFloat("_Width", width);
            material.SetFloat("_Dash", dash);
            material.SetFloat("_Speed", dash > 0f ? 0.4f : 0f);
            return material;
        }

        void Toggle()
        {
            on = !on;
            wait = 0.4f;
            if (!on) Vanish();
            else if (horde.signs != null) horde.signs.Shout(horde.Count >= comesFrom ? "HELICOPTER ON" : "HELICOPTER COMES AT " + comesFrom + " ZOMBIES", HordeSigns.Blue, 1.6f);
        }

        void Vanish()
        {
            if (state != State.Away && state != State.Wreck) for (int i = 0; i < 8; i++) horde.effects.AddPuff(HordePuff.Smoke, new Vector3(at.x, alt + 1f, at.y) + Around(1.6f), Vector3.up, 2.2f, 0.6f);
            Go(State.Away);
            craft.gameObject.SetActive(false);
        }

        void Go(State next)
        {
            state = next;
            time = 0f;
        }

        Vector3 Around(float far)
        {
            return new Vector3(random.NextFloat(-far, far), random.NextFloat(-far, far) * 0.5f, random.NextFloat(-far, far));
        }

        static float2 Dir(float angle)
        {
            return new float2(math.sin(angle), math.cos(angle));
        }

        static float Turn(float angle)
        {
            return angle - math.round(angle / (2f * math.PI)) * 2f * math.PI;
        }

        // ------------------------------------------------------------------ the tower

        /// <summary>Just before the horde moves: something to climb where there is nothing, as high as the tower is by now.</summary>
        void Plan()
        {
            index = -1;
            if (!grabbing && state != State.Caught && state != State.Crash && letGo > 2.5f) return;
            float over = math.saturate(held * 2f); // once they have it they swarm over the whole thing
            index = horde.AddHouse(new HouseShape
            {
                standing = 1, attack = (byte)(grabbing || state >= State.Caught ? 1 : 0), released = letGo, full = 0, centre = at,
                half = math.lerp(new float2(0.32f, 0.32f), new float2(0.7f, 1.3f), over), axis = new float2(math.cos(yaw), -math.sin(yaw)),
                wall = math.max(0.3f, alt + math.lerp(0.15f, 1.5f, over)), climbTo = tower * 1.25f + over * 1.5f, // the last ones up there have to get hold of it
                sink = state == State.Crash ? fall : 0f,
                reach = 7.5f, climbers = 0.93f, heap = math.min(tower, 3.3f), ramp = 0.8f + math.min(tower, 3.3f) * 0.5f, rush = 1.25f, climbRate = 1.7f,
            });
        }

        void StepTower(float dt)
        {
            HordeManager m = horde;
            if (state == State.Caught)
            {
                tower = alt + 0.15f; // now it holds, and comes down with the helicopter
                return;
            }
            float2 focus = new float2(m.LeaderPosition.x, m.LeaderPosition.z), way = new float2(m.LeaderVelocity.x, m.LeaderVelocity.z);
            float pack = m.PackRadius(m.Count), gap = math.min(math.distance(m.Middle, at), math.distance(focus, at)) - pack;
            bool leaves = math.lengthsq(way) > 4f && math.dot(math.normalize(way), math.normalizesafe(at - focus)) < 0f && math.distance(focus, at) > 1.5f;
            letGo = grabbing ? 0f : letGo + dt;
            grabbing = state == State.Hover && m.Count > 0 && gap < (grabbing ? 3f : 0.7f) && !(leaves && gap > -pack * 0.4f);
            float most = grabbing ? math.min(alt + 0.15f, math.max(1.4f, m.OnHouse(index) / perMetre)) : 0f;
            tower = Mathf.MoveTowards(tower, most, dt * (grabbing ? grow : 5f));
            if (grabbing && index >= 0 && tower > alt - 0.3f && m.PeakOn(index) > alt - 0.5f) Catch();
        }

        void Catch()
        {
            Go(State.Caught);
            held = 0f;
            horde.effects.AddPuff(HordePuff.Fire, new Vector3(at.x, alt + 0.5f, at.y), Vector3.zero, 1.6f, 0.12f);
            HordeSound.Play(SfxId.ImpactHard, craft.position, 1f, 0.7f);
            if (horde.signs != null) horde.signs.Shout("GOT IT!", HordeSigns.Green, 0.9f);
        }

        // ------------------------------------------------------------------ every frame, after the horde has moved

        void LateUpdate()
        {
            HordeManager m = horde;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.digit5Key.wasPressedThisFrame) Toggle();
            if (m.Jumps != jumps)
            {
                // a new round or another test area
                jumps = m.Jumps;
                Go(State.Away);
                craft.gameObject.SetActive(false);
                wait = 3f;
            }
            float dt = math.min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f) return;
            time += dt;
            if (state == State.Away)
            {
                grabbing = false;
                tower = 0f;
                letGo = 99f;
                wait -= dt;
                if (on && wait <= 0f && m.Count >= comesFrom && (m.stage == null || m.stage.Playing)) Enter();
            }
            else if (state == State.Wreck) StepWreck();
            else
            {
                if (state == State.Come) Come(dt);
                else if (state == State.Hover) Hover(dt);
                else if (state == State.Caught) Caught(dt);
                if (state == State.Crash) Fall(dt);
                if (state != State.Crash && state != State.Wreck) StepTower(dt);
            }
            Look();
            Pose(dt);
            Draw();
            Hear(dt);
        }

        /// <summary>The camera keeps it in the picture while it hovers, and looks flatter at the tower.</summary>
        void Look()
        {
            if (eye == null || (state != State.Hover && state != State.Caught && state != State.Crash)) return;
            float near = grabbing || state != State.Hover ? 1f : 0.55f;
            if (eye.wantNear >= near) return;
            eye.Show(new Vector3(at.x, 0f, at.y), alt + 3f);
            eye.wantNear = near;
            if (near >= 1f) eye.wantDrama = math.max(eye.wantDrama, 0.6f);
        }

        void Enter()
        {
            HordeManager m = horde;
            army = turn++ % 2 == 1;
            at = m.Middle + Dir(random.NextFloat(-1.2f, 1.2f)) * 46f;
            vel = float2.zero;
            alt = high + 4f;
            yaw = math.atan2(m.Middle.x - at.x, m.Middle.y - at.y);
            light_ = at;
            held = fall = spin = 0f;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].sharedMaterial = army ? armyLook : policeLook;
                parts[i].SetPropertyBlock(null);
                parts[i].enabled = true;
            }
            craft.gameObject.SetActive(true);
            if (m.signs != null) m.signs.Shout(army ? "ARMY HELICOPTER!" : "POLICE HELICOPTER!", army ? HordeSigns.Sand : HordeSigns.Blue, 1.4f);
            HordeSound.Play(SfxId.Alert, m.Centroid, 0.8f, 1.2f);
            Go(FindSpot() ? State.Come : State.Away);
        }

        /// <summary>
        /// A free place close to the horde that they can walk to in a straight line. Rather not in front of them, there it would
        /// hang between the camera and the horde.
        /// </summary>
        bool FindSpot()
        {
            HordeManager m = horde;
            float pack = m.PackRadius(m.Count), best = float.MaxValue;
            float2 before = spot;
            for (int i = 0; i < 40; i++)
            {
                float a = (i % 20) * (math.PI / 10f);
                float2 dir = Dir(a), p = m.Middle + dir * (pack + (i < 20 ? 6f : 9f));
                if (math.distance(m.InWorld(p, 4f), p) > 0.1f || m.DistanceAt(p) < 1.5f || (m.buildings != null && m.buildings.StandsAt(p, 3.4f)) || !m.Sees(p, m.Middle, 0.3f)) continue;
                // left or right of them there is the most room on the screen
                float bad = math.distance(p, at) * 0.4f + (1f - math.abs(dir.x)) * 9f + (dir.y < -0.2f ? 15f : 0f) + (math.distance(p, before) < 5f ? 10f : 0f) + random.NextFloat(0f, 6f) + (i < 20 ? 0f : 3f);
                if (bad >= best) continue;
                best = bad;
                spot = p;
            }
            return best < float.MaxValue;
        }

        /// <summary>The highest roof close to this place.</summary>
        float Roofs(float2 p)
        {
            float top = 0f;
            if (horde.buildings != null) foreach (HordeBuildings.Site s in horde.buildings.Sites) if (s.Standing && s.Outside(p) < 5f) top = math.max(top, s.b.Top);
            return top;
        }

        void Come(float dt)
        {
            HordeManager m = horde;
            float away = math.distance(spot, at), gap = math.distance(spot, m.Middle) - m.PackRadius(m.Count);
            if (time > 1f && (gap > 14f || (gap < 2f && away > 4f)) && m.Count > 0)
            {
                time = 0f; // the horde has moved on
                FindSpot();
            }
            float2 want = math.normalizesafe(spot - at) * math.min(speed, away * 1.5f);
            Fly(want, math.max(away > 7f ? high : low, away > 4f ? Roofs(at) + 2.5f : 0f), dt);
            Aim(dt, false);
            if (away > 0.6f || alt > low + 0.5f) return;
            Go(State.Hover);
            shooting = burst.y;
        }

        void Hover(float dt)
        {
            float2 sway = new float2(math.sin(time * 1.3f), math.cos(time * 1.1f)) * 0.22f;
            Fly((spot + sway - at) * 2f, low + (grabbing ? flees * math.min(time, 12f) : 0f) + math.sin(time * 2.1f) * 0.08f, dt);
            if (grabbing && tower < 1.5f) time = 0f; // from here on it counts how long they climb
            Aim(dt, true);
            if (time < hoverFor && horde.Count > 0) return;
            FindSpot();
            Go(State.Come);
        }

        void Fly(float2 want, float height, float dt)
        {
            float2 before = vel;
            vel += math.clamp(want - vel, -13f * dt, 13f * dt);
            at += vel * dt;
            alt += math.clamp((height - alt) * 2.2f, -4.5f, 5f) * dt;
            float2 pull = (vel - before) / dt;
            lean = Vector2.Lerp(lean, new Vector2(pull.x + vel.x * 0.35f, pull.y + vel.y * 0.35f), 1f - Mathf.Exp(-5f * dt));
            float2 look = state == State.Come && math.distance(spot, at) > 12f ? vel : light_ - at;
            if (math.lengthsq(look) > 0.5f) yaw += Turn(math.atan2(look.x, look.y) - yaw) * (1f - math.exp(-3.5f * dt));
        }

        /// <summary>The light glides over the nearer side of the horde, and the bullets rain down where it is.</summary>
        void Aim(float dt, bool shoots)
        {
            HordeManager m = horde;
            float2 to = at - m.Middle;
            float far = math.length(to), pack = m.PackRadius(m.Count);
            float2 want = m.Middle + math.normalizesafe(to) * math.min(far, pack * 0.6f) + new float2(math.sin(Time.time * 0.9f), math.cos(Time.time * 1.27f)) * (0.5f + pack * 0.25f);
            light_ += (want - light_) * (1f - math.exp(-2.4f * dt));
            shooting -= dt;
            if (!shoots || m.Count <= 0) return;
            if (shooting < -burst.z) shooting = burst.y;
            if (shooting > 0f && math.distance(light_, m.Middle) < pack + 3f) Fire(dt);
        }

        void Fire(float dt)
        {
            HordeManager m = horde;
            cool -= dt;
            if (cool > 0f) return;
            cool = math.max(cool + (army ? burst.x : burst.x * 1.35f), 0f);
            float2 hit = light_ + random.NextFloat2Direction() * (math.sqrt(random.NextFloat()) * (wild ? spread * 3f : spread));
            Vector3 muzzle = craft.TransformPoint(new Vector3(0f, 0.35f, size * 0.5f));
            m.QueueHit(new HitShape { a = hit, b = hit, radius = 0.5f, killShare = deadly, power = 4f, push = math.normalizesafe(hit - at), top = 30f, salt = ++salts }, -1);
            m.effects.AddTracer(muzzle, new Vector3(hit.x, 0.3f, hit.y));
            m.effects.AddPuff(HordePuff.Fire, muzzle, Vector3.zero, 0.45f, 0.06f);
            m.effects.AddPuff(HordePuff.Dust, new Vector3(hit.x, 0.2f, hit.y), Vector3.up * 1.5f, 0.45f, 0.3f);
            if (shots++ % 2 == 0) HordeSound.Play(SfxId.ShotRifle, craft.position, 0.5f, army ? 0.85f : 1.05f);
        }

        /// <summary>They hang on it: it swings, comes down bit by bit, shoots in all directions.</summary>
        void Caught(float dt)
        {
            held += dt;
            letGo = 0f;
            at += (spot - at) * (1f - math.exp(-2f * dt));
            alt = math.max(1.2f, alt - (0.5f + held * 0.9f) * dt);
            yaw += math.sin(time * 5f) * 2.2f * dt;
            lean = new Vector2(math.sin(time * 9f) * 17f, math.cos(time * 7.3f) * 12f);
            wild = true;
            Fire(dt);
            wild = false;
            clank -= dt;
            if (clank <= 0f)
            {
                clank = random.NextFloat(0.12f, 0.3f);
                HordeSound.Play(SfxId.ImpactHard, craft.position, 0.5f, random.NextFloat(0.8f, 1.3f));
                horde.effects.AddPuff(HordePuff.Smoke, craft.position + Vector3.up * 1.6f + Around(0.8f), Vector3.up * 2.5f, 1.5f, 0.7f);
            }
            if (time < 1.7f) return;
            Go(State.Crash);
            fall = 0f;
            spin = random.NextBool() ? 6f : -6f;
            horde.effects.AddPuff(HordePuff.Fire, craft.position + Vector3.up, Vector3.zero, 2.2f, 0.12f);
            HordeSound.Play(SfxId.ExplosionSmall, craft.position, 0.9f);
        }

        void Fall(float dt)
        {
            HordeManager m = horde;
            letGo = 0f;
            fall += 13f * dt;
            alt -= fall * dt;
            tower = math.min(tower, math.max(alt, 0f));
            yaw += spin * dt;
            lean = Vector2.Lerp(lean, new Vector2(24f, 14f), 1f - Mathf.Exp(-6f * dt));
            m.effects.AddPuff(HordePuff.Smoke, craft.position + Vector3.up + Around(0.7f), Vector3.up * 1.5f, 1.4f, 0.8f);
            if (alt > 0.1f) return;
            alt = 0.1f;
            Go(State.Wreck);
            grabbing = false;
            letGo = 99f;
            held = tower = 0f;
            // nobody is thrown over, like with the cars. Whoever is right under it is out of luck
            m.QueueHit(new HitShape { a = at, b = at, radius = 2.1f, killShare = 0.15f, power = 9f, top = 6f, salt = ++salts }, -1);
            m.effects.Explode(at, 3.6f);
            m.effects.Explode(at + random.NextFloat2Direction() * 1.8f, 1.8f);
            if (eye != null) eye.Kick(Vector3.down, 0.7f);
            if (crew > 0 && m.Count > 0)
            {
                m.Rise(at, new float2(1.7f, 1.7f), crew, (byte)(army ? 2 : 1));
                if (m.signs != null) m.signs.Pop(new Vector3(at.x, 3f, at.y), "+" + crew, HordeSigns.Green, 1.3f);
            }
            m.Cheer(1.3f);
            if (m.signs != null) m.signs.Shout("CHOPPER DOWN!", HordeSigns.Orange, 1.3f);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].SetPropertyBlock(burnt);
                parts[i].enabled = i == 0;
            }
        }

        void StepWreck()
        {
            if (time < 4f && random.NextFloat() < Time.deltaTime * 9f)
            {
                horde.effects.AddPuff(HordePuff.Smoke, craft.position + Vector3.up * 1.2f + Around(0.8f), new Vector3(0.5f, 3f, 0f), 1.5f, 1.1f);
                horde.effects.AddPuff(HordePuff.Flame, craft.position + Vector3.up * 0.8f + Around(1f), Vector3.up * 1.5f, 0.8f, 0.35f);
            }
            if (time < 5f) return;
            Go(State.Away);
            craft.gameObject.SetActive(false);
            wait = nextAfter;
        }

        // ------------------------------------------------------------------ looks and sound

        void Pose(float dt)
        {
            if (state == State.Away) return;
            bool wreck = state == State.Wreck;
            craft.position = new Vector3(at.x, alt, at.y);
            Quaternion tip = wreck ? Quaternion.identity : Quaternion.Euler(Mathf.Clamp(lean.y * 1.1f, -26f, 26f), 0f, Mathf.Clamp(-lean.x * 1.1f, -26f, 26f)); // leans the way it is pulled
            craft.rotation = tip * Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f) * (wreck ? Quaternion.Euler(6f, 0f, 18f) : Quaternion.identity);
            craft.localScale = Vector3.one * (wreck ? 1f - Mathf.Clamp01((time - 4.4f) / 0.6f) : 1f);
            float turnSpeed = state == State.Caught ? 900f : 1500f;
            mainRotor.localRotation = Quaternion.Euler(0f, Mathf.Repeat(Time.time * turnSpeed, 360f), 0f);
            tail.localRotation = Quaternion.Euler(0f, 0f, Mathf.Repeat(Time.time * turnSpeed * 1.7f, 360f));
            if (wreck || alt > 9f) return;
            // the wind of the rotor on the ground
            wash += dt * 14f;
            while (wash > 1f)
            {
                wash -= 1f;
                float2 d = random.NextFloat2Direction();
                horde.effects.AddPuff(HordePuff.Dust, new Vector3(at.x + d.x * 2.4f, 0.2f, at.y + d.y * 2.4f), new Vector3(d.x * 6f, 0.5f, d.y * 6f), 0.6f, 0.45f);
            }
        }

        void Draw()
        {
            if (state == State.Away || state == State.Wreck) return;
            Vector3 lamp = craft.TransformPoint(new Vector3(0f, 0.1f, size * 0.42f)), ground = new Vector3(light_.x, 0.05f, light_.y);
            Flat(circle, shade, at, 0.02f, 1.9f, Mathf.Clamp01(1.4f - alt * 0.06f));
            if (state != State.Crash)
            {
                Flat(circle, glow, light_, 0.05f, spread + 0.4f, 1f);
                Flat(ring, glowLine, light_, 0.055f, spread + 0.4f, 1f);
                if (eye != null)
                {
                    // a flat piece of light from the lamp to the ground that always shows its broad side
                    Vector3 long_ = ground - lamp, wide = Vector3.Cross(long_, eye.transform.forward).normalized * (spread + 0.4f);
                    Matrix4x4 m4 = new Matrix4x4(wide, Vector3.up, long_, new Vector4(lamp.x, lamp.y, lamp.z, 1f));
                    Graphics.RenderMesh(horde.Params(ray, false), beam, 0, m4);
                }
            }
            if (state == State.Hover && horde.Count >= comesFrom * 0.8f) Flat(ring, here, at, 0.06f, 2.3f + 0.15f * Mathf.Sin(Time.time * 6f), grabbing ? 0.4f : 1f);
            if (army) return;
            bool flip = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            for (int i = -1; i <= 1; i += 2) Graphics.RenderMesh(horde.Params((i < 0) == flip ? red : blue, false), cube, 0, craft.localToWorldMatrix * Matrix4x4.TRS(new Vector3(i * size * 0.2f, size * 0.06f, 0f), Quaternion.identity, Vector3.one * 0.32f));
        }

        void Flat(Mesh mesh, Material material, float2 p, float y, float radius, float strength)
        {
            Graphics.RenderMesh(horde.Params(material, false), mesh, 0, Matrix4x4.TRS(new Vector3(p.x, y, p.y), Quaternion.identity, new Vector3(radius, Mathf.Max(strength, 0.001f), radius)));
        }

        void Hear(float dt)
        {
            bool flies = state != State.Away && state != State.Wreck;
            float far = math.distance(at, horde.Middle), want = flies ? 0.4f * math.saturate(1f - far / 60f) : 0f;
            sound.volume = Mathf.MoveTowards(sound.volume, want, dt * 0.8f);
            sound.pitch = state == State.Caught || state == State.Crash ? 0.75f : 1f;
            if (sound.volume > 0.005f && !sound.isPlaying) sound.Play();
            else if (sound.volume <= 0.005f && sound.isPlaying && !flies) sound.Stop();
        }

        /// <summary>One second of rotor, made in code: eleven soft thumps with a rush of air.</summary>
        static AudioClip Chop()
        {
            const int Rate = 22050;
            float[] wave = new float[Rate];
            System.Random r = new System.Random(3);
            float air = 0f;
            for (int i = 0; i < Rate; i++)
            {
                float t = i / (float)Rate, beat = Mathf.Repeat(t * 11f, 1f), thump = Mathf.Exp(-beat * 6f);
                air += ((float)r.NextDouble() * 2f - 1f - air) * 0.16f;
                float edge = Mathf.Min(1f, Mathf.Min(i, Rate - i) / 200f); // no click where it starts over
                wave[i] = Mathf.Clamp((air * (0.3f + 1.5f * thump) + 0.4f * thump * Mathf.Sin(t * 2f * Mathf.PI * 66f)) * edge, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create("Rotor", Rate, 1, Rate, false);
            clip.SetData(wave, 0);
            return clip;
        }
    }
}
