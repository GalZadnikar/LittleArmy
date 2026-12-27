using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// LittleSoilders > Level Builder. Make a level, pick a piece, click on the arena in the Scene view to place it.
    /// Everything placed is a normal object afterwards: select it, move it, turn it, delete it as usual.
    /// The window itself only calls LSBuilder (LSBuilder.Levels.cs), so anything it does can also be done from code.
    /// </summary>
    public class LevelBuilderWindow : EditorWindow
    {
        static readonly string[] GroupIds = { "ground", "access", "cover", "pickup", "fighter", "vehicle", "mode" };
        static readonly string[] GroupNames = { "Ground", "Ladder + lift", "Cover", "Guns + ammo", "Fighters", "Vehicles", "Mode" };
        static readonly string[] ClassNames = { "Assault", "Medic", "Engineer", "Sniper", "Heavy" };
        static readonly string[] TeamNames = { "Blue (yours)", "Red (enemy)", "Neutral" };
        static readonly string[] SnapNames = { "off", "0.5 m", "1 m" };
        static readonly float[] SnapValues = { 0f, 0.5f, 1f };

        string newName = "MyLevel";
        LevelMode newMode = LevelMode.TeamDeathmatch;
        int group;
        string brush;
        bool erase;
        int team;
        int classIndex;
        float yaw;
        Vector2 size = new Vector2(10f, 7f);
        float height = 2.2f;
        bool mirror;
        int snap = 1;
        string report = "";
        Vector2 scroll;

        [MenuItem("LittleSoilders/Level Builder", priority = 40)]
        public static void Open()
        {
            LevelBuilderWindow w = GetWindow<LevelBuilderWindow>("Level Builder");
            w.minSize = new Vector2(340f, 420f);
            w.Show();
        }

        void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGui;
            DestructibleTerrain.RebuiltInEditor += OnGroundRebuilt;
        }

        void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            DestructibleTerrain.RebuiltInEditor -= OnGroundRebuilt;
        }

        void OnGroundRebuilt(DestructibleTerrain terrain)
        {
            // the ground moved under what stands on it
            if (!Application.isPlaying && LSBuilder.IsLevelScene(SceneManager.GetActiveScene())) LSBuilder.SeatPieces();
        }

        int TeamId { get { return team == 0 ? Teams.Player : team == 1 ? Teams.Enemy : Teams.Neutral; } }

        // ------------------------------------------------------------------ the window

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Scene scene = SceneManager.GetActiveScene();
            bool isLevel = LSBuilder.IsLevelScene(scene) && FindFirstObjectByType<LevelInfo>() != null;
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.LabelField("New level", EditorStyles.boldLabel);
                newName = EditorGUILayout.TextField("Name", newName);
                newMode = (LevelMode)EditorGUILayout.EnumPopup("Game mode", newMode);
                if (GUILayout.Button("Create level"))
                {
                    string path = LSBuilder.NewLevel(newName, newMode);
                    report = path != null ? "Created " + path + ". It is in the build list and has a button on the SCENES tab of the debug panel (LEVELS row)." : "Could not create it: the name is empty or a level with that name exists.";
                    GUIUtility.ExitGUI();
                }

                string[] levels = LSBuilder.LevelScenes();
                if (levels.Length > 0)
                {
                    EditorGUILayout.Space();
                    EditorGUILayout.LabelField("Levels", EditorStyles.boldLabel);
                    foreach (string path in levels)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            bool open = scene.path == path;
                            EditorGUILayout.LabelField((open ? "> " : "   ") + System.IO.Path.GetFileNameWithoutExtension(path));
                            using (new EditorGUI.DisabledScope(open))
                            {
                                if (GUILayout.Button("Open", GUILayout.Width(60f)) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                                {
                                    EditorSceneManager.OpenScene(path);
                                    GUIUtility.ExitGUI();
                                }
                            }
                        }
                    }
                }

                EditorGUILayout.Space();
                if (!isLevel)
                {
                    EditorGUILayout.HelpBox("The open scene is not a level. Create one or open one above. (The five built-in scenes are made by LSBuilder from code; this tool leaves them alone.)", MessageType.Info);
                    brush = null;
                    erase = false;
                }
                else
                {
                    DrawSettings();
                    DrawPalette();
                    DrawActions(scene);
                }
            }
            if (Application.isPlaying) EditorGUILayout.HelpBox("Stop the game to edit the level.", MessageType.Info);
            if (!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        void DrawSettings()
        {
            LevelInfo info = FindFirstObjectByType<LevelInfo>();
            EditorGUILayout.LabelField("This level: " + SceneManager.GetActiveScene().name, EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            LevelMode mode = (LevelMode)EditorGUILayout.EnumPopup("Game mode", info.mode);
            int score = info.scoreToWin;
            if (mode == LevelMode.TeamDeathmatch || mode == LevelMode.CaptureTheFlag) score = EditorGUILayout.IntField(mode == LevelMode.CaptureTheFlag ? "Captures to win" : "Kills to win", info.scoreToWin);
            bool bomb = EditorGUILayout.Toggle(new GUIContent("Everyone has the bomb", "The chargeable dynamite, as in Bunker Buster and Buried Loot."), info.bomb);
            bool rifle = EditorGUILayout.Toggle(new GUIContent("Everyone starts with the rifle", "Classes keep their traits but not their gun."), info.rifleStart);
            HoleMode holes = (HoleMode)EditorGUILayout.EnumPopup(new GUIContent("A hole is...", "What a hole in the ground means in this level. Flood Royale always uses water."), info.holes);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(info, "Level settings");
                info.mode = mode;
                info.scoreToWin = Mathf.Max(1, score);
                info.bomb = bomb;
                info.rifleStart = rifle;
                info.holes = holes;
                EditorUtility.SetDirty(info);
                // managers and HUD depend on the mode
                LSBuilder.BuildLevelFrame();
                report = LSBuilder.WireLevel();
            }
            EditorGUILayout.Space();
        }

        void DrawPalette()
        {
            EditorGUILayout.LabelField("Pieces", EditorStyles.boldLabel);
            group = GUILayout.SelectionGrid(group, GroupNames, 4);
            string prefix = GroupIds[group] + "/";
            string[][] pieces = LSBuilder.LevelPalette.Where(p => p[0].StartsWith(prefix)).ToArray();
            int perRow = 3;
            for (int i = 0; i < pieces.Length; i += perRow)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    for (int k = i; k < i + perRow; k++)
                    {
                        if (k >= pieces.Length)
                        {
                            GUILayout.Label("", GUILayout.Height(26f));
                            continue;
                        }
                        bool on = brush == pieces[k][0] && !erase;
                        Color old = GUI.backgroundColor;
                        if (on) GUI.backgroundColor = new Color(1f, 0.8f, 0.2f);
                        if (GUILayout.Button(pieces[k][1], GUILayout.Height(26f)))
                        {
                            brush = on ? null : pieces[k][0];
                            erase = false;
                            ApplyDefaults(brush);
                            SceneView.RepaintAll();
                        }
                        GUI.backgroundColor = old;
                    }
                }
            }
            if (GroupIds[group] == "mode") EditorGUILayout.HelpBox("Flags are for capture the flag: one blue, one red. Placing a flag again moves it. Vehicle drops: with one or more of them on the map, a tank or a helicopter falls on one of them every now and then and has to be claimed.", MessageType.None);
            if (brush == "pickup/ammo") EditorGUILayout.HelpBox("Ammo boxes are only there in the game when guns can run dry (debug panel, WEAPONS, AMMO: LIMITED). Normally they never do.", MessageType.None);
            if (brush == "access/tower") EditorGUILayout.HelpBox("The arrow points the way you walk into its ladder.", MessageType.None);

            if (brush != null && !erase)
            {
                EditorGUILayout.Space();
                if (LSBuilder.PieceHasTeam(brush)) team = GUILayout.Toolbar(Mathf.Min(team, brush == "cover/wall" ? 2 : 1), brush == "cover/wall" ? TeamNames : TeamNames.Take(2).ToArray());
                if (brush == "fighter/bot") classIndex = EditorGUILayout.Popup("Class", classIndex, ClassNames);
                bool hasHeight;
                if (LSBuilder.PieceHasSize(brush, out hasHeight))
                {
                    bool wall = brush == "cover/wall" || brush == "cover/steel";
                    bool oneNumber = wall || brush == "ground/round" || brush == "ground/hill" || brush == "ground/pit";
                    if (oneNumber) size.x = EditorGUILayout.Slider(wall ? "Length" : "Diameter", size.x, 2f, 30f);
                    else
                    {
                        size.x = EditorGUILayout.Slider("Length", size.x, 2f, 40f);
                        size.y = EditorGUILayout.Slider("Width", size.y, 2f, 30f);
                    }
                    if (hasHeight) height = EditorGUILayout.Slider(brush == "ground/pit" ? "Depth" : "Height", height, 0.4f, 4f);
                }
                bool turns = brush != "access/ladder" && brush != "access/lift" && !brush.StartsWith("pickup/") && brush != "mode/flag" && brush != "mode/drop" && brush != "cover/tree" && brush != "ground/round" && brush != "ground/hill" && brush != "ground/pit";
                if (turns)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        yaw = EditorGUILayout.Slider("Turned (R = 90)", yaw, 0f, 359f);
                    }
                }
                else if (brush == "access/ladder" || brush == "access/lift") EditorGUILayout.HelpBox("Click at the foot of high ground: it finds the cliff and faces it by itself.", MessageType.None);
            }
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                mirror = GUILayout.Toggle(mirror, new GUIContent("Mirror left / right", "Also place the twin on the other half of the map (the other team's version for fighters, flags and team walls)."), "Button");
                bool wasErase = erase;
                erase = GUILayout.Toggle(erase, new GUIContent("Erase", "Click a placed piece in the Scene view to remove it."), "Button");
                if (erase != wasErase) SceneView.RepaintAll();
            }
            snap = EditorGUILayout.Popup("Grid", snap, SnapNames);
            EditorGUILayout.HelpBox(erase ? "Erase: click a placed piece in the Scene view. Esc = stop."
                : brush != null ? "Click on the arena in the Scene view to place. R = turn 90 degrees. Esc = stop placing."
                : "Pick a piece, then click on the arena in the Scene view. Placed pieces are normal objects: select, move, turn and delete them as usual.", MessageType.Info);
        }

        void ApplyDefaults(string id)
        {
            if (id == null) return;
            switch (id)
            {
                case "ground/plateau": size = new Vector2(10f, 7f); height = 2.2f; break;
                case "ground/round": size = new Vector2(7f, 7f); height = 2.2f; break;
                case "ground/hill": size = new Vector2(11f, 11f); height = 1.4f; break;
                case "ground/rock": size = new Vector2(4f, 2.6f); height = 1.9f; break;
                case "ground/pit": size = new Vector2(5f, 5f); height = 1.1f; break;
                case "cover/wall": size = new Vector2(5f, 1f); break;
                case "cover/steel": size = new Vector2(4f, 1f); break;
                case "cover/grass": size = new Vector2(5f, 4f); break;
            }
        }

        void DrawActions(Scene scene)
        {
            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Check level", "Connect fighters, spawns and flags, and list what is missing.")))
                {
                    string problems = LSBuilder.WireLevel();
                    report = string.IsNullOrEmpty(problems) ? "The level is playable." : problems;
                }
                if (GUILayout.Button(new GUIContent("Sit on ground", "Put every placed piece back on the ground.")))
                {
                    LSBuilder.SeatPieces();
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Save"))
                {
                    LSBuilder.WireLevel();
                    EditorSceneManager.SaveScene(scene);
                }
                Color old = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.5f, 0.9f, 0.5f);
                if (GUILayout.Button("Save + Play"))
                {
                    string problems = LSBuilder.WireLevel();
                    report = string.IsNullOrEmpty(problems) ? "" : problems;
                    EditorSceneManager.SaveScene(scene);
                    brush = null;
                    erase = false;
                    EditorApplication.isPlaying = true;
                }
                GUI.backgroundColor = old;
            }
        }

        // ------------------------------------------------------------------ the Scene view

        static Vector3 Mirror(Vector3 p)
        {
            return new Vector3(-p.x, p.y, p.z);
        }

        int MirrorTeam(string id)
        {
            if (!LSBuilder.PieceHasTeam(id) || TeamId == Teams.Neutral) return TeamId;
            return TeamId == Teams.Player ? Teams.Enemy : Teams.Player;
        }

        void OnSceneGui(SceneView view)
        {
            if (Application.isPlaying || (brush == null && !erase)) return;
            if (!LSBuilder.IsLevelScene(SceneManager.GetActiveScene())) return;
            DestructibleTerrain terrain = FindFirstObjectByType<DestructibleTerrain>();
            if (terrain == null || !terrain.Ready) return;
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                brush = null;
                erase = false;
                e.Use();
                Repaint();
                return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.R && brush != null)
            {
                yaw = Mathf.Repeat(yaw + 90f, 360f);
                e.Use();
                Repaint();
            }
            HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

            // where on the ground is the mouse?
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            Vector3 point;
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 500f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore)) point = hit.point;
            else
            {
                float t;
                if (!new Plane(Vector3.up, terrain.transform.position).Raycast(ray, out t)) return;
                point = ray.GetPoint(t);
            }
            float grid = SnapValues[snap];
            if (grid > 0f)
            {
                point.x = Mathf.Round(point.x / grid) * grid;
                point.z = Mathf.Round(point.z / grid) * grid;
            }
            point.y = terrain.SampleHeight(point);

            if (erase)
            {
                LevelPiece target = Nearest(point);
                if (target != null)
                {
                    Handles.color = new Color(1f, 0.3f, 0.25f, 0.9f);
                    Handles.DrawWireDisc(target.transform.position + Vector3.up * 0.1f, Vector3.up, 1.1f, 3f);
                    if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
                    {
                        Undo.DestroyObjectImmediate(target.gameObject);
                        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                        e.Use();
                    }
                }
                view.Repaint();
                return;
            }

            DrawPreview(point, yaw, false);
            if (mirror && Mathf.Abs(point.x) > 0.3f) DrawPreview(Mirror(point), -yaw, true);
            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                Place(point, yaw, TeamId);
                if (mirror && Mathf.Abs(point.x) > 0.3f) Place(Mirror(point), -yaw, MirrorTeam(brush));
                e.Use();
            }
            view.Repaint();
        }

        void Place(Vector3 point, float turn, int forTeam)
        {
            GameObject go = LSBuilder.PlacePiece(brush, point, turn, forTeam, brush == "fighter/bot" ? ClassNames[classIndex] : "", size, height);
            if (go != null) Undo.RegisterCreatedObjectUndo(go, "Place " + brush);
        }

        static LevelPiece Nearest(Vector3 point)
        {
            LevelPiece best = null;
            float bestD = 2.2f * 2.2f;
            foreach (LevelPiece p in FindObjectsByType<LevelPiece>(FindObjectsSortMode.None))
            {
                Vector3 d = p.transform.position - point;
                d.y = 0f;
                // big ground shapes are picked anywhere inside them
                TerrainShape shape = p.GetComponent<TerrainShape>();
                float reach = shape != null ? Mathf.Max(shape.size.x, shape.size.y) * 0.5f : 0f;
                float dist = Mathf.Max(0f, d.magnitude - reach);
                if (dist * dist >= bestD) continue;
                bestD = dist * dist;
                best = p;
            }
            return best;
        }

        void DrawPreview(Vector3 point, float turn, bool twin)
        {
            Handles.color = twin ? new Color(1f, 0.55f, 0.3f, 0.9f) : new Color(0.3f, 1f, 0.5f, 0.95f);
            Quaternion rot = Quaternion.Euler(0f, turn, 0f);
            Vector3 up = Vector3.up * 0.08f;
            bool hasHeight;
            if (LSBuilder.PieceHasSize(brush, out hasHeight))
            {
                bool round = brush == "ground/round" || brush == "ground/hill" || brush == "ground/pit";
                if (round) Handles.DrawWireDisc(point + up, Vector3.up, size.x * 0.5f, 3f);
                else
                {
                    float width = brush == "cover/wall" || brush == "cover/steel" ? 1f : size.y;
                    Vector3 hx = rot * Vector3.right * (size.x * 0.5f), hz = rot * Vector3.forward * (width * 0.5f);
                    Vector3 c = point + up;
                    Handles.DrawAAPolyLine(3f, c - hx - hz, c + hx - hz, c + hx + hz, c - hx + hz, c - hx - hz);
                }
                if (hasHeight) Handles.DrawLine(point, point + Vector3.up * (brush == "ground/pit" ? 0.2f : height));
                return;
            }
            Handles.DrawWireDisc(point + up, Vector3.up, brush.StartsWith("vehicle/") ? 2f : brush == "access/lift" ? 1.4f : 0.7f, 3f);
            Handles.DrawLine(point + up, point + up + rot * Vector3.forward * 1.4f);
        }
    }
}
