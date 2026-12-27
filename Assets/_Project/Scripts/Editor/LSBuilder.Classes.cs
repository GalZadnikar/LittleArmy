using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DawnOfPlay.LittleSoilders.EditorTools
{
    /// <summary>
    /// Soldier classes: the assets (gun, look, traits, upgrade tree) and which bot is what in each scene.
    /// Like the weapons, class assets keep the numbers you tune in the inspector; "Reset Classes To Defaults" brings these back.
    /// </summary>
    public static partial class LSBuilder
    {
        public const string ClassDir = Root + "/ScriptableObjects/Classes";
        /// <summary>Order = order of the buttons on the CLASS debug tab = order of the outfits on the soldier model.</summary>
        static readonly string[] ClassFiles = { "Assault", "Medic", "Engineer", "Sniper", "Heavy" };
        /// <summary>Which soldier variant of the asset pack each class wears (same order as ClassFiles).</summary>
        static readonly string[] ClassLooks = { "Soldier", "Officer", "Scout", "Sniper", "Support" };
        static bool resetClasses;

        static SoldierClass ClassAsset(string name) { return Load<SoldierClass>(ClassDir + "/" + name + ".asset"); }
        static SoldierClass[] AllClasses() { return ClassFiles.Select(ClassAsset).Where(c => c != null).ToArray(); }

        /// <summary>The pack prefabs that hold the outfit of every class, for one camo set.</summary>
        static string[] LookPrefabs(string folder, string prefix)
        {
            return ClassLooks.Select(v => Toony + "/prefabs/" + folder + "/" + prefix + v + ".prefab").ToArray();
        }

        /// <summary>Give the bots of a scene their classes, in list order (extra bots stay plain soldiers).</summary>
        static void AssignClasses(List<Soldier> bots, params string[] classNames)
        {
            for (int i = 0; i < bots.Count && i < classNames.Length; i++)
            {
                if (bots[i] == null) continue;
                bots[i].soldierClass = ClassAsset(classNames[i]);
                Keep(bots[i]);
            }
        }

        [MenuItem("LittleSoilders/Reset Classes To Defaults", priority = 61)]
        public static void ResetClasses()
        {
            resetClasses = true;
            BuildClasses();
            resetClasses = false;
            AssetDatabase.SaveAssets();
        }

        static StatMod M(ClassStat stat, float value) { return new StatMod(stat, value); }

        static UpgradeOption Option(string name, string effect, params StatMod[] mods)
        {
            return new UpgradeOption { name = name, effect = effect, mods = mods };
        }

        static UpgradeTier Step(UpgradeOption a, UpgradeOption b)
        {
            return new UpgradeTier { a = a, b = b };
        }

        static void MakeClass(string file, int index, System.Action<SoldierClass> defaults, string weapon)
        {
            if (!AssetDatabase.IsValidFolder(ClassDir))
            {
                System.IO.Directory.CreateDirectory(ClassDir);
                AssetDatabase.Refresh();
            }
            string path = ClassDir + "/" + file + ".asset";
            SoldierClass c = AssetDatabase.LoadAssetAtPath<SoldierClass>(path);
            bool isNew = c == null;
            if (isNew)
            {
                c = ScriptableObject.CreateInstance<SoldierClass>();
                AssetDatabase.CreateAsset(c, path);
            }
            if (isNew || resetClasses) defaults(c);
            c.look = index;
            c.weapon = Weapon(weapon);
            EditorUtility.SetDirty(c);
        }

        public static void BuildClasses()
        {
            MakeClass("Assault", 0, c =>
            {
                c.id = "assault"; c.displayName = "Assault"; c.color = Hex("D5DCE6");
                c.trait = "All-rounder with the rifle. Reloads 15% faster than anyone else.";
                c.stats = new[] { M(ClassStat.ReloadSpeed, 0.15f) };
                c.tree = new[]
                {
                    Step(Option("Extended mags", "+1 ammo bar", M(ClassStat.AmmoBars, 1f)), Option("Quick hands", "reload 30% faster", M(ClassStat.ReloadSpeed, 0.3f))),
                    Step(Option("Body armor", "+20% health", M(ClassStat.Health, 0.2f)), Option("Sprinter", "+10% move speed", M(ClassStat.MoveSpeed, 0.1f))),
                    Step(Option("Hollow points", "+20% bullet damage", M(ClassStat.Damage, 0.2f)), Option("Frag belt", "carries the bomb in every mode", M(ClassStat.CarriesBomb, 1f))),
                };
            }, "Rifle");

            MakeClass("Medic", 1, c =>
            {
                c.id = "medic"; c.displayName = "Medic"; c.color = Hex("58E07A");
                c.trait = "SMG. Teammates inside the green ring get 50 health per second, the medic a third of that. 10% less health.";
                c.stats = new[] { M(ClassStat.HealAura, 50f), M(ClassStat.Health, -0.1f), M(ClassStat.MoveSpeed, 0.04f) };
                c.tree = new[]
                {
                    Step(Option("Wide aura", "+50% heal radius", M(ClassStat.HealRadius, 0.5f)), Option("Strong medicine", "+50% healing", M(ClassStat.HealAura, 25f))),
                    Step(Option("Combat stims", "+12% move speed", M(ClassStat.MoveSpeed, 0.12f)), Option("Flak vest", "+25% health", M(ClassStat.Health, 0.25f))),
                    Step(Option("Second wind", "+80 health/s out of combat", M(ClassStat.SelfRegen, 80f)), Option("Combat medic", "+20% bullet damage", M(ClassStat.Damage, 0.2f))),
                };
            }, "SMG");

            MakeClass("Engineer", 2, c =>
            {
                c.id = "engineer"; c.displayName = "Engineer"; c.color = Hex("F2A53A");
                c.trait = "Shotgun. Carries dynamite in every mode, digs 40% more out of ground and walls, and repairs the vehicle he drives.";
                c.stats = new[] { M(ClassStat.CarriesBomb, 1f), M(ClassStat.DigPower, 0.4f), M(ClassStat.VehicleRepair, 40f) };
                c.tree = new[]
                {
                    Step(Option("Bigger charges", "+35% digging", M(ClassStat.DigPower, 0.35f)), Option("Short fuse", "bomb charges 50% faster", M(ClassStat.BombCharge, 0.5f))),
                    Step(Option("Mechanic", "+80 vehicle repair/s", M(ClassStat.VehicleRepair, 80f)), Option("Blast suit", "+20% health", M(ClassStat.Health, 0.2f))),
                    Step(Option("Demolition man", "+30% explosion damage", M(ClassStat.ExplosiveDamage, 0.3f)), Option("Tunnel rat", "+10% move speed", M(ClassStat.MoveSpeed, 0.1f))),
                };
            }, "Shotgun");

            MakeClass("Sniper", 3, c =>
            {
                c.id = "sniper"; c.displayName = "Sniper"; c.color = Hex("A78BFA");
                c.trait = "Long rifle that goes through two fighters. Sees 40% farther in fog; shooting from grass gives him away for half as long. 25% less health.";
                c.stats = new[] { M(ClassStat.Health, -0.25f), M(ClassStat.FogView, 0.4f), M(ClassStat.GrassReveal, -0.5f) };
                c.tree = new[]
                {
                    Step(Option("Heavy rounds", "+25% bullet damage", M(ClassStat.Damage, 0.25f)), Option("Fast bolt", "reload 35% faster", M(ClassStat.ReloadSpeed, 0.35f))),
                    Step(Option("Ghillie suit", "shooting from grass barely reveals", M(ClassStat.GrassReveal, -0.35f)), Option("Spotter scope", "+40% view in fog", M(ClassStat.FogView, 0.4f))),
                    Step(Option("Armor piercing", "bullets pass 2 more fighters", M(ClassStat.Pierce, 2f)), Option("Light kit", "+12% move speed", M(ClassStat.MoveSpeed, 0.12f))),
                };
            }, "Sniper");

            MakeClass("Heavy", 4, c =>
            {
                c.id = "heavy"; c.displayName = "Heavy"; c.color = Hex("F0604E");
                c.trait = "Machine gun, 40% more health, 10% slower. Big guns do not slow him down and hits push him half as far.";
                c.stats = new[] { M(ClassStat.Health, 0.4f), M(ClassStat.MoveSpeed, -0.1f), M(ClassStat.SteadyHeavy, 1f), M(ClassStat.Knockback, -0.5f) };
                c.tree = new[]
                {
                    Step(Option("Plating", "+20% health", M(ClassStat.Health, 0.2f)), Option("Servo legs", "+10% move speed", M(ClassStat.MoveSpeed, 0.1f))),
                    Step(Option("Belt feed", "+1 ammo bar", M(ClassStat.AmmoBars, 1f)), Option("Hot barrel", "+15% bullet damage", M(ClassStat.Damage, 0.15f))),
                    Step(Option("Regenerator", "+60 health/s out of combat", M(ClassStat.SelfRegen, 60f)), Option("Loader", "reload 30% faster", M(ClassStat.ReloadSpeed, 0.3f))),
                };
            }, "MachineGun");
            AssetDatabase.SaveAssets();
        }
    }
}
