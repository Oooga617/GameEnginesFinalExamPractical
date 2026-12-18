// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LiveData.Core.Reflection;
using UnityEngine;

namespace LiveData.Core.Model
{
    /// <summary>
    /// A playtest session: what a tester changed, when, and what they noted along the way, in one
    /// file (<c>.ldsession</c>). Recording is Pro; reading a session is in both editions.
    /// </summary>
    /// <remarks>
    /// Each changed field carries its value in the build (<see cref="Value.original"/>) and the
    /// tester's final value, so merging can tell a clean change from a conflict with work done in the
    /// project since. Values are the same invariant text <see cref="ValueCodec"/> uses; references to
    /// other assets are stored as <c>obj:id|name|type</c> so they mean something on another computer.
    /// Screenshots are JPEG, base64, inside the file - one file is easier to send than a folder.
    /// </remarks>
    [Serializable]
    public sealed class LiveDataSession
    {
        public const string Extension = "ldsession";
        public const string Format = "tunekit-livedata-session";

        public string format = Format;
        public int version = 1;
        public string tester = "";
        public string product = "";
        public string buildVersion = "";
        public string platform = "";
        public string started = "";
        public string ended = "";
        public float duration;
        public List<Asset> assets = new List<Asset>();
        public List<Activity> activity = new List<Activity>();
        public List<Note> notes = new List<Note>();

        [Serializable]
        public sealed class Asset
        {
            public string id;
            public string name;
            public string type;
            public List<Value> values = new List<Value>();
        }

        [Serializable]
        public sealed class Value
        {
            public string path;
            public string label;
            /// <summary>The value in the build, before the tester changed it.</summary>
            public string original;
            /// <summary>The tester's value when the session was saved.</summary>
            public string final;
        }

        [Serializable]
        public sealed class Activity
        {
            public float time;
            public string scene;
            public string asset;
            public string label;
            public string before;
            public string after;
        }

        [Serializable]
        public sealed class Note
        {
            public float time;
            public string scene;
            public string text;
            /// <summary>Base64 JPEG, or empty.</summary>
            public string screenshot;
            public int width;
            public int height;
        }

        /// <summary>How many field values the tester changed.</summary>
        public int ChangeCount
        {
            get
            {
                int n = 0;
                foreach (var a in assets) n += a.values.Count;
                return n;
            }
        }

        public string ToJson() { return JsonUtility.ToJson(this, false); }

        public static bool TryRead(string text, out LiveDataSession session, out string error)
        {
            session = null;
            error = null;
            if (string.IsNullOrEmpty(text)) { error = "The file is empty."; return false; }
            try
            {
                session = JsonUtility.FromJson<LiveDataSession>(text);
            }
            catch (Exception ex)
            {
                error = "Not a session file (" + ex.Message + ").";
                return false;
            }
            if (session == null || session.format != Format)
            {
                error = "Not a TuneKit LiveData session file.";
                session = null;
                return false;
            }
            if (session.assets == null) session.assets = new List<Asset>();
            if (session.activity == null) session.activity = new List<Activity>();
            if (session.notes == null) session.notes = new List<Note>();
            return true;
        }

        /// <summary>"12:05" for a number of seconds.</summary>
        public static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return s >= 3600 ? (s / 3600) + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00")
                             : (s / 60) + ":" + (s % 60).ToString("00");
        }

        // --- references ---------------------------------------------------------------------------

        /// <summary>
        /// Rewrites a <see cref="ValueCodec"/> text so a reference to another asset survives leaving
        /// this process: <c>ref:instanceID</c> becomes <c>obj:id|name|type</c>.
        /// </summary>
        public static string Portable(string text)
        {
            if (text == null || !text.StartsWith("ref:", StringComparison.Ordinal)) return text;
            int id;
            if (!int.TryParse(text.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return "null";
            var obj = ValueCodec.ObjectFromId(id);
            if (obj == null) return "null";
            string assetId = null;
            var so = obj as ScriptableObject;
            if (so != null) assetId = LiveDataAssetId.Of(so);
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(assetId)) assetId = LiveDataAssetId.FromAssetDatabase(obj);
#endif
            return "obj:" + (assetId ?? "") + "|" + Escape(obj.name) + "|" + obj.GetType().FullName;
        }

        /// <summary>Splits an <c>obj:</c> text into its id, name and type name.</summary>
        public static bool TryParseObject(string text, out string id, out string name, out string typeName)
        {
            id = name = typeName = null;
            if (text == null || !text.StartsWith("obj:", StringComparison.Ordinal)) return false;
            string[] parts = text.Substring(4).Split('|');
            if (parts.Length < 3) return false;
            id = parts[0];
            name = Unescape(parts[1]);
            typeName = parts[2];
            return true;
        }

        /// <summary>A value as a person reads it: references by name.</summary>
        public static string Readable(string text)
        {
            if (text == null) return "";
            string id, name, type;
            if (TryParseObject(text, out id, out name, out type)) return name;
            if (text == "null") return "None";
            if (text.StartsWith("curve:", StringComparison.Ordinal)) return "(curve)";
            return text.Replace(";", "; ");
        }

        /// <summary>A readable label for a serialized path: <c>waves.Array.data[2].count</c> → "Waves [2] · Count".</summary>
        public static string LabelFor(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var sb = new StringBuilder();
            string[] parts = path.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p == "Array" && i + 1 < parts.Length)
                {
                    string next = parts[++i];
                    if (next == "size") sb.Append(" (count)");
                    else sb.Append(' ').Append(next.Replace("data", ""));
                    continue;
                }
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(ReflectionEngine.NicifyVariableName(p));
            }
            return sb.ToString();
        }

        private static string Escape(string s) { return (s ?? "").Replace("%", "%25").Replace("|", "%7C"); }
        private static string Unescape(string s) { return (s ?? "").Replace("%7C", "|").Replace("%25", "%"); }
    }
}
