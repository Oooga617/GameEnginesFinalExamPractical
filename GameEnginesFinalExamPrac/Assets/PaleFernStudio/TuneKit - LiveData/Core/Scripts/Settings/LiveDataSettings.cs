// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using UnityEngine;

namespace LiveData.Core
{
    public enum LiveDataDensity { Comfortable, Compact }
    public enum LiveDataTouchMode { Auto, On, Off }
    public enum LiveDataDock { Floating, Left, Right }

    /// <summary>A named balance variant (Pro Profiles): field values for a set of assets.</summary>
    [Serializable]
    public class LiveDataProfileData
    {
        public string name;
        public string note;
        public List<LiveDataProfileAsset> assets = new List<LiveDataProfileAsset>();
    }

    [Serializable]
    public class LiveDataProfileAsset
    {
        public string id;
        public string name;
        public string type;
        public List<string> paths = new List<string>();
        public List<string> values = new List<string>();
    }

    /// <summary>A Balance Board formula column (Pro), kept with the project so the team shares it.</summary>
    [Serializable]
    public class LiveDataFormula
    {
        /// <summary>Full name of the ScriptableObject type the column belongs to.</summary>
        public string type;
        public string name;
        public string expression;
    }

    /// <summary>
    /// Project-wide settings, edited under Project Settings &gt; TuneKit LiveData.
    /// </summary>
    /// <remarks>
    /// Lives in a Resources folder inside the package root so a build finds it with no setup. It is
    /// created the first time the settings page is opened, and it is never part of the shipped
    /// package, so updating the package cannot overwrite it.
    ///
    /// Until it exists, each overlay component's own fields apply - which is how 1.x scenes keep
    /// working unchanged. Creating it copies those values over.
    ///
    /// The Pro fields are plain data and harmless in Lite; the behaviour behind them ships only in
    /// Pro, and the settings page labels them.
    /// </remarks>
    public class LiveDataSettings : ScriptableObject
    {
        public const string ResourceName = "TuneKitLiveDataSettings";
        public const string AssetFolder = "Assets/PaleFernStudio/TuneKit - LiveData/Resources";
        public const string AssetPath = AssetFolder + "/" + ResourceName + ".asset";

        public static readonly string[] DefaultHiddenNamespaces =
        {
            "DG.Tweening", "FMODUnity", "Sirenix", "Cinemachine", "Rewired", "I2.Loc", "Photon", "PlayFab", "MoreMountains.Tools"
        };

        [Tooltip("Key that opens and closes the overlay under the legacy Input Manager.")]
        public KeyCode toggleKeyLegacy = KeyCode.F12;
        [Tooltip("The same under the Input System: the key's name as printed on the keyboard, e.g. F12 or F1.")]
        public string toggleKeyNew = "F12";
        [Tooltip("Open and close the overlay with a three-finger tap on touch screens.")]
        public bool threeFingerTap = true;

        [Tooltip("Rescan for ScriptableObjects every time the overlay opens, so new assets always appear.")]
        public bool autoRefreshOnOpen = true;
        [Tooltip("When Play Mode ends, restore every asset that was changed but not saved.")]
        public bool restoreOnClose = true;
        [Tooltip("Make the overlay semi-transparent while the mouse is not over it.")]
        public bool fadeWhenIdle = true;

        [Range(0.5f, 2f)] public float uiScale = 1f;
        public LiveDataDensity density = LiveDataDensity.Comfortable;
        [Tooltip("Larger controls for fingers. Auto switches it on for phones and tablets.")]
        public LiveDataTouchMode touchMode = LiveDataTouchMode.Auto;
        [Tooltip("Where the overlay opens. It can be changed from the overlay's title bar at any time.")]
        public LiveDataDock dock = LiveDataDock.Floating;

        [Tooltip("ScriptableObjects whose namespace starts with any of these are left out of the list - use it for " +
                 "third-party plugin settings. Matches whole segments: \"DG.Tweening\" hides DG.Tweening.Core, " +
                 "not DG.TweeningExtras.")]
        public string[] hiddenNamespaces = (string[])DefaultHiddenNamespaces.Clone();

        [Tooltip("The overlay only opens in Development Builds. Untick to allow it in release builds too - anyone " +
                 "who can press the toggle key can then edit your game's data.")]
        public bool developmentBuildsOnly = true;
        [Tooltip("Add every ScriptableObject to builds so they can be edited even if nothing has loaded them yet.")]
        public bool includeAllScriptableObjectsInBuild = false;
        [Tooltip("Only add that catalog to Development Builds.")]
        public bool catalogDevelopmentBuildsOnly = true;

