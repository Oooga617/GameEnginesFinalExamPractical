// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Reflection;
using LiveData.Core.Model;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    /// <summary>One value in the Watch view: a field of an asset, or a [LiveDataWatch] member.</summary>
    internal sealed class WatchItem
    {
        public string Key;                 // persisted: "so:<assetId>|<path>"; members are rediscovered
        public string Label;
        public ScriptableObject Asset;
        public string Path;
        public UnityEngine.Object Owner;   // a [LiveDataWatch] member's object
        public MemberInfo Member;
        public bool Discovered;            // came from [LiveDataWatch], not pinned by hand
        public bool OnScreen;              // shown in the corner while the overlay is closed
        public string Text = "";
        public double Number = double.NaN;

        // Graph history (Pro): a ring buffer of samples, oldest first from Head.
        public float[] History;
        public int Count, Head;
        public float Min, Max;
    }

    // The Watch view (pin values and see them live, also on screen while the overlay is closed) and
    // the playtest-session hooks. Graphs, [LiveDataWatch] discovery and sessions are Pro and come in
    // through partial methods.
    public partial class LiveDataEditor
    {
        private readonly List<WatchItem> _watches = new List<WatchItem>();
        private bool _watchHud = true;
        private int _hudCorner;                                   // 0 top right, 1 top left, 2 bottom left, 3 bottom right
        private readonly HashSet<string> _pinnedMembers = new HashSet<string>();
        private static readonly string[] CornerNames = { "top right", "top left", "bottom left", "bottom right" };
        private static readonly GUIContent CPinWatch = new GUIContent("", "Show on screen while the overlay is closed");
        private static readonly GUIContent CGraphs = new GUIContent("Graphs");
        private static readonly GUIContent CProPill = new GUIContent("PRO");
        private float _nextWatchSample;
        private bool _watchesRestored;
        private Vector2 _watchScroll;

        partial void RecordWatchSample(WatchItem watch);
        partial void DiscoverWatchMembers(List<WatchItem> into);
        partial void DrawWatchGraph(Rect r, WatchItem watch);
        partial void DrawWatchProTools(Rect bar, ref float x);

        // Playtest sessions (Pro).
        partial void DrawSessionView(Rect r);
        partial void SessionTick();
        partial void SessionStatus(ref bool recording, ref string clock);
        partial void SessionShutdown();

        // A short note in the status bar after an action, e.g. "Saved Watches.csv".
        private string _overlayStatus;
        private float _overlayStatusUntil;

        private void ShowStatus(string text)
        {
            _overlayStatus = text;
            _overlayStatusUntil = Time.realtimeSinceStartup + 4f;
        }

        // Build safety and Tester Layout (Pro).
        partial void CheckPinLock(ref bool locked);
        partial void DrawPinPad(Rect screen);
        partial void FilterForTesters(List<ScriptableObject> assets);

        /// <summary>True for the frame a note's screenshot is taken, so the overlay is not in it.</summary>
        private bool _hideForCapture;

        internal const string ProCardSessionTitle = "Let testers record what they changed";
        internal const string ProCardSessionBody =
            "Playtest Sessions: a tester plays a build, tunes what feels wrong and writes notes, each with a screenshot. " +
            "Everything goes into one file you open in the editor, side by side with your project, and merge field by field.";
        internal const string ProCardGraphTitle = "See how a value moves while you play";
        internal const string ProCardGraphBody =
            "Watch Graphs: every watched number drawn over the last minute, [LiveDataWatch] on your own fields and " +
            "properties (the current wave, the player's gold), and the history exported as CSV.";

        private static readonly GUIContent CWatch = new GUIContent("", "Watch: values you pin, live");
        private static readonly GUIContent CSession = new GUIContent("", "Playtest session");
        private static readonly GUIContent CRemoveWatch = new GUIContent("", "Stop watching");

        // --- adding and keeping watches -----------------------------------------------------------

        private void AddWatch(ScriptableObject so, string path, string label)
        {
            if (so == null || string.IsNullOrEmpty(path)) return;
            string id;
            if (!_assetIds.TryGetValue(so, out id)) id = so.name;
            string key = "so:" + id + "|" + path;
            foreach (var w in _watches) if (w.Key == key) return;
            _watches.Add(new WatchItem { Key = key, Label = so.name + " · " + (label ?? LiveDataSession.LabelFor(path)), Asset = so, Path = path, OnScreen = true });
            SaveWatches();
            _nextWatchSample = 0f;
        }

        private void RemoveWatch(WatchItem w)
        {
            _watches.Remove(w);
            SaveWatches();
        }

        private void SaveWatches()
        {
            var keys = new List<string>();
            foreach (var w in _watches) if (!w.Discovered) keys.Add(w.Key + "\t" + w.Label + "\t" + (w.OnScreen ? "1" : "0"));
            PlayerPrefs.SetString(PrefPrefix + "watches", string.Join("\n", keys.ToArray()));
            PlayerPrefs.SetInt(PrefPrefix + "watchHud", _watchHud ? 1 : 0);
            PlayerPrefs.SetInt(PrefPrefix + "watchCorner", _hudCorner);
            _pinnedMembers.Clear();
            foreach (var w in _watches) if (w.Discovered && w.OnScreen) _pinnedMembers.Add(w.Key);
            PlayerPrefs.SetString(PrefPrefix + "watchPins", string.Join("\n", new List<string>(_pinnedMembers).ToArray()));
        }

        // Pinned watches come back once the assets are known (after the first scan).
        private void RestoreWatches()
        {
            if (_watchesRestored || _assetsById.Count == 0) return;
            _watchesRestored = true;
            _watchHud = PlayerPrefs.GetInt(PrefPrefix + "watchHud", 1) == 1;
            _hudCorner = Mathf.Clamp(PlayerPrefs.GetInt(PrefPrefix + "watchCorner", 0), 0, 3);
            _pinnedMembers.Clear();
            foreach (string k in PlayerPrefs.GetString(PrefPrefix + "watchPins", "").Split('\n')) if (k.Length > 0) _pinnedMembers.Add(k);
            string saved = PlayerPrefs.GetString(PrefPrefix + "watches", "");
            if (saved.Length == 0) return;
            foreach (string line in saved.Split('\n'))
            {
                string[] parts = line.Split('\t');
                if (parts.Length < 2 || !parts[0].StartsWith("so:", StringComparison.Ordinal)) continue;
                int bar = parts[0].IndexOf('|');
                if (bar < 0) continue;
                string id = parts[0].Substring(3, bar - 3), path = parts[0].Substring(bar + 1);
                ScriptableObject so;
                if (!_assetsById.TryGetValue(id, out so)) continue;
                bool exists = false;
                foreach (var w in _watches) if (w.Key == parts[0]) exists = true;
                if (!exists) _watches.Add(new WatchItem { Key = parts[0], Label = parts[1], Asset = so, Path = path, OnScreen = parts.Length < 3 || parts[2] == "1" });
            }
        }

        private void RefreshDiscoveredWatches()
        {
            _watches.RemoveAll(w => w.Discovered);
            DiscoverWatchMembers(_watches);
            foreach (var w in _watches) if (w.Discovered) w.OnScreen = _pinnedMembers.Contains(w.Key);
        }

        private void SampleWatches()
        {
            if (_watches.Count == 0 || Time.realtimeSinceStartup < _nextWatchSample) return;
            _nextWatchSample = Time.realtimeSinceStartup + 0.25f;
            for (int i = _watches.Count - 1; i >= 0; i--)
            {
                var w = _watches[i];
                object value = null;
                bool ok = false;
                if (w.Member != null)
                {
                    if (w.Owner == null) { _watches.RemoveAt(i); continue; }   // destroyed with its scene
                    try
                    {
                        var f = w.Member as FieldInfo;
                        value = f != null ? f.GetValue(w.Owner) : ((PropertyInfo)w.Member).GetValue(w.Owner, null);
                        ok = true;
                    }
                    catch (Exception) { }
                }
                else if (w.Asset != null)
                {
                    Type t;
                    ok = ValueWalker.TryGet(w.Asset, w.Path, out value, out t);
                }
                w.Text = ok ? LiveDataBoard.Display(value) : "—";
                w.Number = ok ? LiveDataBoard.ToNumber(value) : double.NaN;
                RecordWatchSample(w);
            }
        }

        // --- the Watch view -----------------------------------------------------------------------

        private void DrawWatchView(Rect r)
        {
            const float headH = 46f;
            Line(new Rect(r.x, r.y + headH - 1, r.width, 1));
            DrawIcon(new Rect(r.x + 14, r.y + 15, 16, 16), "graph", T.Accent);
            GUI.Label(new Rect(r.x + 38, r.y + 4, 200, 22), "Watch", _assetTitleStyle);
            bool back;
            float backX = BackButton(new Rect(r.x, r.y, r.width, headH), out back);
            GUI.Label(new Rect(r.x + 38, r.y + 25, Mathf.Max(0f, backX - r.x - 48), 16), "Values you pin, updated live", _headerMetaStyle);
            if (back) _tab = Tab.Inspect;

            // Toolbar
            Rect bar = new Rect(r.x, r.y + headH, r.width, 36);
            Line(new Rect(r.x, bar.yMax - 1, r.width, 1));
            bool hud = Checkbox(new Rect(bar.x + 12, bar.y + 9, 190, 20), _watchHud, "Pinned values on screen");
            if (hud != _watchHud) { _watchHud = hud; SaveWatches(); }
            Rect corner = new Rect(bar.x + 200, bar.y + 6, 120, 24);
            if (GUI.Button(corner, CornerNames[_hudCorner], _ghostButtonStyle)) { _hudCorner = (_hudCorner + 1) % 4; SaveWatches(); }
            float x = bar.x + 330;
            DrawWatchProTools(bar, ref x);
            if (!LiveDataEdition.IsPro)
            {
                // Sized from the text and the pill, so neither is squeezed.
                Vector2 text = _statusStyle.CalcSize(CGraphs), pill = _proPillStyle.CalcSize(CProPill);
                float lockedW = 8 + 12 + 6 + text.x + 8 + pill.x + 8;
                Rect locked = new Rect(bar.xMax - 10 - lockedW, bar.y + 6, lockedW, 24);
                if (GUI.Button(locked, GUIContent.none, _ghostButtonStyle)) ShowProCard(ProCardGraphTitle, ProCardGraphBody);
                DrawIcon(new Rect(locked.x + 8, locked.y + 6, 12, 12), "graph", T.Text2);
                GUI.Label(new Rect(locked.x + 26, locked.y, text.x + 2, locked.height), CGraphs, _statusStyle);
                GUI.Label(new Rect(locked.xMax - 8 - pill.x, locked.y + (locked.height - pill.y) * 0.5f, pill.x, pill.y), CProPill, _proPillStyle);
            }

            Rect list = new Rect(r.x, bar.yMax, r.width, r.yMax - bar.yMax);
            if (_watches.Count == 0)
            {
                GUI.Label(new Rect(list.x + 20, list.y + 30, list.width - 40, 60),
                          "Right-click a field and choose <b>Watch this value</b>, or right-click a cell on the Board. " +
                          "Watched values update here, and pinned ones stay on screen while the overlay is closed.", _emptyTextStyle);
                return;
            }

            float rowH = LiveDataEdition.IsPro ? 64f : 44f;
            _watchScroll = GUI.BeginScrollView(list, _watchScroll, new Rect(0, 0, list.width - 14, _watches.Count * rowH), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float w = list.width - 14;
            for (int i = 0; i < _watches.Count; i++)
            {
                var watch = _watches[i];
                Rect row = new Rect(0, i * rowH, w, rowH);
                if ((i & 1) == 1) GUI.DrawTexture(row, Tex(T.Bg2));
                GUI.Label(new Rect(row.x + 14, row.y + 4, w * 0.45f, 18), watch.Label, _headerMetaStyle);
                GUI.Label(new Rect(row.x + 14, row.y + 20, w * 0.45f, 24), watch.Text, _assetTitleStyle);
                if (watch.Discovered) GUI.Label(new Rect(row.x + 14, row.y + rowH - 18, 200, 14), "[LiveDataWatch]", _unitStyle);
                DrawWatchGraph(new Rect(row.x + w * 0.45f + 10, row.y + 6, w * 0.55f - 80, rowH - 12), watch);
                if (IconButton(new Rect(row.xMax - 60, row.y + (rowH - 24) * 0.5f, 24, 24), "pin", CPinWatch, null, watch.OnScreen ? T.Accent : T.Text3))
                {
                    watch.OnScreen = !watch.OnScreen;
                    SaveWatches();
                }
                if (!watch.Discovered && IconButton(new Rect(row.xMax - 32, row.y + (rowH - 24) * 0.5f, 24, 24), "close", CRemoveWatch))
                {
                    RemoveWatch(watch);
                    break;
                }
            }
            GUI.EndScrollView();
        }

        // Pinned values on screen while the overlay is closed: small, in a corner, out of the way.
        private readonly List<WatchItem> _hudItems = new List<WatchItem>();

        private void DrawWatchHud()
        {
            if (!_watchHud || _watches.Count == 0) return;
            _hudItems.Clear();
            foreach (var w in _watches) if (w.OnScreen && _hudItems.Count < 8) _hudItems.Add(w);
            if (_hudItems.Count == 0) return;
            InitStyles();
            float scale = EffectiveScale;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float sw = Screen.width / scale, sh = Screen.height / scale;
            int n = _hudItems.Count;
            float bw = 252, bh = 10 + n * 20;
            float bx = _hudCorner == 1 || _hudCorner == 2 ? 10 : sw - bw - 10;
            float by = _hudCorner >= 2 ? sh - bh - 10 : 10;
            Rect box = new Rect(bx, by, bw, bh);
            var oldColor = GUI.color;
            GUI.color = new Color(1, 1, 1, 0.88f);
            GUI.DrawTexture(box, Tex(T.Bg0));
            GUI.DrawTexture(new Rect(box.x, box.y, 2, box.height), Tex(T.Accent));
            GUI.color = oldColor;
            for (int i = 0; i < n; i++)
            {
                Rect row = new Rect(box.x + 10, box.y + 5 + i * 20, box.width - 18, 20);
                GUI.Label(row, _hudItems[i].Label, _headerMetaStyle);
                GUI.Label(row, _hudItems[i].Text, _hudValueStyle);
            }
            GUI.matrix = old;
        }

        private GUIStyle _hudValueStyle;

        // --- the playtest session button ----------------------------------------------------------

        private void OpenSessionView()
        {
            if (LiveDataEdition.IsPro) _tab = Tab.Session;
            else ShowProCard(ProCardSessionTitle, ProCardSessionBody);
        }
    }
}
