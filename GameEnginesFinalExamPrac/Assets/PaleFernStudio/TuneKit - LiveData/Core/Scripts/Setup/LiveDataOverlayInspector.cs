// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace LiveData.Core.Setup
{
    /// <summary>
    /// The overlay component's inspector. Settings are project-wide since 2.0, so the component
    /// itself only decides whether it outlives scene loads; until the settings page has been opened,
    /// its 1.x fields still apply and are shown, with a one-click move.
    /// </summary>
    [CustomEditor(typeof(LiveDataEditor))]
    internal class LiveDataOverlayInspector : Editor
    {
        private static readonly string[] LegacyFields =
        {
            "toggleKeyLegacy", "toggleKeyNew", "threeFingerTap", "autoRefreshOnOpen", "restoreOnClose", "uiScale",
            "hiddenNamespaces"
        };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(serializedObject.FindProperty("persistAcrossScenes"),
                new GUIContent("Keep across scene loads",
                    "One overlay in your first scene then covers the whole game. Only applies on a root GameObject."));

            GUILayout.Space(6);
            bool hasProjectSettings = AssetDatabase.LoadAssetAtPath<LiveDataSettings>(LiveDataSettings.AssetPath) != null;
            if (hasProjectSettings)
            {
                EditorGUILayout.HelpBox("Toggle key, what is listed, look and build options are in Project Settings > TuneKit LiveData.",
                    MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox("This overlay still uses its own settings from version 1. Moving them to the project-wide " +
                                        "page makes them apply to every overlay, in every scene.", MessageType.Info);
                foreach (string name in LegacyFields)
                {
                    var p = serializedObject.FindProperty(name);
                    if (p != null) EditorGUILayout.PropertyField(p, true);
                }
            }

            GUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(hasProjectSettings ? "Project Settings" : "Move to Project Settings", GUILayout.Height(22)))
            {
                serializedObject.ApplyModifiedProperties();
                LiveDataSettings.GetOrCreate((LiveDataEditor)target);
                SettingsService.OpenProjectSettings(LiveDataSettingsProvider.Path);
            }
            if (GUILayout.Button("Hub", GUILayout.Width(70), GUILayout.Height(22))) LiveDataHub.Open();
            EditorGUILayout.EndHorizontal();

            if (Application.isPlaying)
            {
                GUILayout.Space(4);
                if (GUILayout.Button(LiveDataEditor.IsVisible ? "Hide overlay" : "Show overlay", GUILayout.Height(22))) LiveDataEditor.Toggle();
            }

            serializedObject.ApplyModifiedProperties();
        }
    }
}
#endif