        [Tooltip("In builds, show testers only the types ticked below. Everything else stays out of the overlay.")]
        public bool testerLayout = false;
        [Tooltip("Full names of the ScriptableObject types testers see when Tester Layout is on.")]
        public List<string> testerTypes = new List<string>();
        [Tooltip("Ask for a PIN before the overlay opens in a build.")]
        public bool requirePin = false;
        [HideInInspector] public string pinHash = "";
        [Tooltip("A profile to apply when a build starts, e.g. for an A/B test. Leave empty for none.")]
        public string startupProfile = "";

        // Balance Board formula columns (Pro), edited from the board itself.
        [HideInInspector] public List<LiveDataFormula> formulas = new List<LiveDataFormula>();
        // Profiles (Pro): named balance variants, shared with the team and included in builds.
        [HideInInspector] public List<LiveDataProfileData> profiles = new List<LiveDataProfileData>();

        /// <summary>The stored form of a PIN. Salted and hashed, so the PIN is not a readable string in the build.</summary>
        public static string HashPin(string pin)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes("TuneKitLiveData:" + (pin ?? "").Trim()));
                return Convert.ToBase64String(bytes);
            }
        }

        private static LiveDataSettings _active;
        private static bool _probed;

        /// <summary>The project's settings asset, or null if it has not been created yet.</summary>
        public static LiveDataSettings Active
        {
            get
            {
                if (_active == null && !_probed)
                {
                    _active = Resources.Load<LiveDataSettings>(ResourceName);
                    _probed = true;
                }
                return _active;
            }
        }

        /// <summary>Forgets the cached asset, e.g. after it was created or deleted.</summary>
        public static void ClearCache()
        {
            _active = null;
            _probed = false;
        }

#if UNITY_EDITOR
        /// <summary>
        /// The settings asset, created on first use. <paramref name="migrateFrom"/> is an overlay
        /// whose 1.x per-component settings should carry over; if null, the first overlay found in the
        /// open scenes is used.
        /// </summary>
        public static LiveDataSettings GetOrCreate(LiveDataEditor migrateFrom = null)
        {
            var existing = UnityEditor.AssetDatabase.LoadAssetAtPath<LiveDataSettings>(AssetPath);
            if (existing != null) { _active = existing; _probed = true; return existing; }

            if (!UnityEditor.AssetDatabase.IsValidFolder(AssetFolder))
            {
                UnityEditor.AssetDatabase.CreateFolder("Assets/PaleFernStudio/TuneKit - LiveData", "Resources");
            }

            var created = CreateInstance<LiveDataSettings>();
            if (migrateFrom == null) migrateFrom = UnityEngine.Object.FindFirstObjectByType<LiveDataEditor>(FindObjectsInactive.Include);
            if (migrateFrom != null) created.CopyFrom(new UnityEditor.SerializedObject(migrateFrom));
            created.MigrateOldBuildSettings();

            UnityEditor.AssetDatabase.CreateAsset(created, AssetPath);
            UnityEditor.AssetDatabase.SaveAssets();
            _active = created;
            _probed = true;
            return created;
        }

        // 1.x kept these on the overlay component. The field names are the same, which is what lets
        // this read them without knowing the component's type (the Pro-only field included).
        private void CopyFrom(UnityEditor.SerializedObject component)
        {
            var p = component.FindProperty("toggleKeyLegacy");
            if (p != null) toggleKeyLegacy = (KeyCode)p.intValue;
            p = component.FindProperty("toggleKeyNew"); if (p != null) toggleKeyNew = p.stringValue;
            p = component.FindProperty("threeFingerTap"); if (p != null) threeFingerTap = p.boolValue;
            p = component.FindProperty("autoRefreshOnOpen"); if (p != null) autoRefreshOnOpen = p.boolValue;
            p = component.FindProperty("restoreOnClose"); if (p != null) restoreOnClose = p.boolValue;
            p = component.FindProperty("uiScale"); if (p != null) uiScale = p.floatValue;
            p = component.FindProperty("developmentBuildsOnly"); if (p != null) developmentBuildsOnly = p.boolValue;
            p = component.FindProperty("hiddenNamespaces");
            if (p != null && p.isArray)
            {
                hiddenNamespaces = new string[p.arraySize];
                for (int i = 0; i < p.arraySize; i++) hiddenNamespaces[i] = p.GetArrayElementAtIndex(i).stringValue;
            }
        }

        // 1.x (Pro) opted into the build catalog by creating a separate LiveDataBuildSettings asset.
        private void MigrateOldBuildSettings()
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:LiveDataBuildSettings");
            if (guids.Length == 0) return;
            var old = UnityEditor.AssetDatabase.LoadMainAssetAtPath(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]));
            if (old == null) return;
            var so = new UnityEditor.SerializedObject(old);
            var p = so.FindProperty("includeAllScriptableObjectsInBuild");
            includeAllScriptableObjectsInBuild = p == null || p.boolValue; // the asset's existence was the opt-in
            p = so.FindProperty("developmentBuildsOnly"); if (p != null) catalogDevelopmentBuildsOnly = p.boolValue;
        }
#endif
    }
}
