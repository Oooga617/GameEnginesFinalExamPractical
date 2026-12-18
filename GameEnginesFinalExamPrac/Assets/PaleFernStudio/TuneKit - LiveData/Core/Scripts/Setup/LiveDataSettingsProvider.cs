// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core.Setup
{
    /// <summary>Project Settings &gt; TuneKit LiveData.</summary>
    internal static class LiveDataSettingsProvider
    {
        public const string Path = "Project/TuneKit LiveData";

        private static GUIStyle _section, _pill, _note;

        [CustomEditor(typeof(LiveDataSettings))]
        private class SettingsInspector : Editor
        {
            public override void OnInspectorGUI()
            {
                EditorGUIUtility.labelWidth = 230;
                DrawSettings(serializedObject);
            }
        }

        [SettingsProvider]
        private static SettingsProvider Create()
        {
            SerializedObject serialized = null;
            return new SettingsProvider(Path, SettingsScope.Project)
            {
                label = "TuneKit LiveData",
                keywords = new HashSet<string>(new[]
                {
                    "LiveData", "TuneKit", "overlay", "F12", "ScriptableObject", "namespace", "build", "catalog", "touch"
                }),
                guiHandler = search =>
                {
                    if (serialized == null || serialized.targetObject == null)
                    {
                        serialized = new SerializedObject(LiveDataSettings.GetOrCreate());
                    }
                    EditorGUIUtility.labelWidth = 250;
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(10);
                    GUILayout.BeginVertical();
                    DrawSettings(serialized);
                    GUILayout.EndVertical();
                    GUILayout.Space(10);
                    GUILayout.EndHorizontal();
                }
            };
        }

        /// <summary>Draws the settings; shared by this page and the Hub.</summary>
        public static void DrawSettings(SerializedObject s)
        {
            InitStyles();
            s.Update();

            Section("OPENING THE OVERLAY");
            Prop(s, "toggleKeyLegacy", "Toggle key (Input Manager)");
            Prop(s, "toggleKeyNew", "Toggle key (Input System)");
            Prop(s, "threeFingerTap", "Three-finger tap on touch screens");

            Section("BEHAVIOUR");
            Prop(s, "autoRefreshOnOpen", "Rescan every time it opens");
            Prop(s, "restoreOnClose", "Put back unsaved changes after Play Mode");
            Prop(s, "fadeWhenIdle", "Fade while the mouse is elsewhere");

            Section("LOOK");
            Note("Starting values. Each person can change these from the overlay's view options; their choice is kept on their machine.");
            Prop(s, "uiScale", "Scale");
            Prop(s, "density", "Row density");
            Prop(s, "touchMode", "Touch mode");
            Prop(s, "dock", "Opens");

            Section("WHAT IS LISTED");
            Note("ScriptableObjects in these namespaces are left out - for third-party plugin settings. Your own " +
                 "namespaces are never hidden unless you add them here.");
            Prop(s, "hiddenNamespaces", "Hidden namespaces");

            bool pro = LiveDataEdition.IsPro;
            Section("STANDALONE BUILDS", true);
            if (!pro)
            {
                Note("These apply in Pro, which runs the overlay inside your builds so testers can tune them. Lite works in the editor.");
            }
            using (new EditorGUI.DisabledScope(!pro))
            {
                Prop(s, "developmentBuildsOnly", "Only in Development Builds");
                if (pro && !s.FindProperty("developmentBuildsOnly").boolValue)
                {
                    EditorGUILayout.HelpBox("Anyone who presses the toggle key in a release build can change your game's data.", MessageType.Warning);
                }
                Prop(s, "includeAllScriptableObjectsInBuild", "Include every asset in builds");
                using (new EditorGUI.DisabledScope(!s.FindProperty("includeAllScriptableObjectsInBuild").boolValue))
                {
                    Prop(s, "catalogDevelopmentBuildsOnly", "   ...only in Development Builds");
                }

                GUILayout.Space(8);
                Prop(s, "requirePin", "Ask for a PIN in builds");
                if (s.FindProperty("requirePin").boolValue) DrawPin(s);

                GUILayout.Space(4);
                Prop(s, "testerLayout", "Tester Layout: limit what testers see");
                if (s.FindProperty("testerLayout").boolValue) DrawTesterTypes(s);

                GUILayout.Space(4);
                DrawStartupProfile(s);
            }
            if (!pro)
            {
                GUILayout.Space(6);
                if (GUILayout.Button("Compare Lite and Pro", GUILayout.Width(180), GUILayout.Height(22)))
                {
                    LiveDataHub.Open("Pro");
                }
            }

            if (s.ApplyModifiedProperties()) LiveDataSettings.ClearCache();
            GUILayout.Space(12);
        }

        private static string _pinEntry = "";

        private static void DrawPin(SerializedObject s)
        {
            var hash = s.FindProperty("pinHash");
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(18);
            _pinEntry = EditorGUILayout.TextField(hash.stringValue.Length > 0 ? "Change the PIN" : "Set a PIN", _pinEntry);
            GUI.enabled = _pinEntry.Trim().Length >= 4;
            if (GUILayout.Button("Set", GUILayout.Width(50)))
            {
                hash.stringValue = LiveDataSettings.HashPin(_pinEntry);
                _pinEntry = "";
                GUI.FocusControl(null);
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            Note(hash.stringValue.Length > 0
                ? "A PIN is set. Testers enter it once per run before the overlay opens. It is stored hashed, not as text."
                : "Set a PIN of at least four digits, or the overlay opens without one.");
        }

        private static List<string> _typeNames;
        private static double _typesScanned;

        private static void DrawTesterTypes(SerializedObject s)
        {
            if (_typeNames == null || EditorApplication.timeSinceStartup - _typesScanned > 30)
            {
                _typesScanned = EditorApplication.timeSinceStartup;
                var set = new SortedSet<string>();
                foreach (var so in LiveDataScanner.FindUserScriptableObjects()) set.Add(so.GetType().FullName);
                _typeNames = new List<string>(set);
            }
            var list = s.FindProperty("testerTypes");
            var chosen = new HashSet<string>();
            for (int i = 0; i < list.arraySize; i++) chosen.Add(list.GetArrayElementAtIndex(i).stringValue);
            Note("In builds, testers see only the types ticked here. In the editor you always see everything.");
            foreach (string type in _typeNames)
            {
                int dot = type.LastIndexOf('.');
                bool on = chosen.Contains(type);
                bool now = EditorGUILayout.ToggleLeft("   " + (dot >= 0 ? type.Substring(dot + 1) : type), on);
                if (now == on) continue;
                if (now) { list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = type; }
                else
                {
                    for (int i = 0; i < list.arraySize; i++)
                    {
                        if (list.GetArrayElementAtIndex(i).stringValue == type) { list.DeleteArrayElementAtIndex(i); break; }
                    }
                }
            }
        }

        private static void DrawStartupProfile(SerializedObject s)
        {
            var names = new List<string> { "None" };
            var profiles = s.FindProperty("profiles");
            for (int i = 0; i < profiles.arraySize; i++) names.Add(profiles.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue);
            var startup = s.FindProperty("startupProfile");
            int index = Mathf.Max(0, names.IndexOf(startup.stringValue));
            int picked = EditorGUILayout.Popup(new GUIContent("Profile applied when a build starts", startup.tooltip), index, names.ToArray());
            if (picked != index) startup.stringValue = picked == 0 ? "" : names[picked];
            if (profiles.arraySize == 0) Note("Profiles are saved from the Balance Board (Profiles > Save this table as a profile).");
        }

        private static void Prop(SerializedObject s, string name, string label)
        {
            var p = s.FindProperty(name);
            if (p == null) return;
            EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
        }

        private static void Section(string title, bool pro = false)
        {
            GUILayout.Space(14);
            GUILayout.BeginHorizontal();
            GUILayout.Label(title, _section);
            if (pro)
            {
                GUILayout.Space(6);
                GUILayout.Label("PRO", _pill);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Rect r = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? T.Line : new Color(0, 0, 0, 0.15f));
            GUILayout.Space(4);
        }

        private static void Note(string text)
        {
            GUILayout.Label(text, _note);
        }

        private static void InitStyles()
        {
            if (_section != null) return;
            _section = new GUIStyle(EditorStyles.boldLabel) { fontSize = 11 };
            _section.normal.textColor = EditorGUIUtility.isProSkin ? T.Text2 : new Color(0.25f, 0.25f, 0.25f);
            _pill = new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(6, 6, 1, 1),
                margin = new RectOffset(0, 0, 3, 0),
                fixedHeight = 15
            };
            var bg = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            bg.SetPixel(0, 0, T.Pro);
            bg.Apply();
            _pill.normal.background = bg;
            _pill.normal.textColor = T.ProText;
            _note = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { margin = new RectOffset(4, 4, 0, 6) };
        }
    }
}
#endif
