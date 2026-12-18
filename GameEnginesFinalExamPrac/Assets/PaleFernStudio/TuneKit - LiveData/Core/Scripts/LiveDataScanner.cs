// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package. 
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LiveData.Core
{
    /// <summary>
    /// Scans for user-defined ScriptableObjects in the project (editor) or loaded in memory (runtime), filtering out internal Unity types and organizing them for display in the LiveData editor.
    /// In the editor, it uses AssetDatabase to find all ScriptableObject assets, while at runtime it uses Resources.FindObjectsOfTypeAll. 
    /// It applies namespace and assembly filters to exclude Unity's internal types and any other unwanted classes, ensuring that only user-created ScriptableObjects are shown in the LiveData editor.
    /// </summary>

    public static partial class LiveDataScanner
    {
        /// <summary>
        /// Adds ScriptableObjects listed in the build catalog. Implemented in
        /// LiveDataScanner.Pro.cs, which ships only in Pro; in Lite this call vanishes.
        /// </summary>
        static partial void AppendBuildCatalog(List<ScriptableObject> results, HashSet<ScriptableObject> seen);

        // Namespaces to ignore (prefixes)
        private static readonly HashSet<string> IgnoredNamespaces = new HashSet<string>
        {
            "UnityEditor",
            "UnityEngine",
            "System",
            "Unity",           // Covers Unity.VisualScripting, Unity.PerformanceTesting, etc
            "TMPro",
            "JetBrains",
            "Microsoft",
            "LiveData.Core"    // Our own catalog and settings assets are tooling, not game data.
                               // Deliberately not "LiveData", so the demo's LiveData.Demo.* types
                               // still appear.
        };

        // Assembly names to ignore (prefixes) - catches things in global namespace but inside Unity assemblies
        private static readonly HashSet<string> IgnoredAssemblies = new HashSet<string>
        {
            "Unity",
            "UnityEngine",
            "UnityEditor",
            "com.unity",
            "mscorlib",
            "System",
            "Bee"
        };

        /// <summary>
        /// True if <paramref name="name"/> is <paramref name="prefix"/> or starts with it followed by a
        /// dot. Matching whole segments is what keeps "System" from hiding a user namespace such as
        /// Systems.Economy, and "Unity" from hiding UnityAtoms - a ScriptableObject-architecture
        /// library whose every instance is the user's own game data.
        /// </summary>
        public static bool MatchesSegmentPrefix(string name, string prefix)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(prefix)) return false;
            if (!name.StartsWith(prefix, StringComparison.Ordinal)) return false;
            return name.Length == prefix.Length || name[prefix.Length] == '.';
        }

        /// <summary>
        /// Removes objects whose type namespace matches any of <paramref name="hiddenNamespaces"/>
        /// (whole-segment prefixes). Used for the overlay's user-editable hide list.
        /// </summary>
        public static List<ScriptableObject> WithoutNamespaces(List<ScriptableObject> objects, IList<string> hiddenNamespaces)
        {
            if (hiddenNamespaces == null || hiddenNamespaces.Count == 0) return objects;
            var kept = new List<ScriptableObject>(objects.Count);
            foreach (var so in objects)
            {
                string ns = so.GetType().Namespace;
                bool hide = false;
                for (int i = 0; i < hiddenNamespaces.Count && !hide; i++)
                {
                    string h = hiddenNamespaces[i] == null ? null : hiddenNamespaces[i].Trim();
                    hide = MatchesSegmentPrefix(ns, h);
                }
                if (!hide) kept.Add(so);
            }
            return kept;
        }

#if UNITY_EDITOR
        // Assemblies that exist only in the editor. An asset whose script lives in one of them is
        // tooling configuration (a level-editor settings asset, an inspector plugin's config), not
        // game data: it does nothing in play mode, and in a build its script does not exist at all.
        private static HashSet<string> _editorOnlyAssemblies;

        private static bool IsEditorOnlyAssembly(System.Reflection.Assembly assembly)
        {
            if (_editorOnlyAssemblies == null)
            {
                _editorOnlyAssemblies = new HashSet<string>();
                var player = new HashSet<string>(
                    UnityEditor.Compilation.CompilationPipeline
                        .GetAssemblies(UnityEditor.Compilation.AssembliesType.PlayerWithoutTestAssemblies)
                        .Select(a => a.name));
                foreach (var a in UnityEditor.Compilation.CompilationPipeline
                             .GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor))
                {
                    if (!player.Contains(a.name)) _editorOnlyAssemblies.Add(a.name);
                }
            }

            string name = assembly.GetName().Name;
            if (_editorOnlyAssemblies.Contains(name)) return true;

            // Precompiled plugins are not in the compilation pipeline; their names follow convention.
            return name.EndsWith(".Editor", StringComparison.Ordinal) ||
                   name.Contains(".Editor.") ||
                   name.StartsWith("Assembly-CSharp-Editor", StringComparison.Ordinal);
        }
