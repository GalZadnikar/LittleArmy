using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Seventh-round content, after the first test on a phone: the soldier material (team glow, see-through in grass),
    /// a picture of every gun for the HUD, the two gun cards, the kill line and the list of who killed whom,
    /// the new flag, and the bigger capture-the-flag map with high ground.
    /// </summary>
    public static partial class LSBuilder
    {
        // ------------------------------------------------------------------ textures + materials

        static void BuildPolishTextures()
        {
            // under a fighter's feet: a filled disc with a thick rim. Bolder than RingSoft, so the team reads at a glance
            MakeTexture(TexDir + "/RingTeam.png", 256, (u, v) =>
            {
                float r = Mathf.Sqrt(u * u + v * v);
                float ring = Mathf.Min(AA(0.97f - r, 256), AA(r - 0.78f, 256));
                float fill = AA(0.78f - r, 256) * Mathf.Lerp(0.2f, 0.42f, Mathf.Clamp01(r / 0.78f));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(ring, fill)));
            }, false, Vector4.zero);
            // the beam of light over a flag: bright at the foot, gone at the top, soft at the sides
            MakeTexture(TexDir + "/Beam.png", 128, (u, v) =>
            {
                float across = Mathf.Clamp01(1f - Mathf.Abs(u));
                float up = Mathf.Clamp01(1f - (v + 1f) * 0.5f);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(across * across * (3f - 2f * across) * Mathf.Pow(up, 1.6f)));
            }, false, Vector4.zero);
            // HUD: the sign for "never runs dry", two rings side by side
            MakeTexture(UiDir + "/Infinity.png", 128, (u, v) =>
            {
                // the texture is square, the sign is drawn twice as wide as high
                float y = v * 2f;
                float a = Mathf.Sqrt((u + 0.46f) * (u + 0.46f) + y * y), b = Mathf.Sqrt((u - 0.46f) * (u - 0.46f) + y * y);
                float left = Mathf.Min(AA(0.5f - a, 128), AA(a - 0.27f, 128));
                float right = Mathf.Min(AA(0.5f - b, 128), AA(b - 0.27f, 128));
                return new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Max(left, right)));
            }, true, Vector4.zero);
        }

        static void BuildPolishMaterials()
        {
            // what a soldier wears: the pack's own picture, our own shader
            Material pack = Load<Material>(Toony + "/model/materials/TT_Soldiers_material_A.mat");
            foreach (string kind in new[] { "Soldier", "SoldierGhost" })
            {
                var m = new Material(Shader.Find("LittleSoilders/" + kind));
                m.name = kind == "Soldier" ? "M_Soldier" : "M_Soldier_Ghost";
                if (pack != null)
                {
                    m.SetTexture("_BaseMap", pack.GetTexture("_BaseMap"));
                    m.SetColor("_BaseColor", pack.HasProperty("_BaseColor") ? pack.GetColor("_BaseColor") : Color.white);
                }
                CreateOrReplace(m, MatDir + "/" + m.name + ".mat");
            }
            // the rings under the feet: bolder (SoldierVisual gives every soldier his color at run time)
            OverlayMat("M_Ring_Player", Hex("45B6FF", 0.95f), Tex("RingTeam"), false, false);
            OverlayMat("M_Ring_Enemy", Hex("FF4B3E", 0.95f), Tex("RingTeam"), false, false);
            // the beam over a flag. Alpha blended: a glowing (additive) beam vanishes on the light ground
            OverlayMat("M_Beam_Blue", new Color(0.5f, 1.7f, 4f, 0.5f), Tex("Beam"), false, false);
            OverlayMat("M_Beam_Red", new Color(4f, 0.7f, 0.5f, 0.5f), Tex("Beam"), false, false);
            Lit("M_Flag_Trim", Hex("FFD24A"), 0.35f, true);
        }

        // ------------------------------------------------------------------ pictures of the guns

        /// <summary>
        /// Render every gun's pickup model from the side into a small picture with a dark outline and give it to the weapon
        /// (WeaponDefinition.icon). The gun cards on the HUD show these.
        /// </summary>
        [MenuItem("LittleSoilders/Build Weapon Icons", priority = 62)]
        public static void BuildWeaponIcons()
        {
            const int W = 512, H = 256, Layer = 31;
            var stage = new GameObject("IconStage");
            stage.hideFlags = HideFlags.HideAndDontSave;
            stage.transform.position = new Vector3(0f, -400f, 0f);
            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(stage.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << Layer;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 30f;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            var lightGo = new GameObject("Light");
            lightGo.transform.SetParent(stage.transform, false);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;

            // only our own light for the pictures
            List<Light> others = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l != light && l.enabled).ToList();
            foreach (Light l in others) l.enabled = false;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var shot = new Texture2D(W, H, TextureFormat.RGBA32, false);
            RenderTexture before = RenderTexture.active;
            try
            {
                foreach (string guid in AssetDatabase.FindAssets("t:WeaponDefinition", new[] { WeaponDir }))
                {
                    WeaponDefinition w = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if (w == null || w.pickupModel == null) continue;
                    var inst = (GameObject)Object.Instantiate(w.pickupModel, stage.transform);
                    inst.hideFlags = HideFlags.HideAndDontSave;
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    SetLayerRecursive(inst, Layer);
                    Renderer[] renderers = inst.GetComponentsInChildren<Renderer>();
                    if (renderers.Length == 0)
                    {
                        Object.DestroyImmediate(inst);
                        continue;
                    }
                    // the gun lies along X. Look at it along its thin axis, so the picture shows its side, and tip the barrel up a little
                    Bounds b = renderers[0].bounds;
                    foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
                    bool fromAbove = b.size.y <= b.size.z;
                    inst.transform.rotation = fromAbove ? Quaternion.Euler(0f, -13f, 0f) : Quaternion.Euler(0f, 0f, 13f);
                    b = renderers[0].bounds;
                    foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
                    Vector3 view = fromAbove ? Vector3.down : Vector3.forward, up = fromAbove ? Vector3.forward : Vector3.up;
                    float tall = fromAbove ? b.extents.z : b.extents.y;
                    cam.transform.SetPositionAndRotation(b.center - view * 6f, Quaternion.LookRotation(view, up));
                    cam.aspect = W / (float)H;
                    cam.orthographicSize = Mathf.Max(tall, b.extents.x / cam.aspect) * 1.14f;
                    lightGo.transform.rotation = Quaternion.LookRotation((view + up * -0.7f + Vector3.right * 0.35f).normalized, up);
                    cam.targetTexture = rt;
                    // the very first render of a fresh camera can come out empty: take the picture again until something is on it
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        cam.Render();
                        RenderTexture.active = rt;
                        shot.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                        shot.Apply();
                        bool drawn = false;
                        Color32[] px = shot.GetPixels32();
                        for (int p = 0; p < px.Length; p += 7)
                        {
                            if (px[p].a > 20)
                            {
                                drawn = true;
                                break;
                            }
                        }
                        if (drawn) break;
                    }
                    cam.targetTexture = null;
                    Object.DestroyImmediate(inst);

                    string path = UiDir + "/Icon_" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(w)) + ".png";
                    File.WriteAllBytes(path, IconWithOutline(shot.GetPixels32(), W, H).EncodeToPNG());
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                    imp.textureType = TextureImporterType.Sprite;
                    imp.spriteImportMode = SpriteImportMode.Single;
                    imp.alphaIsTransparency = true;
                    imp.mipmapEnabled = false;
                    imp.wrapMode = TextureWrapMode.Clamp;
                    imp.textureCompression = TextureImporterCompression.Uncompressed;
                    imp.spritePixelsPerUnit = 100f;
                    imp.SaveAndReimport();
                    w.icon = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    EditorUtility.SetDirty(w);
                }
            }
            finally
            {
                RenderTexture.active = before;
                foreach (Light l in others) if (l != null) l.enabled = true;
                cam.targetTexture = null;
                Object.DestroyImmediate(shot);
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(stage);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Half the size, with a dark line around the shape: the picture has to read on a dark card and on a lit one.</summary>
        static Texture2D IconWithOutline(Color32[] src, int w, int h)
        {
            int ow = w / 2, oh = h / 2;
            var color = new Color[ow * oh];
            var alpha = new float[ow * oh];
            for (int y = 0; y < oh; y++)
            {
                for (int x = 0; x < ow; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 c = src[(y * 2 + k / 2) * w + x * 2 + k % 2];
                        float ca = c.a / 255f;
                        r += c.r / 255f * ca;
                        g += c.g / 255f * ca;
                        b += c.b / 255f * ca;
                        a += ca;
                    }
                    int i = y * ow + x;
                    alpha[i] = a * 0.25f;
                    // a little brighter than rendered: these are small
                    color[i] = a > 0.001f ? new Color(Mathf.Clamp01(r / a * 1.12f), Mathf.Clamp01(g / a * 1.12f), Mathf.Clamp01(b / a * 1.12f), 1f) : Color.clear;
                }
            }
            const int Radius = 3;
            var line = new Color(0.05f, 0.06f, 0.09f, 1f);
            var result = new Color[ow * oh];
            for (int y = 0; y < oh; y++)
            {
                for (int x = 0; x < ow; x++)
                {
                    int i = y * ow + x;
                    float near = 0f;
                    for (int dy = -Radius; dy <= Radius && near < 0.999f; dy++)
                    {
                        int yy = y + dy;
                        if (yy < 0 || yy >= oh) continue;
                        for (int dx = -Radius; dx <= Radius; dx++)
                        {
                            int xx = x + dx;
                            if (xx < 0 || xx >= ow) continue;
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            if (d > Radius + 0.5f) continue;
                            near = Mathf.Max(near, alpha[yy * ow + xx] * Mathf.Clamp01(Radius + 0.5f - d));
                        }
                    }
                    float a = alpha[i];
                    Color c = Color.Lerp(line, color[i], a);
                    c.a = Mathf.Max(a, near);
                    result[i] = c;
                }
            }
            var tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
            tex.SetPixels(result);
            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ the flag

        /// <summary>
        /// A flag that reads from across the map: a tall pole with a gold top, cloth cut into strips that a wave runs through,
        /// a beam of light in the team color, a ring for the ground and a number for the seconds until it goes home.
        /// </summary>
        static void BuildFlag(string name, int team, Material clothMat, Material ringMat, Material beamMat, Color color)
        {
            var root = new GameObject(name);
            GameObject visual = Child("Visual", root.transform, Vector3.zero);
            // the foot stays where it is when somebody takes the flag: it is not part of what is carried
            GameObject foot = Child("Foot", root.transform, Vector3.zero);
            Shape("Base", "Cylinder", foot.transform, new Vector3(0f, 0.07f, 0f), Vector3.zero, new Vector3(0.85f, 0.07f, 0.85f), Mat("M_Metal_Dark"));
            Shape("BaseTrim", "Cylinder", foot.transform, new Vector3(0f, 0.16f, 0f), Vector3.zero, new Vector3(0.56f, 0.04f, 0.56f), Mat("M_Flag_Trim"));
            Shape("Socket", "Cylinder", foot.transform, new Vector3(0f, 0.26f, 0f), Vector3.zero, new Vector3(0.24f, 0.08f, 0.24f), Mat("M_Metal_Dark"));
            Shape("Pole", "Cylinder", visual.transform, new Vector3(0f, 1.6f, 0f), Vector3.zero, new Vector3(0.1f, 1.6f, 0.1f), Mat("M_Pole"));
            Shape("Knob", "Sphere", visual.transform, new Vector3(0f, 3.26f, 0f), Vector3.zero, Vector3.one * 0.26f, Mat("M_Flag_Trim"));
            // the cloth: strips side by side, each a little shorter toward the free end, so it ends in a point like a pennant
            GameObject pivot = Child("ClothPivot", visual.transform, new Vector3(0.05f, 2.62f, 0f));
            const int Strips = 6;
            const float StripWidth = 0.25f;
            var strips = new Transform[Strips];
            for (int i = 0; i < Strips; i++)
            {
                float tall = Mathf.Lerp(1.05f, 0.62f, i / (float)(Strips - 1));
                strips[i] = Shape("Strip" + i, "Cube", pivot.transform, new Vector3(StripWidth * (i + 0.5f), 0f, 0f), Vector3.zero, new Vector3(StripWidth + 0.02f, tall, 0.07f), clothMat, false).transform;
            }
            // a pale band across the cloth, so the two flags differ in more than color when they move fast
            Shape("Band", "Cube", strips[1], new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(0.4f, 1.02f, 1.3f), Mat("M_Pole"), false);

            GameObject beam = Shape("Beam", "Quad", root.transform, new Vector3(0f, 5.2f, 0f), Vector3.zero, new Vector3(2.6f, 10.4f, 1f), beamMat, false);
            GameObject ring = Shape("GroundRing", "Quad", root.transform, new Vector3(0f, 0.12f, 0f), new Vector3(90f, 0f, 0f), Vector3.one * 3.4f, ringMat, false);
            ring.SetActive(false);

            var timerGo = new GameObject("Timer");
            timerGo.transform.SetParent(root.transform, false);
            timerGo.transform.localPosition = new Vector3(0f, 4.1f, 0f);
            var timer = timerGo.AddComponent<TextMeshPro>();
            TMP_FontAsset font = GameFont();
            if (font != null) timer.font = font;
            Material outline = GameFontOutline();
            if (outline != null) timer.fontSharedMaterial = outline;
            timer.text = "12";
            timer.fontSize = 9f;
            timer.color = Color.white;
            timer.alignment = TextAlignmentOptions.Center;
            timer.textWrappingMode = TextWrappingModes.NoWrap;
            timer.rectTransform.sizeDelta = new Vector2(4f, 2f);
            timerGo.SetActive(false);

            var flag = root.AddComponent<Flag>();
            flag.team = team;
            flag.visual = visual.transform;
            flag.foot = foot.transform;
            flag.cloth = pivot.transform;
            flag.strips = strips;
            flag.groundRing = ring;
            flag.beam = beam.transform;
            flag.timer = timer;
            flag.color = color;
            SavePrefab(root, name);
        }

        // ------------------------------------------------------------------ HUD: kills

        /// <summary>Who killed whom: a few lines under the health bar, newest on top.</summary>
        static void BuildKillFeed(Transform panel, Hud hud)
        {
            const int Lines = 4;
            hud.feedLines = new TMP_Text[Lines];
            for (int i = 0; i < Lines; i++)
            {
                TextMeshProUGUI line = Txt("Feed" + i, panel, "", 22f, Color.white, TextAlignmentOptions.TopLeft);
                Put(line.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(4f, -96f - i * 30f), new Vector2(560f, 30f));
                line.richText = true;
                hud.feedLines[i] = line;
            }
        }

        /// <summary>The line for your own kills, under the big messages: ELIMINATED and who, DOUBLE KILL...</summary>
        static void BuildKillLine(Transform root, Hud hud)
        {
            RectTransform rect = UiRect("KillLine", root);
            // same spot as the toast (the two never show together), clear of the player's own name and health bar
            Put(rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -196f), new Vector2(900f, 88f));
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            group.alpha = 0f;
            TextMeshProUGUI title = Txt("Title", rect, "ELIMINATED", 54f, Hex("FFD24A"), TextAlignmentOptions.Center);
            Put(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(900f, 60f));
            TextMeshProUGUI who = Txt("Name", rect, "", 30f, Color.white, TextAlignmentOptions.Center);
            Put(who.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(900f, 36f));
            hud.killGroup = group;
            hud.killTitle = title;
            hud.killName = who;
        }

        // ------------------------------------------------------------------ HUD: the two guns

        /// <summary>
        /// Two cards at the bottom of the screen, between the sticks: your own gun on the left, the gun you found on the right.
        /// Picture, name, loaded bars, attacks left. The one in the hands is lit; a tap on the other one takes it.
        /// </summary>
        static void BuildGunCards(Transform root, Hud hud)
        {
            Sprite rounded = UiSprite("Rounded");
            // 26 Dec: at the bottom middle of the screen no thumb reached them. Now two small buttons one above the other at the
            // right edge, half way up, just over the fire stick: the right thumb gets there. (The bomb button moved left to make room.)
            const float CardW = 196f, CardH = 104f;
            const int Pips = 6;
            hud.slots = new WeaponSlotUi[2];
            for (int i = 0; i < 2; i++)
            {
                var s = new WeaponSlotUi();
                RectTransform card = UiRect(i == 0 ? "GunCard Own" : "GunCard Found", root);
                Put(card, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-30f, i == 0 ? 42f : -70f), new Vector2(CardW, CardH));
                s.root = card;
                s.group = card.gameObject.AddComponent<CanvasGroup>();

                Image frame = Img("Frame", card, rounded, Hex("FFD24A"), false, true);
                Stretch(frame.rectTransform, -5f);
                s.frame = frame;
                Image back = Img("Back", card, rounded, new Color(0.07f, 0.08f, 0.11f, 0.8f), true, true);
                Stretch(back.rectTransform);
                s.back = back;

                Image tier = Img("Tier", card, rounded, Color.white, false, true);
                Put(tier.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -9f), new Vector2(34f, 7f));
                s.tier = tier;
                TextMeshProUGUI title = Txt("Title", card, "PISTOL", 16f, Color.white, TextAlignmentOptions.Left);
                Put(title.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(50f, -1f), new Vector2(96f, 22f));
                title.enableAutoSizing = true;
                title.fontSizeMin = 11f;
                title.fontSizeMax = 16f;
                s.title = title;

                Image icon = Img("Icon", card, null, Color.white);
                Put(icon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, -3f), new Vector2(122f, 61f));
                icon.preserveAspect = true;
                icon.enabled = false;
                s.icon = icon;

                TextMeshProUGUI count = Txt("Count", card, "", 31f, Color.white, TextAlignmentOptions.Right);
                Put(count.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, -3f), new Vector2(62f, 40f));
                s.count = count;
                Image infinity = Img("Infinity", card, UiSprite("Infinity"), new Color(1f, 1f, 1f, 0.9f));
                Put(infinity.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-12f, -3f), new Vector2(42f, 42f));
                s.infinity = infinity.gameObject;

                s.pips = new GameObject[Pips];
                s.pipFills = new RectTransform[Pips];
                s.pipImages = new Image[Pips];
                for (int p = 0; p < Pips; p++)
                {
                    Image pipBack = Img("Pip" + p, card, rounded, new Color(0f, 0f, 0f, 0.55f), false, true);
                    Put(pipBack.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(10f + p * 29f, 8f), new Vector2(26f, 11f));
                    Image pipFill = Img("Fill", pipBack.transform, rounded, new Color(1f, 0.62f, 0.15f, 1f), false, true);
                    Stretch(pipFill.rectTransform, 2f);
                    s.pips[p] = pipBack.gameObject;
                    s.pipFills[p] = pipFill.rectTransform;
                    s.pipImages[p] = pipFill;
                }

                TextMeshProUGUI hint = Txt("Swap", card, "TAP", 14f, Hex("FFD24A"), TextAlignmentOptions.Right);
                Put(hint.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-9f, -2f), new Vector2(46f, 20f));
                s.swapHint = hint.gameObject;
                hint.gameObject.SetActive(false);

                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = back;
                button.transition = Selectable.Transition.None;
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(button.onClick, new UnityEngine.Events.UnityAction<int>(hud.TapSlot), i);
                hud.slots[i] = s;
            }
        }

        // ------------------------------------------------------------------ capture the flag: the map

        /// <summary>The capture-the-flag arena is bigger than the standard one: 68 by 42 meters to play on.</summary>
        const float CtfWidth = 86f, CtfDepth = 60f, CtfBaseX = 28.5f;

        /// <summary>Rectangular high ground with cliff sides: play on top, get up by ladder or lift.</summary>
        static TerrainStamp Plateau(string name, float x, float z, float sizeX, float sizeZ, float height)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.box = true;
            s.a = new Vector2(x - sizeX * 0.5f, z);
            s.b = new Vector2(x + sizeX * 0.5f, z);
            s.radius = sizeZ * 0.5f;
            s.height = height;
            s.edge = 0.5f;
            return s;
        }

        /// <summary>Round high ground with cliff sides.</summary>
        static TerrainStamp RoundPlateau(string name, float x, float z, float diameter, float height)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.a = new Vector2(x, z);
            s.b = new Vector2(x, z);
            s.radius = diameter * 0.5f;
            s.height = height;
            s.edge = 0.5f;
            return s;
        }

        /// <summary>Solid rock: cover that cannot be dug away. <paramref name="yaw"/> turns its long side.</summary>
        static TerrainStamp Rock(string name, float x, float z, float length, float width, float yaw, float height)
        {
            var s = new TerrainStamp();
            s.name = name;
            s.solid = true;
            Vector2 u = new Vector2(Mathf.Cos(yaw * Mathf.Deg2Rad), -Mathf.Sin(yaw * Mathf.Deg2Rad));
            float half = Mathf.Max(0f, (length - width) * 0.5f);
            s.a = new Vector2(x, z) - u * half;
            s.b = new Vector2(x, z) + u * half;
            s.radius = width * 0.5f;
            s.height = height;
            s.edge = 0.8f;
            return s;
        }

        /// <summary>Stand a ladder or a lift at the foot of the nearest cliff, facing it.</summary>
        static GameObject AccessAt(Transform parent, DestructibleTerrain terrain, string prefab, float x, float z, string rename)
        {
            Vector3 pos;
            float yaw;
            bool ladder = prefab == "Ladder";
            if (!SnapToCliff(terrain, new Vector3(x, 0f, z), ladder ? 0.3f : 1.25f, out pos, out yaw))
            {
                Debug.LogWarning("[LittleSoilders] No cliff for the " + prefab + " at (" + x + ", " + z + ").");
                pos = new Vector3(x, 0f, z);
                yaw = 0f;
            }
            return Place(prefab, parent, terrain, pos.x, pos.z, yaw, rename);
        }
    }
}
