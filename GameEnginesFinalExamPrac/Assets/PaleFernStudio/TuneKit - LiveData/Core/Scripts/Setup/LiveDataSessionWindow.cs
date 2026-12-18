// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LiveData.Core.Model;
using UnityEditor;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core.Setup
{
    /// <summary>
    /// Opens playtest session files (<c>.ldsession</c>) and shows what the tester changed - with the
    /// value in the build, the tester's value and the value in your project now - their notes with
    /// screenshots, and the timeline. Merging the changes in is Pro.
    /// </summary>
    public partial class LiveDataSessionWindow : EditorWindow
    {
        private const string LastFolderPref = "TuneKitLiveData.SessionFolder";
        private const float SideW = 230f, StatusH = 44f;
        private static readonly GUIContent CCloseSession = new GUIContent("", "Close this session (the file stays)");

        private sealed class Loaded
        {
            public string Path;
            public LiveDataSession Session;
            public string Title;
            public string Subtitle;
            public string Short;          // the sidebar has room for less
            public readonly List<Texture2D> Shots = new List<Texture2D>();
        }

        [NonSerialized] private readonly List<Loaded> _sessions = new List<Loaded>();
        [SerializeField] private List<string> _paths = new List<string>();
        [NonSerialized] private int _selected;
        [NonSerialized] private int _tab;
        [NonSerialized] private Vector2 _scroll, _sideScroll;
        [NonSerialized] private Texture2D _zoom;
        [NonSerialized] private string _message;
        [NonSerialized] private string _cardTitle, _cardBody;
        private LiveDataIconSet _icons;

        /// <summary>Merging (Pro): builds the three-way review of the given sessions.</summary>
        partial void MergeSessions(List<LiveDataSession> sessions);

        [MenuItem("Window/TuneKit LiveData/Playtest Sessions", false, 2002)]
        public static void Open()
        {
            var w = GetWindow<LiveDataSessionWindow>(false, "Playtest Sessions", true);
            w.minSize = new Vector2(760, 420);
            w.Show();
        }

        /// <summary>Opens the window with a session file loaded.</summary>
        public static void OpenFile(string path)
        {
            Open();
            var w = GetWindow<LiveDataSessionWindow>();
            w.Load(path);
        }

        private void OnEnable()
        {
            _icons = new LiveDataIconSet();
            wantsMouseMove = true;
            var paths = new List<string>(_paths);
            _paths.Clear();
            foreach (var p in paths) Load(p);
        }

        private void OnDisable()
        {
            if (_icons != null) _icons.Dispose();
            foreach (var l in _sessions) foreach (var t in l.Shots) if (t != null) DestroyImmediate(t);
        }

        private void Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            for (int i = 0; i < _sessions.Count; i++)
            {
                if (_sessions[i].Path == path) { _selected = i; return; }
            }
            LiveDataSession session;
            string error;
            if (!LiveDataSession.TryRead(File.ReadAllText(path), out session, out error))
            {
                _message = Path.GetFileName(path) + ": " + error;
                return;
            }
            var loaded = new Loaded { Path = path, Session = session };
            loaded.Title = string.IsNullOrEmpty(session.tester) ? Path.GetFileNameWithoutExtension(path) : session.tester;
            DateTime when;
            string date = DateTime.TryParse(session.started, null, System.Globalization.DateTimeStyles.RoundtripKind, out when)
                ? when.ToLocalTime().ToString("d MMM yyyy, HH:mm") : "";
            string changes = session.ChangeCount + (session.ChangeCount == 1 ? " change" : " changes");
            string notes = session.notes.Count + (session.notes.Count == 1 ? " note" : " notes");
            loaded.Subtitle = date + (session.duration > 0 ? " · " + LiveDataSession.Clock(session.duration) : "") +
                              " · " + changes + " · " + notes;
            string day = DateTime.TryParse(session.started, null, System.Globalization.DateTimeStyles.RoundtripKind, out when)
                ? when.ToLocalTime().ToString("d MMM, HH:mm") + " · " : "";
            loaded.Short = day + changes;
            foreach (var n in session.notes) loaded.Shots.Add(Decode(n.screenshot));
            _sessions.Add(loaded);
            _paths.Add(path);
            _selected = _sessions.Count - 1;
            _message = null;
            Repaint();
        }

        // Decoding JPEG goes through reflection for the same reason encoding does: the Image
        // Conversion module can be switched off in a project.
        private static MethodInfo _loadImage;
        private static Texture2D Decode(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            if (_loadImage == null)
            {
                var type = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
                if (type != null) _loadImage = type.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                if (_loadImage == null) return null;
            }
            try
            {
                var tex = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
                _loadImage.Invoke(null, new object[] { tex, Convert.FromBase64String(base64) });
                return tex;
            }
            catch (Exception) { return null; }
        }

        // -----------------------------------------------------------------------------------------

        private void OnGUI()
        {
            BoardStyles.Ensure();
            Event e = Event.current;
            Rect all = new Rect(0, 0, position.width, position.height);
            GUI.DrawTexture(all, BoardStyles.Tex(T.Bg1));

            bool card = !string.IsNullOrEmpty(_cardTitle);
            Rect cardRect = new Rect(all.center.x - 190, all.center.y - 90, 380, 180);
            var mouse = e.mousePosition;
            if ((card || _zoom != null) && e.type == EventType.MouseDown && (!card || !cardRect.Contains(mouse)))
            {
                _cardTitle = null;
                _zoom = null;
                e.Use();
            }
            if (card && cardRect.Contains(mouse) && e.type != EventType.Repaint && e.type != EventType.Layout) e.mousePosition = new Vector2(-9999, -9999);

            DrawSide(new Rect(0, 0, SideW, position.height));
            GUI.DrawTexture(new Rect(SideW, 0, 1, position.height), BoardStyles.Tex(T.Line));
            Rect main = new Rect(SideW + 1, 0, position.width - SideW - 1, position.height - StatusH);
            if (_sessions.Count == 0) DrawEmpty(main);
            else DrawSession(main, _sessions[Mathf.Clamp(_selected, 0, _sessions.Count - 1)]);
            DrawStatus(new Rect(SideW + 1, position.height - StatusH, position.width - SideW - 1, StatusH));

            e.mousePosition = mouse;
            if (_zoom != null)
            {
                GUI.DrawTexture(all, BoardStyles.Tex(new Color(0, 0, 0, 0.8f)));
                float s = Mathf.Min((all.width - 40) / _zoom.width, (all.height - 40) / _zoom.height, 2f);
                GUI.DrawTexture(new Rect(all.center.x - _zoom.width * s / 2, all.center.y - _zoom.height * s / 2, _zoom.width * s, _zoom.height * s), _zoom);
            }
            if (card) DrawCard(cardRect);
            if (e.type == EventType.MouseMove) Repaint();
        }

        private void Icon(Rect r, string name, Color tint)
        {
            if (Event.current.type != EventType.Repaint || _icons == null) return;
            var old = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(r, _icons.Get(name));
            GUI.color = old;
        }

        private static bool Button(Rect r, string label, bool accent)
        {
            bool clicked = GUI.Button(r, GUIContent.none, accent ? BoardStyles.Accent : BoardStyles.Ghost);
            GUI.Label(r, label, accent ? BoardStyles.AccentText : BoardStyles.AccentTextDim);
            return clicked;
        }

        private void DrawSide(Rect r)
        {
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.Label(new Rect(r.x + 12, r.y + 10, r.width - 20, 20), "SESSIONS", BoardStyles.Header);
            if (Button(new Rect(r.x + 10, r.y + 36, r.width - 20, 28), "Open a session file…", true))
            {
                string folder = EditorPrefs.GetString(LastFolderPref, "");
                string path = EditorUtility.OpenFilePanel("Open a playtest session", folder, LiveDataSession.Extension);
                if (!string.IsNullOrEmpty(path))
                {
                    EditorPrefs.SetString(LastFolderPref, Path.GetDirectoryName(path));
                    Load(path);
                }
            }

            const float rowH = 46f;
            Rect list = new Rect(r.x, r.y + 74, r.width, r.height - 74);
            _sideScroll = GUI.BeginScrollView(list, _sideScroll, new Rect(0, 0, list.width - 14, _sessions.Count * rowH), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            Event e = Event.current;
            for (int i = 0; i < _sessions.Count; i++)
            {
                Rect row = new Rect(0, i * rowH, list.width, rowH);
                if (i == _selected)
                {
                    GUI.DrawTexture(row, BoardStyles.Tex(T.AccentSoft));
                    GUI.DrawTexture(new Rect(row.x, row.y + 6, 3, row.height - 12), BoardStyles.Tex(T.Accent));
                }
                Icon(new Rect(row.x + 12, row.y + 9, 12, 12), "user", T.Text2);
                GUI.Label(new Rect(row.x + 30, row.y + 4, row.width - 60, 20), _sessions[i].Title, BoardStyles.Name);
                GUI.Label(new Rect(row.x + 12, row.y + 24, row.width - 24, 16), _sessions[i].Short, BoardStyles.Sub);
                // A red x, on the hovered row. It was a "×" in a padded cell style, clipped to half a
                // glyph that read as ">".
                Rect close = new Rect(row.xMax - 34, row.y + 8, 22, 22);
                bool rowHover = row.Contains(e.mousePosition);
                if (rowHover)
                {
                    bool overClose = close.Contains(e.mousePosition);
                    if (overClose) GUI.DrawTexture(close, BoardStyles.Tex(new Color(T.Danger.r, T.Danger.g, T.Danger.b, 0.18f)));
                    Icon(new Rect(close.x + 5, close.y + 5, 12, 12), "close", overClose ? T.Danger : new Color(T.Danger.r, T.Danger.g, T.Danger.b, 0.75f));
                }
                if (rowHover && GUI.Button(close, CCloseSession, GUIStyle.none))
                {
                    _paths.Remove(_sessions[i].Path);
                    _sessions.RemoveAt(i);
                    _selected = Mathf.Clamp(_selected, 0, Mathf.Max(0, _sessions.Count - 1));
                    break;
                }
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition)) { _selected = i; e.Use(); }
            }
            GUI.EndScrollView();
        }

        private void DrawEmpty(Rect r)
        {
            Icon(new Rect(r.center.x - 20, r.y + 90, 40, 40), "record", T.Text3);
            GUI.Label(new Rect(r.x + 40, r.y + 140, r.width - 80, 24), "No session open", BoardStyles.Title);
            GUI.Label(new Rect(r.x + 40, r.y + 168, r.width - 80, 80),
                      "A playtest session is one file a tester saves from the overlay's session view: what they changed, " +
                      "with notes and screenshots. Open one to see it here. The demo has one in Demo/Balance.", BoardStyles.Body);
        }

        private readonly string[] _tabs = { "Changes", "Notes", "Timeline" };

        private void DrawSession(Rect r, Loaded l)
        {
            var s = l.Session;
            Icon(new Rect(r.x + 14, r.y + 16, 16, 16), "record", T.Accent);
            GUI.Label(new Rect(r.x + 38, r.y + 6, r.width - 60, 22), l.Title + "'s playtest", BoardStyles.Title);
            string build = (string.IsNullOrEmpty(s.product) ? "" : s.product + " ") + (string.IsNullOrEmpty(s.buildVersion) ? "" : s.buildVersion) +
                           (string.IsNullOrEmpty(s.platform) ? "" : " · " + s.platform);
            GUI.Label(new Rect(r.x + 38, r.y + 26, r.width - 60, 16), build + " · " + l.Subtitle, BoardStyles.Sub);

            // Tabs
            float x = r.x + 12;
            Rect tabs = new Rect(r.x, r.y + 48, r.width, 30);
            GUI.DrawTexture(new Rect(r.x, tabs.yMax - 1, r.width, 1), BoardStyles.Tex(T.Line));
            for (int i = 0; i < _tabs.Length; i++)
            {
                string label = i == 1 ? "Notes (" + s.notes.Count + ")" : i == 0 ? "Changes (" + s.ChangeCount + ")" : _tabs[i];
                float w = BoardStyles.GhostText.CalcSize(new GUIContent(label)).x + 20;
                Rect t = new Rect(x, tabs.y, w, tabs.height);
                if (GUI.Button(t, GUIContent.none, GUIStyle.none)) { _tab = i; _scroll = Vector2.zero; }
                GUI.Label(t, label, _tab == i ? BoardStyles.AccentTextDim : BoardStyles.CellDim);
                if (_tab == i) GUI.DrawTexture(new Rect(t.x + 6, t.yMax - 2, t.width - 12, 2), BoardStyles.Tex(T.Accent));
                x += w + 4;
            }

            Rect body = new Rect(r.x, tabs.yMax, r.width, r.yMax - tabs.yMax);
            if (_tab == 0) DrawChanges(body, s);
            else if (_tab == 1) DrawNotes(body, l);
            else DrawTimeline(body, s);
        }

        private readonly Dictionary<LiveDataSession.Asset, ScriptableObject> _resolved = new Dictionary<LiveDataSession.Asset, ScriptableObject>();

        private ScriptableObject Resolve(LiveDataSession.Asset a)
        {
            ScriptableObject so;
            if (!_resolved.TryGetValue(a, out so) || (so == null && !ReferenceEquals(so, null)))
            {
                so = LiveDataSessionUtil.ResolveAsset(a.id, a.name, a.type);
                _resolved[a] = so;
            }
            return so;
        }

        private void DrawChanges(Rect r, LiveDataSession s)
        {
            const float rowH = 24f;
            float rows = 1;
            foreach (var a in s.assets) rows += 1 + a.values.Count;
            float w = r.width - 16;
            float labelW = Mathf.Clamp(w * 0.3f, 140, 260), colW = (w - labelW - 110) / 3f;

            GUI.DrawTexture(new Rect(r.x, r.y, r.width, rowH), BoardStyles.Tex(T.Bg0));
            GUI.Label(new Rect(r.x + 12, r.y, labelW, rowH), "Field", BoardStyles.Header);
            GUI.Label(new Rect(r.x + labelW, r.y, colW, rowH), "In the build", BoardStyles.Header);
            GUI.Label(new Rect(r.x + labelW + colW, r.y, colW, rowH), "Tester's value", BoardStyles.Header);
            GUI.Label(new Rect(r.x + labelW + colW * 2, r.y, colW, rowH), "Your project now", BoardStyles.Header);

            Rect list = new Rect(r.x, r.y + rowH, r.width, r.height - rowH);
            _scroll = GUI.BeginScrollView(list, _scroll, new Rect(0, 0, w, rows * rowH), false, false);
            float y = 0;
            if (s.assets.Count == 0) GUI.Label(new Rect(12, 8, w, 24), "The tester did not change any values.", BoardStyles.Hint);
            foreach (var a in s.assets)
            {
                var so = Resolve(a);
                GUI.DrawTexture(new Rect(0, y, w, rowH), BoardStyles.Tex(T.Bg2));
                GUI.Label(new Rect(12, y, w - 24, rowH), a.name + (so == null ? "   (not found in this project)" : ""), so == null ? BoardStyles.Warn : BoardStyles.Name);
                y += rowH;
                foreach (var v in a.values)
                {
                    string now = so != null ? LiveDataSessionUtil.ProjectValue(so, v.path) : null;
                    GUI.Label(new Rect(24, y, labelW - 24, rowH), v.label, BoardStyles.Cell);
                    GUI.Label(new Rect(labelW, y, colW, rowH), LiveDataSession.Readable(v.original), BoardStyles.CellDim);
                    GUI.Label(new Rect(labelW + colW, y, colW, rowH), LiveDataSession.Readable(v.final), BoardStyles.Name);
                    string status = null;
                    Color chip = T.Text3;
                    if (now == null) { status = "–"; }
                    else if (now == v.final) { status = "already in project"; chip = T.Accent; }
                    else if (now != v.original) { status = "changed since the build"; chip = T.Changed; }
                    GUI.Label(new Rect(labelW + colW * 2, y, colW, rowH), now != null ? LiveDataSession.Readable(now) : "", BoardStyles.CellDim);
                    if (status != null)
                    {
                        var old = GUI.color;
                        GUI.color = chip;
                        GUI.Label(new Rect(w - 170, y, 160, rowH), status, BoardStyles.Count);
                        GUI.color = old;
                    }
                    y += rowH;
                }
            }
            GUI.EndScrollView();
        }

        private void DrawNotes(Rect r, Loaded l)
        {
            var s = l.Session;
            float w = r.width - 32;
            float y = 0;
            var heights = new float[s.notes.Count];
            for (int i = 0; i < s.notes.Count; i++)
            {
                float textH = BoardStyles.Body.CalcHeight(new GUIContent(s.notes[i].text), w - 20) + 30;
                var shot = l.Shots[i];
                float shotH = shot != null ? Mathf.Min(360f / shot.width, 1f) * shot.height + 12 : 0;
                heights[i] = textH + shotH + 12;
                y += heights[i];
            }
            _scroll = GUI.BeginScrollView(r, _scroll, new Rect(0, 0, r.width - 16, y + 12), false, false);
            if (s.notes.Count == 0) GUI.Label(new Rect(16, 12, w, 24), "No notes in this session.", BoardStyles.Hint);
            y = 12;
            Event e = Event.current;
            for (int i = 0; i < s.notes.Count; i++)
            {
                var n = s.notes[i];
                Rect card = new Rect(16, y, w, heights[i] - 12);
                GUI.DrawTexture(card, BoardStyles.Tex(T.Bg2));
                Icon(new Rect(card.x + 10, card.y + 10, 12, 12), l.Shots[i] != null ? "camera" : "note", T.Accent);
                GUI.Label(new Rect(card.x + 28, card.y + 4, card.width - 40, 22),
                          LiveDataSession.Clock(n.time) + (string.IsNullOrEmpty(n.scene) ? "" : " · " + n.scene), BoardStyles.Sub);
                float th = BoardStyles.Body.CalcHeight(new GUIContent(n.text), card.width - 20);
                GUI.Label(new Rect(card.x + 10, card.y + 26, card.width - 20, th), n.text, BoardStyles.Body);
                var shot = l.Shots[i];
                if (shot != null)
                {
                    float sc = Mathf.Min(360f / shot.width, 1f);
                    Rect img = new Rect(card.x + 10, card.y + 30 + th, shot.width * sc, shot.height * sc);
                    GUI.DrawTexture(img, shot);
                    if (e.type == EventType.MouseDown && img.Contains(e.mousePosition)) { _zoom = shot; e.Use(); }
                }
                y += heights[i];
            }
            GUI.EndScrollView();
        }

        private void DrawTimeline(Rect r, LiveDataSession s)
        {
            const float rowH = 22f;
            int count = s.activity.Count + s.notes.Count;
            _scroll = GUI.BeginScrollView(r, _scroll, new Rect(0, 0, r.width - 16, count * rowH + 16), false, false);
            float y = 8;
            int ai = 0, ni = 0;
            while (ai < s.activity.Count || ni < s.notes.Count)
            {
                bool note = ni < s.notes.Count && (ai >= s.activity.Count || s.notes[ni].time <= s.activity[ai].time);
                if (note)
                {
                    var n = s.notes[ni++];
                    Icon(new Rect(16, y + 5, 12, 12), "note", T.Accent);
                    GUI.Label(new Rect(34, y, 60, rowH), LiveDataSession.Clock(n.time), BoardStyles.Sub);
                    GUI.Label(new Rect(90, y, r.width - 120, rowH), n.text, BoardStyles.Cell);
                }
                else
                {
                    var a = s.activity[ai++];
                    Icon(new Rect(18, y + 7, 8, 8), "dot", T.Changed);
                    GUI.Label(new Rect(34, y, 60, rowH), LiveDataSession.Clock(a.time), BoardStyles.Sub);
                    string text = a.asset + " · " + a.label + (a.before.Length > 0 || a.after.Length > 0 ? ": " + a.before + " → " + a.after : "");
                    GUI.Label(new Rect(90, y, r.width - 120, rowH), text, BoardStyles.CellDim);
                }
                y += rowH;
            }
            GUI.EndScrollView();
        }

        private void DrawStatus(Rect r)
        {
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1), BoardStyles.Tex(T.Line));
            if (_message != null) GUI.Label(new Rect(r.x + 12, r.y, r.width - 320, r.height), _message, BoardStyles.WarnLeft);
            if (_sessions.Count == 0) return;

            var loaded = _sessions[Mathf.Clamp(_selected, 0, _sessions.Count - 1)];
            if (LiveDataEdition.IsPro)
            {
                Rect one = new Rect(r.xMax - 200, r.y + 8, 190, 28);
                if (Button(one, "Merge into project…", true)) MergeSessions(new List<LiveDataSession> { loaded.Session });
                if (_sessions.Count > 1)
                {
                    Rect all = new Rect(one.x - 196, one.y, 190, 28);
                    if (Button(all, "Merge all " + _sessions.Count + " sessions…", false))
                    {
                        var list = new List<LiveDataSession>();
                        foreach (var l in _sessions) list.Add(l.Session);
                        MergeSessions(list);
                    }
                }
            }
            else
            {
                Rect locked = new Rect(r.xMax - 220, r.y + 8, 210, 28);
                if (GUI.Button(locked, GUIContent.none, BoardStyles.Ghost)) { _cardTitle = MergeCardTitle; _cardBody = MergeCardBody; }
                GUI.Label(new Rect(locked.x + 14, locked.y, 150, locked.height), "Merge into project…", BoardStyles.GhostText);
                GUI.Label(new Rect(locked.xMax - 40, locked.y + 7, 30, 14), "PRO", BoardStyles.ProPill);
            }
        }

        internal const string MergeCardTitle = "Bring a tester's changes into your project";
        internal const string MergeCardBody =
            "Review & Merge: see every change beside your project's current value, with conflicts marked where the project " +
            "moved on since the build. Tick what to keep - from one session or several - and apply it as one undo step, " +
            "with a summary ready for your commit message.";

        private void DrawCard(Rect r)
        {
            GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), BoardStyles.Tex(T.Line));
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3), BoardStyles.Tex(T.Pro));
            Icon(new Rect(r.x + 16, r.y + 20, 16, 16), "crown", T.Pro);
            GUI.Label(new Rect(r.x + 40, r.y + 16, r.width - 56, 24), _cardTitle, BoardStyles.Title);
            GUI.Label(new Rect(r.x + 16, r.y + 48, r.width - 32, 80), _cardBody, BoardStyles.Body);
            Rect see = new Rect(r.xMax - 176, r.yMax - 40, 160, 28);
            Rect later = new Rect(see.x - 96, see.y, 88, 28);
            if (Button(later, "Not now", false)) _cardTitle = null;
            if (Button(see, "See Pro in the store", true))
            {
                _cardTitle = null;
                Application.OpenURL(LiveDataEditor.ProStoreUrl);   // only ever on a click
            }
        }
    }

    /// <summary>Finding a session's assets and values in this project.</summary>
    internal static class LiveDataSessionUtil
    {
        /// <summary>The project asset a session (or profile) entry refers to: by id first, then by type and name.</summary>
        public static ScriptableObject ResolveAsset(string id, string name, string typeName)
        {
            var byId = ObjectById(id) as ScriptableObject;
            if (byId != null) return byId;
            Type type = FindType(typeName);
            return FindByName(name, type ?? typeof(ScriptableObject)) as ScriptableObject;
        }

        /// <summary>An object from an <c>obj:id|name|type</c> text.</summary>
        public static UnityEngine.Object ResolveObject(string text)
        {
            string id, name, typeName;
            if (!LiveDataSession.TryParseObject(text, out id, out name, out typeName)) return null;
            var byId = ObjectById(id);
            if (byId != null) return byId;
            return FindByName(name, FindType(typeName) ?? typeof(UnityEngine.Object));
        }

        private static UnityEngine.Object ObjectById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string guid = id;
            long local = 0;
            int colon = id.IndexOf(':');
            if (colon > 0)
            {
                guid = id.Substring(0, colon);
                long.TryParse(id.Substring(colon + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out local);
            }
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) return null;
            if (local == 0) return AssetDatabase.LoadMainAssetAtPath(path);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                string g;
                long l;
                if (o != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out g, out l) && l == local) return o;
            }
            return null;
        }

        private static UnityEngine.Object FindByName(string name, Type type)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string filter = name + " t:" + (typeof(GameObject).IsAssignableFrom(type) || typeof(Component).IsAssignableFrom(type) ? "Prefab" : type.Name);
            foreach (string guid in AssetDatabase.FindAssets(filter))
            {
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                {
                    if (o == null || o.name != name) continue;
                    if (type.IsInstanceOfType(o)) return o;
                    var go = o as GameObject;
                    if (go != null && typeof(Component).IsAssignableFrom(type))
                    {
                        var c = go.GetComponent(type);
                        if (c != null) return c;
                    }
                }
            }
            return null;
        }

        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>();

        public static Type FindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            Type t;
            if (Types.TryGetValue(fullName, out t)) return t;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType(fullName);
                if (t != null) break;
            }
            Types[fullName] = t;
            return t;
        }

        /// <summary>The field's value in the project, in the session's portable text form; null if it has no such field.</summary>
        public static string ProjectValue(ScriptableObject so, string path)
        {
            object value;
            Type type;
            if (so == null || !ValueWalker.TryGet(so, path, out value, out type)) return null;
            if (path.EndsWith(".Array.size", StringComparison.Ordinal)) return ValueCodec.Format(value);
            return LiveDataSession.Portable(ValueCodec.Format(value));
        }

        /// <summary>Turns a session value back into a value of <paramref name="type"/>.</summary>
        public static bool TryParse(string text, Type type, out object value)
        {
            value = null;
            if (text != null && text.StartsWith("obj:", StringComparison.Ordinal))
            {
                value = ResolveObject(text);
                return value != null;
            }
            return ValueCodec.TryParse(text, type, out value);
        }
    }
}
#endif
