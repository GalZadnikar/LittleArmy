using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Rebuilds the whole LittleSoilders prototype from code: project settings, generated textures and materials,
    /// weapons, prefabs and the scenes: one per game mode (Game = capture the flag, FloodRoyale, BunkerBuster, BuriedLoot)
    /// plus Experimental, the sandbox for trying things.
    /// Run it again any time from the LittleSoilders menu; it overwrites what it generated.
    /// Split over LSBuilder.cs (setup + helpers), LSBuilder.Assets.cs, LSBuilder.Scene.cs, LSBuilder.Game.cs, LSBuilder.Modes.cs,
    /// LSBuilder.Classes.cs, LSBuilder.Combat.cs (bullets and their effects), LSBuilder.CombatLab.cs (the combat test scene)
    /// and LSBuilder.Levels.cs (high ground, ladder, lift, and what the Level Builder window calls).
    /// </summary>
    public static partial class LSBuilder
    {
        public const string Root = "Assets/_Project";
        public const string MatDir = Root + "/Art/Materials";
        public const string TexDir = Root + "/Art/Textures/Generated";
        public const string AnimDir = Root + "/Art/Animations";
        public const string UiDir = Root + "/UI/Generated";
        public const string FontDir = Root + "/UI/Fonts";
        public const string PrefabDir = Root + "/Prefabs";
        public const string VfxDir = Root + "/VFX";
        public const string WeaponDir = Root + "/ScriptableObjects/Weapons";
        public const string OldScenePath = Root + "/Scenes/Main.unity";
        public const string ExperimentalScenePath = Root + "/Scenes/Experimental.unity";
        public const string GameScenePath = Root + "/Scenes/Game.unity";
        public const string FloodScenePath = Root + "/Scenes/FloodRoyale.unity";
        public const string BunkerScenePath = Root + "/Scenes/BunkerBuster.unity";
        public const string LootScenePath = Root + "/Scenes/BuriedLoot.unity";
        /// <summary>Build order = the order of the SCENES buttons on the debug panel.</summary>
        /// <summary>(The menu is first, because a phone starts there. DebugPanel.FirstMode and FirstLevel count from it.)</summary>
        static readonly string[] AllScenes = { MenuScenePath, GameScenePath, FortressScenePath, RiverScenePath, FloodScenePath, BunkerScenePath, LootScenePath, ExperimentalScenePath, RoyaleScenePath, RaceScenePath };
        public const string Etfx = "Assets/ThirdParty/Epic Toon FX";
        public const string Army = "Assets/CartoonArmyUniverse";
        public const string Toony = "Assets/ToonyTinyPeople/TT_Soldiers";

        [MenuItem("LittleSoilders/Build Everything", priority = 0)]
        public static void BuildEverything()
        {
            SetupProject();
            BuildAssets();
            BuildAllScenes();
            Debug.Log("[LittleSoilders] Build complete.");
        }

        [MenuItem("LittleSoilders/Scenes/Build All Scenes", priority = 30)]
        public static void BuildAllScenes()
        {
            BuildMenuScene();
            BuildRoyaleScene();
            BuildGunRaceScene();
            BuildFloodRoyaleScene();
            BuildBunkerBusterScene();
            BuildBuriedLootScene();
            // levels made with the Level Builder keep what was placed in them; only their managers and HUD are redone
            BuildDemoLevelIfMissing();
            RefreshLevels();
            BuildCombatTestScene();
            BuildExperimentalScene();
            // the three capture-the-flag stages; stage 1 last, so it is the scene left open
            BuildFortressScene();
            BuildRiverScene();
            BuildGameScene();
        }

        [MenuItem("LittleSoilders/1. Setup Project", priority = 20)]
        public static void SetupProject()
        {
            // layers
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            SetLayerName(layers, GameLayers.Ground, "Ground");
            SetLayerName(layers, GameLayers.Structure, "Structure");
            SetLayerName(layers, GameLayers.Character, "Character");
            SetLayerName(layers, GameLayers.Vehicle, "Vehicle");
            SetLayerName(layers, GameLayers.Debris, "Debris");
            SetLayerName(layers, GameLayers.Pickup, "Pickup");
            tagManager.ApplyModifiedProperties();

            // collision matrix: rubble never blocks fighters or the tank; pickups only see fighters
            Physics.IgnoreLayerCollision(GameLayers.Character, GameLayers.Debris, true);
            Physics.IgnoreLayerCollision(GameLayers.Vehicle, GameLayers.Debris, true);
            for (int i = 0; i < 32; i++)
            {
                if (i == GameLayers.Character) Physics.IgnoreLayerCollision(GameLayers.Pickup, i, false);
                else Physics.IgnoreLayerCollision(GameLayers.Pickup, i, true);
            }

            // player settings
            PlayerSettings.productName = "LittleSoilders";
            PlayerSettings.companyName = "DawnOfPlay";
            const string bundle = "com.dawnofplay.littlesoilders";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, bundle);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, bundle);
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, bundle);
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.runInBackground = true;

            // the first version had a single scene called Main: it lives on as the Experimental sandbox
            if (File.Exists(OldScenePath) && !File.Exists(ExperimentalScenePath))
            {
                string error = AssetDatabase.MoveAsset(OldScenePath, ExperimentalScenePath);
                if (!string.IsNullOrEmpty(error)) Debug.LogWarning("[LittleSoilders] Could not rename Main scene: " + error);
            }
            // every mode scene starts as a copy of the sandbox (same lighting and camera rig)
            foreach (string path in AllScenes)
            {
                if (path != ExperimentalScenePath && File.Exists(ExperimentalScenePath) && !File.Exists(path))
                    AssetDatabase.CopyAsset(ExperimentalScenePath, path);
            }

            // all scenes have to be in the build list (arena reset, the SCENES buttons, builds), in this order
            var scenes = EditorBuildSettings.scenes.Where(sc => sc.path != OldScenePath && !AllScenes.Contains(sc.path)).ToList();
            for (int i = AllScenes.Length - 1; i >= 0; i--)
            {
                if (File.Exists(AllScenes[i])) scenes.Insert(0, new EditorBuildSettingsScene(AllScenes[i], true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();

            if (!Directory.Exists("Assets/TextMesh Pro"))
                AssetDatabase.ImportPackage("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage", false);

            foreach (string d in new[] { MatDir, TexDir, AnimDir, UiDir, FontDir, PrefabDir, VfxDir, WeaponDir, MeshDir })
                Directory.CreateDirectory(d);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        static void SetLayerName(SerializedProperty layers, int index, string name)
        {
            SerializedProperty p = layers.GetArrayElementAtIndex(index);
            if (p.stringValue != name) p.stringValue = name;
        }

        // ------------------------------------------------------------------ small helpers

        static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) Debug.LogWarning("[LittleSoilders] Missing asset: " + path);
            return asset;
        }

        /// <summary>Find an asset by file name inside a folder (used for the imported effect prefabs and sounds).</summary>
        static T Find<T>(string folder, string name) where T : Object
        {
            foreach (string guid in AssetDatabase.FindAssets(name, new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name) continue;
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset != null) return asset;
            }
            Debug.LogWarning("[LittleSoilders] Could not find " + typeof(T).Name + " '" + name + "' in " + folder);
            return null;
        }

        static T CreateOrReplace<T>(T asset, string path) where T : Object
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(asset, existing);
                Object.DestroyImmediate(asset);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void SetLayerRecursive(GameObject go, int layer)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        static GameObject SavePrefab(GameObject go, string name)
        {
            string path = PrefabDir + "/" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static Mesh Builtin(string name)
        {
            return Resources.GetBuiltinResource<Mesh>(name + ".fbx");
        }

        /// <summary>Mesh-only primitive (no collider) parented and placed.</summary>
        static GameObject Shape(string name, string mesh, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 localScale, Material mat, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            go.transform.localScale = localScale;
            go.AddComponent<MeshFilter>().sharedMesh = Builtin(mesh);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = shadows;
            return go;
        }

        static GameObject Child(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go;
        }

        static Color Hex(string hex, float alpha = 1f)
        {
            Color c;
            ColorUtility.TryParseHtmlString("#" + hex, out c);
            c.a = alpha;
            return c;
        }

        static void EnableEmission(Material m)
        {
            if (m == null) return;
            m.EnableKeyword("_EMISSION");
            if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
        }

        static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--) Object.DestroyImmediate(t.GetChild(i).gameObject);
        }

        static Transform FindOrCreateRoot(string name)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) go = new GameObject(name);
            return go.transform;
        }

        static Transform FindOrCreateChild(Transform parent, string name)
        {
            Transform t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            return t;
        }
    }
}
