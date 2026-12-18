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
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    // The Balance Board inside the overlay: every asset of one type as a table, in place of the
    // asset view. Edits go through the overlay's own tracker, so Save all, Revert all, History and
    // restore-on-exit cover them exactly like edits made field by field.
    public partial class LiveDataEditor : IBoardHost
    {
        private LiveDataBoard _board;
        private Type _boardType;
        private bool _boardHooked;

        /// <summary>Raised for every board write; Pro turns it into LiveDataEvents.</summary>
        partial void RaisePathChanged(ScriptableObject so, string path, object value);

        private static readonly GUIContent CBoardClose = new GUIContent("", "Close");   // the PIN pad; the views use BackButton
        private static readonly GUIContent CBoardOpen = new GUIContent("", "Open this type in the Balance Board");

        private void OpenBoard(Type type)
        {
            if (type == null && _selectedInstance != null) type = _selectedInstance.GetType();
            if (type != null) _boardType = type;
            _tab = Tab.Board;
            EnsureBoard(true);
        }

        private void EnsureBoard(bool reload)
        {
            if (_board == null)
            {
                _board = new LiveDataBoard(_tracker) { Host = this, FillBackground = false };
                reload = true;
            }
            if (!_boardHooked)
            {
                _boardHooked = true;
                // Anything that changes an asset elsewhere (Inspect, History, a load) shows in the table.
                _tracker.Changed += so => { if (_board != null) _board.MarkStale(so); };
            }

            if (_boardType == null && _groupedObjects != null)
            {
                foreach (var kv in _groupedObjects) { _boardType = kv.Key; break; }
            }
            if (reload || _board.Type != _boardType) _board.Load(_boardType, AssetsOf(_boardType));
        }

        private List<ScriptableObject> AssetsOf(Type type)
        {
            List<ScriptableObject> list;
            if (type != null && _groupedObjects != null && _groupedObjects.TryGetValue(type, out list)) return list;
            return new List<ScriptableObject>();
        }

        // Called after the asset list was rescanned.
        private void RefreshBoardAssets()
        {
            if (_board != null && _boardType != null) _board.Load(_boardType, AssetsOf(_boardType));
        }

        private void DrawBoardView(Rect r)
        {
            EnsureBoard(false);
            const float headH = 46f;
            Rect head = new Rect(r.x, r.y, r.width, headH);
            Line(new Rect(r.x, head.yMax - 1, r.width, 1));

            DrawIcon(new Rect(r.x + 14, r.y + 15, 16, 16), "table", T.Accent);
            GUI.Label(new Rect(r.x + 38, r.y + 4, 160, 22), "Balance Board", _assetTitleStyle);

            // Type picker, below the title.
            string typeLabel = BoardTypeLabel();
            Rect pick = new Rect(r.x + 38, r.y + 25, Mathf.Min(r.width - 90, _miniLabelStyle.CalcSize(new GUIContent(typeLabel)).x + 22), 16);
            if (GUI.Button(pick, typeLabel, _headerMetaStyle)) OpenMenu(new Rect(pick.x, pick.yMax, 1, 1), BoardTypeMenu());
            DrawIcon(new Rect(pick.xMax - 12, pick.y + 4, 9, 9), "chevron_down", T.Text3);

            bool back;
            BackButton(head, out back);
            if (back) _tab = Tab.Inspect;

            if (_board != null) _board.Draw(new Rect(r.x, head.yMax, r.width, r.height - headH));
        }

        private string _boardTypeLabel;
        private Type _boardTypeLabelFor;
        private int _boardTypeLabelCount = -1;

        private string BoardTypeLabel()
        {
            if (_boardType == null) return "Pick a type";
            int n = AssetsOf(_boardType).Count;
            if (_boardTypeLabelFor != _boardType || _boardTypeLabelCount != n)
            {
                _boardTypeLabelFor = _boardType;
                _boardTypeLabelCount = n;
                string name;
                if (!_headerLabels.TryGetValue(_boardType, out name)) name = _boardType.Name;
                _boardTypeLabel = name + "  ·  " + n + (n == 1 ? " asset" : " assets");
            }
            return _boardTypeLabel;
        }

        private List<OverlayMenuItem> BoardTypeMenu()
        {
            var items = new List<OverlayMenuItem>();
            if (_groupedObjects == null) return items;
            var types = new List<Type>(_groupedObjects.Keys);
            types.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            foreach (var type in types)
            {
                var t = type;
                items.Add(new OverlayMenuItem
                {
                    Label = t.Name + "  (" + _groupedObjects[t].Count + ")", Icon = "table", Checked = t == _boardType,
                    Run = () => OpenBoard(t)
                });
            }
            return items;
        }

        // --- IBoardHost ---------------------------------------------------------------------------

        Texture2D IBoardHost.Icon(string name) { return Icon(name); }
        float IBoardHost.RowHeight { get { return RowH; } }
        bool IBoardHost.IsLive { get { return true; } }

        string IBoardHost.DisplayName(ScriptableObject so)
        {
            string name;
            return so != null && _displayNames.TryGetValue(so, out name) ? name : (so != null ? so.name : "");
        }

        void IBoardHost.OpenMenu(Rect anchor, List<OverlayMenuItem> items) { OpenMenu(anchor, items); }
        void IBoardHost.ShowProCard(string title, string body) { ShowProCard(title, body); }

        void IBoardHost.RecordUndo(ScriptableObject[] assets, string label)
        {
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObjects(assets, label);
#endif
        }

        void IBoardHost.AfterEdit(ScriptableObject so, string path, object value)
        {
            if (so == _selectedInstance) RebuildFields();
            _rowsDirty = true;   // the sidebar's unsaved dot
            RaisePathChanged(so, path, value);
        }

        bool IBoardHost.CanWatch { get { return true; } }
        void IBoardHost.Watch(ScriptableObject so, string path, string label) { AddWatch(so, path, label); }

        void IBoardHost.Open(ScriptableObject so)
        {
            SelectObject(so);
            _tab = Tab.Inspect;
        }
    }
}