#endif

        // Finds all user-defined ScriptableObjects in the project (editor) or loaded in memory (runtime), 
        // applying filters to exclude Unity's internal types and organizing them for display in the LiveData editor.
        public static List<ScriptableObject> FindUserScriptableObjects()
        {
            var userSOs = new List<ScriptableObject>();

#if UNITY_EDITOR
            var seen = new HashSet<ScriptableObject>();
            string[] guids = AssetDatabase.FindAssets("t:ScriptableObject");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);

                if (path.StartsWith("Packages/")) continue;

                // Resolve the type from the importer first. This costs no deserialization,
                // so third-party and Unity-owned assets are rejected without ever being loaded.
                if (!PassesTypeFilter(AssetDatabase.GetMainAssetTypeAtPath(path))) continue;

                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (!PassesInstanceFilter(so)) continue;

                if (seen.Add(so)) userSOs.Add(so);
            }
#else
            var seen = new HashSet<ScriptableObject>();

            // Pro only, and compiled away in Lite. Resources.FindObjectsOfTypeAll can only see
            // objects that are already loaded, so an asset no scene or prefab references would
            // otherwise be invisible in a player. The catalog exists precisely to cover that gap.
            AppendBuildCatalog(userSOs, seen);

            // Then everything already in memory. This still matters even with a catalog, because
            // it picks up objects created at runtime that no build-time pass could know about.
            var allSOs = Resources.FindObjectsOfTypeAll<ScriptableObject>();
            foreach (var so in allSOs)
            {
                if (PassesInstanceFilter(so) && PassesTypeFilter(so.GetType()) && seen.Add(so))
                {
                    userSOs.Add(so);
                }
            }
#endif

            // Sort by Type, then Name
            return userSOs
                .OrderBy(so => so.GetType().Name)
                .ThenBy(so => so.name)
                .ToList();
        }

        // Type-only half of the filter: namespace, assembly and known-noise class names.
        // Deliberately takes a Type rather than an instance so the editor path can reject
        // an asset from its importer metadata, before paying to deserialize it.
        public static bool PassesTypeFilter(Type type)
        {
            if (type == null) return false; // missing script, or main asset is not a ScriptableObject

            if (!string.IsNullOrEmpty(type.Namespace))
            {
                foreach (var ignored in IgnoredNamespaces)
                {
                    if (MatchesSegmentPrefix(type.Namespace, ignored)) return false;
                }
            }

            string assemblyName = type.Assembly.GetName().Name;
            foreach (var ignoredAssembly in IgnoredAssemblies)
            {
                if (MatchesSegmentPrefix(assemblyName, ignoredAssembly)) return false;
            }

            if (type.Name.Contains("PerformanceTestRunSaver")) return false;

#if UNITY_EDITOR
            if (IsEditorOnlyAssembly(type.Assembly)) return false;
#endif

            return true;
        }

        // Instance-only half of the filter. hideFlags live on the object, so this half
        // unavoidably requires the asset to be loaded.
        private static bool PassesInstanceFilter(ScriptableObject so)
        {
            if (so == null) return false;

            if ((so.hideFlags & HideFlags.HideAndDontSave) != 0) return false;
            if ((so.hideFlags & HideFlags.DontSave) != 0) return false;

            return true;
        }

        // Utility method to group ScriptableObjects by their Type for better organization in the LiveData editor's sidebar.
        public static Dictionary<Type, List<ScriptableObject>> GroupByType(List<ScriptableObject> objects)
        {
            var grouped = new Dictionary<Type, List<ScriptableObject>>();

            foreach (var obj in objects)
            {
                Type t = obj.GetType();
                if (!grouped.ContainsKey(t))
                {
                    grouped[t] = new List<ScriptableObject>();
                }
                grouped[t].Add(obj);
            }

            return grouped;
        }
    }
}