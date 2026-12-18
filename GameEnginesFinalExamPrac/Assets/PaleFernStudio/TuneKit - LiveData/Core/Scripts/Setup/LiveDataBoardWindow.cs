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
using LiveData.Core.Model;
using UnityEditor;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core.Setup
{
    /// <summary>
    /// The Balance Board as an editor window: every asset of a type as a table, in or out of Play
    /// Mode. Edits here are ordinary edits - Ctrl+Z undoes them and Save writes the files - with the
    /// changed cells marked until they are saved.
    /// </summary>
    public partial class LiveDataBoardWindow : EditorWindow, IBoardHost
    {
        private const float SideWidth = 210f, HeadH = 48f, StatusH = 30f;

        [SerializeField] private string _typeName;
        private Type _type;
        private readonly ChangeTracker _tracker = new ChangeTracker();
        private LiveDataBoard _board;
        private LiveDataIconSet _icons;
        private Dictionary<Type, List<ScriptableObject>> _groups = new Dictionary<Type, List<ScriptableObject>>();
        private readonly List<Type> _types = new List<Type>();
        private string _typeFilter = "";
        private Vector2 _typeScroll;
        private double _nextRepaint;

        // Transient. A script reload would otherwise bring these back as "" rather than null.
        [NonSerialized] private string _cardTitle, _cardBody;

        /// <summary>Sheets Sync (Pro): the Sheets button's menu, and its URL bar.</summary>
        partial void OpenSheetsMenu(Rect anchor);
        partial void DrawSheetsBar(Rect r, ref float y);

        [MenuItem("Window/TuneKit LiveData/Balance Board", false, 2001)]
        public static void Open()
        {
            var w = GetWindow<LiveDataBoardWindow>(false, "Balance Board", true);
            w.minSize = new Vector2(620, 320);
            w.Show();
        }

        public static void Open(Type type)
        {
            Open();
            var w = GetWindow<LiveDataBoardWindow>();
            if (type != null) w.Pick(type);
        }

        private void OnEnable()
        {
            titleContent = new GUIContent("Balance Board");
            _icons = new LiveDataIconSet();
            wantsMouseMove = true;
            _board = new LiveDataBoard(_tracker) { Host = this };
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorApplication.projectChanged += Rescan;
            Rescan();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            EditorApplication.projectChanged -= Rescan;
            if (_icons != null) _icons.Dispose();
        }

        private void OnInspectorUpdate()
        {
            // While the game runs it may change the values on screen; the board re-reads what it shows.
            if (EditorApplication.isPlaying && EditorApplication.timeSinceStartup >= _nextRepaint)
            {
                _nextRepaint = EditorApplication.timeSinceStartup + 0.5;
                Repaint();
            }
        }

        private void OnUndoRedo()
        {
            if (_type != null && _groups.ContainsKey(_type))
            {
                foreach (var so in _groups[_type]) if (_tracker.IsTracked(so)) _tracker.Refresh(so);
            }
            if (_board != null) _board.RefreshAll();
            Repaint();
        }

        private void Rescan()
        {
            var settings = LiveDataSettings.Active;
            IList<string> hidden = settings != null ? settings.hiddenNamespaces : LiveDataSettings.DefaultHiddenNamespaces;
            var all = LiveDataScanner.WithoutNamespaces(LiveDataScanner.FindUserScriptableObjects(), hidden);
            _groups = LiveDataScanner.GroupByType(all);
            _types.Clear();
            _types.AddRange(_groups.Keys);
            _types.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            Type keep = null;
            foreach (var t in _types) if (t.FullName == _typeName) keep = t;
            if (keep == null && _types.Count > 0) keep = _types[0];
            _type = null;
            Pick(keep);
            Repaint();
        }

        private void Pick(Type type)
        {
            if (type == null) { _board.Load(null, null); return; }
            bool same = type == _type;
            _type = type;
            _typeName = type.FullName;
            List<ScriptableObject> list;
            if (!_groups.TryGetValue(type, out list)) list = new List<ScriptableObject>();
            if (!same || _board.Type != type || _board.AssetCount != list.Count) _board.Load(type, list);
        }

        // -----------------------------------------------------------------------------------------

        private void OnGUI()
        {
            BoardStyles.Ensure();
            Event e = Event.current;
            Rect all = new Rect(0, 0, position.width, position.height);
            GUI.DrawTexture(all, BoardStyles.Tex(T.Bg1));

            // A Pro card is on top of everything, and a click anywhere else closes it.
            bool card = !string.IsNullOrEmpty(_cardTitle);
            Rect cardRect = new Rect(all.center.x - 190, all.center.y - 90, 380, 180);
            if (card && e.type == EventType.MouseDown && !cardRect.Contains(e.mousePosition))
            {
                _cardTitle = null;
                e.Use();
            }
            var mouse = e.mousePosition;
            if (card && cardRect.Contains(mouse) && e.type != EventType.Repaint && e.type != EventType.Layout) e.mousePosition = new Vector2(-9999, -9999);

            DrawTypes(new Rect(0, 0, SideWidth, position.height));
            GUI.DrawTexture(new Rect(SideWidth, 0, 1, position.height), BoardStyles.Tex(T.Line));

            Rect main = new Rect(SideWidth + 1, 0, position.width - SideWidth - 1, position.height - StatusH);
            DrawHeader(new Rect(main.x, main.y, main.width, HeadH));
            float y = main.y + HeadH;
            DrawSheetsBar(main, ref y);
            if (_type != null) _board.Draw(new Rect(main.x, y, main.width, main.yMax - y));
            else GUI.Label(new Rect(main.x, main.y + 80, main.width, 40), "No ScriptableObjects found in this project yet.", BoardStyles.Hint);

            DrawStatus(new Rect(SideWidth + 1, position.height - StatusH, position.width - SideWidth - 1, StatusH));

            e.mousePosition = mouse;
            if (!string.IsNullOrEmpty(_cardTitle)) DrawCard(cardRect);
            if (e.type == EventType.MouseMove) Repaint();
        }

        private void DrawTypes(Rect r)
        {
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.Label(new Rect(r.x + 12, r.y + 10, r.width - 60, 20), "TYPES", BoardStyles.Header);
            if (_board.IconButton(new Rect(r.xMax - 32, r.y + 8, 24, 22), "refresh", 12)) Rescan();

            Rect f = new Rect(r.x + 10, r.y + 38, r.width - 20, 24);
            _typeFilter = GUI.TextField(f, _typeFilter ?? "", BoardStyles.Input);
            _board.DrawIcon(new Rect(f.x + 7, f.y + 6, 12, 12), "search", T.Text3);
            if (string.IsNullOrEmpty(_typeFilter)) GUI.Label(f, "Find a type", BoardStyles.Placeholder);

            Rect list = new Rect(r.x, f.yMax + 8, r.width, r.yMax - f.yMax - 8);
            const float rowH = 26f;
            int shown = 0;
            foreach (var t in _types) if (Matches(t)) shown++;
            _typeScroll = GUI.BeginScrollView(list, _typeScroll, new Rect(0, 0, list.width - 14, shown * rowH), false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float y = 0;
            Event e = Event.current;
            foreach (var t in _types)
            {
                if (!Matches(t)) continue;
                Rect row = new Rect(0, y, list.width, rowH);
                bool selected = t == _type;
                if (selected)
                {
                    GUI.DrawTexture(row, BoardStyles.Tex(T.AccentSoft));
                    GUI.DrawTexture(new Rect(row.x, row.y + 4, 3, row.height - 8), BoardStyles.Tex(T.Accent));
                }
                else if (row.Contains(e.mousePosition)) GUI.DrawTexture(row, BoardStyles.Tex(T.Bg2));
                GUI.Label(new Rect(row.x + 8, row.y, row.width - 50, row.height), t.Name, selected ? BoardStyles.Name : BoardStyles.Cell);
                GUI.Label(new Rect(row.x, row.y, row.width - 12, row.height), _groups[t].Count.ToString(), BoardStyles.Count);
                if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                {
                    Pick(t);
                    e.Use();
                }
                y += rowH;
            }
            GUI.EndScrollView();
        }

        private bool Matches(Type t)
        {
            return string.IsNullOrEmpty(_typeFilter) || t.Name.IndexOf(_typeFilter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void DrawHeader(Rect r)
        {
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1, r.width, 1), BoardStyles.Tex(T.Line));
            _board.DrawIcon(new Rect(r.x + 14, r.y + 16, 16, 16), "table", T.Accent);
            GUI.Label(new Rect(r.x + 38, r.y + 6, r.width - 300, 20), _type != null ? _type.Name : "Balance Board", BoardStyles.Title);
            GUI.Label(new Rect(r.x + 38, r.y + 26, r.width - 300, 16),
                      EditorApplication.isPlaying ? "Play Mode: the game uses these values as you change them"
                                                  : "Changes are ordinary edits: Ctrl+Z undoes them, Save writes the files", BoardStyles.Sub);
            float x = r.xMax - 12;
            if (_type == null) return;

            if (LiveDataEdition.IsPro)
            {
                bool sheets;
                float w = 96;
                _board.ToolButton(new Rect(x - w, r.y + 12, 0, 24), "Sheets", "external", false, out sheets);
                if (sheets) OpenSheetsMenu(new Rect(x - w, r.y + 36, 1, 1));
            }
            else
            {
                _board.LockedButton(new Rect(x - 128, r.y + 12, 0, 24), "Sheets", "external", SheetsCardTitle, SheetsCardBody);
            }
        }

        internal const string SheetsCardTitle = "Balance in a spreadsheet, bring it back safely";
        internal const string SheetsCardBody =
            "Sheets Sync: export this table to CSV, edit it in a spreadsheet or a published Google Sheet, and bring the " +
            "changes back - shown field by field for you to review before anything is written.";

        private readonly List<ScriptableObject> _dirty = new List<ScriptableObject>();

        private void DrawStatus(Rect r)
        {
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1), BoardStyles.Tex(T.Line));
            int dirty = _tracker.DirtyCount;
            string text = dirty == 0 ? "No unsaved changes" : dirty == 1 ? "1 asset has unsaved changes" : dirty + " assets have unsaved changes";
            if (dirty > 0) _board.DrawIcon(new Rect(r.x + 12, r.y + 11, 8, 8), "dot", T.Changed);
            GUI.Label(new Rect(r.x + (dirty > 0 ? 26 : 12), r.y, r.width - 220, r.height), text, BoardStyles.CellDim);

            GUI.enabled = dirty > 0;
            Rect save = new Rect(r.xMax - 92, r.y + 4, 84, r.height - 8);
            Rect revert = new Rect(save.x - 90, save.y, 84, save.height);
            if (GUI.Button(revert, GUIContent.none, BoardStyles.Ghost)) RevertAll();
            GUI.Label(revert, "Revert all", BoardStyles.AccentTextDim);
            if (GUI.Button(save, GUIContent.none, BoardStyles.Accent)) SaveAll();
            GUI.Label(save, "Save all", BoardStyles.AccentText);
            GUI.enabled = true;
        }

        private void SaveAll()
        {
            _dirty.Clear();
            _tracker.GetDirty(_dirty);
            foreach (var so in _dirty)
            {
                EditorUtility.SetDirty(so);
                AssetDatabase.SaveAssetIfDirty(so);
                _tracker.Rebase(so);
            }
            _board.ShowStatus(_dirty.Count == 1 ? "Saved 1 asset" : "Saved " + _dirty.Count + " assets");
        }

        private void RevertAll()
        {
            _dirty.Clear();
            _tracker.GetDirty(_dirty);
            if (_dirty.Count == 0) return;
            Undo.RecordObjects(_dirty.ToArray(), "Revert all");
            foreach (var so in _dirty) _tracker.RevertAll(so);
            _board.RefreshAll();
        }

        private void DrawCard(Rect r)
        {
            GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), BoardStyles.Tex(T.Line));
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg0));
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3), BoardStyles.Tex(T.Pro));
            _board.DrawIcon(new Rect(r.x + 16, r.y + 20, 16, 16), "crown", T.Pro);
            GUI.Label(new Rect(r.x + 40, r.y + 16, r.width - 56, 24), _cardTitle, BoardStyles.Title);
            GUI.Label(new Rect(r.x + 16, r.y + 48, r.width - 32, 80), _cardBody, BoardStyles.Body);

            Rect see = new Rect(r.xMax - 176, r.yMax - 40, 160, 28);
            Rect later = new Rect(see.x - 96, see.y, 88, 28);
            if (GUI.Button(later, GUIContent.none, BoardStyles.Ghost)) _cardTitle = null;
            GUI.Label(later, "Not now", BoardStyles.AccentTextDim);
            if (GUI.Button(see, GUIContent.none, BoardStyles.Accent))
            {
                _cardTitle = null;
                Application.OpenURL(LiveDataEditor.ProStoreUrl);   // only ever on a click
            }
            GUI.Label(see, "See Pro in the store", BoardStyles.AccentText);
        }

        // --- IBoardHost ---------------------------------------------------------------------------

        Texture2D IBoardHost.Icon(string name) { return _icons != null ? _icons.Get(name) : null; }
        float IBoardHost.RowHeight { get { return 24f; } }
        bool IBoardHost.IsLive { get { return EditorApplication.isPlaying; } }
        string IBoardHost.DisplayName(ScriptableObject so) { return so != null ? so.name : ""; }

        void IBoardHost.OpenMenu(Rect anchor, List<OverlayMenuItem> items)
        {
            var menu = new GenericMenu();
            foreach (var item in items)
            {
                var it = item;
                if (it.Separator) { menu.AddSeparator(""); continue; }
                var label = new GUIContent(it.Pro ? it.Label + "   (Pro)" : it.Label);
                if (!it.Enabled) { menu.AddDisabledItem(label); continue; }
                menu.AddItem(label, it.Checked, () =>
                {
                    if (it.Pro) ((IBoardHost)this).ShowProCard(it.ProTitle, it.ProBody);
                    else if (it.Run != null) it.Run();
                    Repaint();
                });
            }
            menu.DropDown(anchor);
        }

        void IBoardHost.ShowProCard(string title, string body)
        {
            _cardTitle = title;
            _cardBody = body;
            Repaint();
        }

        void IBoardHost.RecordUndo(ScriptableObject[] assets, string label) { Undo.RecordObjects(assets, label); }
        void IBoardHost.AfterEdit(ScriptableObject so, string path, object value) { Repaint(); }

        bool IBoardHost.CanWatch { get { return false; } }
        void IBoardHost.Watch(ScriptableObject so, string path, string label) { }

        void IBoardHost.Open(ScriptableObject so)
        {
            Selection.activeObject = so;
            EditorGUIUtility.PingObject(so);
        }
    }
}
#endif
