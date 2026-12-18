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
using LiveData.Core.Reflection;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    // The sidebar: search, Favourites, Recent and every asset grouped by type. Search also finds
    // fields ("damage" finds every type with a damage field), which is how people actually look for
    // the number they want to change.
    //
    // Rows are built into a flat list only when something they depend on changes, and only the rows
    // inside the visible window are drawn - with 2,400 assets that is 0.6 ms a frame instead of 24.
    public partial class LiveDataEditor
    {
        private enum RowKind { Section, TypeHeader, Asset, FieldHit, Hint }

        private sealed class BrowserRow
        {
            public RowKind Kind;
            public string Key;            // section key / type full name
            public Type Type;
            public ScriptableObject Object;
            public string Label;
            public string Secondary;      // type name for rows outside a type group, count for headers
            public float Indent;
            public float Y;
            public float Height;
            public FieldInfo Field;       // FieldHit
        }

        private readonly List<BrowserRow> _rows = new List<BrowserRow>();
        private float _rowsHeight;
        private bool _rowsDirty = true;
        private string _rowsFilter;
        private readonly Dictionary<ScriptableObject, string> _displayNames = new Dictionary<ScriptableObject, string>();
        private readonly Dictionary<ScriptableObject, string> _assetIds = new Dictionary<ScriptableObject, string>();
        private readonly Dictionary<string, ScriptableObject> _assetsById = new Dictionary<string, ScriptableObject>();
        private readonly Dictionary<Type, string> _headerLabels = new Dictionary<Type, string>();
        private readonly Dictionary<Type, string> _countLabels = new Dictionary<Type, string>();
        private string _searchControlName;
        private int _searchControlNameId = -1;

        // A field chosen from search results: its type's assets are listed, and the field is
        // highlighted (and scrolled to) in whichever of them is opened.
        private Type _focusType;
        private string _focusFieldName;
        private bool _scrollToFocusField;

        private const string SecFavorites = "favorites";
        private const string SecRecent = "recent";
        private const string SecAll = "all";

        private static readonly GUIContent CRefresh = new GUIContent("", "Rescan for assets");
        private static readonly GUIContent CClearSearch = new GUIContent("", "Clear search");

        private void DrawSidebar(Rect r)
        {
            Event e = Event.current;

            // --- search ---
            Rect s = new Rect(r.x + 8, r.y + 8, r.width - 16, 26);
            if (_searchControlNameId != _searchFieldInstanceID)
            {
                _searchControlName = "LDSearchField_" + _searchFieldInstanceID;
                _searchControlNameId = _searchFieldInstanceID;
            }
            GUI.SetNextControlName(_searchControlName);
            string before = _searchFilter ?? "";
            _searchFilter = GUI.TextField(s, before, _searchInputStyle);
            if (_searchFilter != before) { _focusType = null; _focusFieldName = null; }
            DrawIcon(new Rect(s.x + 6, s.y + 5, 16, 16), "search", T.Text3);
            if (string.IsNullOrEmpty(_searchFilter))
            {
                GUI.Label(s, "Search assets and fields…", _placeholderStyle);
            }
            else if (IconButton(new Rect(s.xMax - 24, s.y + 2, 22, 22), "close", CClearSearch))
            {
                _searchFilter = "";
                _focusType = null;
                _focusFieldName = null;
                _searchFieldInstanceID++;   // control-ID spoofing: a new name drops IMGUI's cached focus
                GUI.FocusControl(null);
            }

            // --- rows ---
            if (_rowsDirty || !string.Equals(_rowsFilter, _searchFilter, StringComparison.Ordinal)) RebuildBrowserRows();

            _sidebarListRect = new Rect(r.x, r.y + 42, r.width, r.height - 42 - 28);
            Rect content = new Rect(0, 0, _sidebarListRect.width - 12, Mathf.Max(_rowsHeight, _sidebarListRect.height));
            _leftPanelScroll = GUI.BeginScrollView(_sidebarListRect, _leftPanelScroll, content, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);

            float top = _leftPanelScroll.y, bottom = top + _sidebarListRect.height;
            for (int i = FirstRowAtOrBelow(top - 60f); i < _rows.Count; i++)
            {
                BrowserRow row = _rows[i];
                if (row.Y > bottom) break;
                DrawRow(row, new Rect(0, row.Y, content.width, row.Height), e);
            }
            GUI.EndScrollView();

            // --- footer ---
            Rect f = new Rect(r.x, r.yMax - 28, r.width, 28);
            Line(new Rect(f.x, f.y, f.width, 1));
            GUI.Label(new Rect(f.x + 12, f.y, f.width - 40, f.height), AssetCountLabel(), _statusStyle);
            if (IconButton(new Rect(f.xMax - 30, f.y + 3, 24, 22), "refresh", CRefresh)) RefreshData();
        }

        private void DrawRow(BrowserRow row, Rect r, Event e)
        {
            bool hover = r.Contains(e.mousePosition);
            bool clicked = e.type == EventType.MouseDown && hover && (e.button == 0 || e.button == 1);

            switch (row.Kind)
            {
                case RowKind.Section:
                {
                    bool open = !_collapsedSections.Contains(row.Key) || !string.IsNullOrEmpty(_searchFilter);
                    DrawIcon(new Rect(r.x + 8, r.y + (r.height - 10) * 0.5f, 10, 10), open ? "chevron_down" : "chevron_right", T.Text3);
                    GUI.Label(new Rect(r.x + 22, r.y, r.width - 60, r.height), row.Label, _sectionStyle);
                    if (row.Secondary != null) GUI.Label(new Rect(r.x, r.y, r.width - 10, r.height), row.Secondary, _countStyle);
                    if (clicked && e.button == 0)
                    {
                        if (!_collapsedSections.Remove(row.Key)) _collapsedSections.Add(row.Key);
                        _rowsDirty = true;
                        SaveWindowPrefs();
                        e.Use();
                    }
                    break;
                }

                case RowKind.TypeHeader:
                {
                    bool open = _categoryFoldouts[row.Type] || !string.IsNullOrEmpty(_searchFilter) || _focusType != null;
                    if (hover) GUI.DrawTexture(r, Tex(T.Bg2));
                    DrawIcon(new Rect(r.x + 10, r.y + (r.height - 10) * 0.5f, 10, 10), open ? "chevron_down" : "chevron_right", T.Text3);
                    GUI.Label(new Rect(r.x + 26, r.y, r.width - 70, r.height), row.Label, _typeHeaderStyle);
                    // Every asset of this type as a table.
                    Rect boardButton = new Rect(r.xMax - 30, r.y + (r.height - 22) * 0.5f, 24, 22);
                    bool onBoardButton = hover && boardButton.Contains(e.mousePosition);
                    if (hover)
                    {
                        if (IconButton(boardButton, "table", CBoardOpen))
                        {
                            OpenBoard(row.Type);
                            break;
                        }
                    }
                    else
                    {
                        GUI.Label(new Rect(r.x, r.y, r.width - 10, r.height), row.Secondary, _countStyle);
                    }
                    if (clicked && e.button == 0 && !onBoardButton)
                    {
                        _categoryFoldouts[row.Type] = !_categoryFoldouts[row.Type];
                        _rowsDirty = true;
                        e.Use();
                    }
                    break;
                }

                case RowKind.Asset:
                {
                    ScriptableObject so = row.Object;
                    if (so == null) return; // destroyed since the last scan (runtime-created objects)
                    bool selected = _selectedInstance == so;
                    if (selected)
                    {
                        GUI.DrawTexture(r, _bgAccent);
                        GUI.DrawTexture(new Rect(r.x, r.y + 3, 3, r.height - 6), Tex(T.Accent));
                    }
                    else if (hover)
                    {
                        GUI.DrawTexture(r, Tex(T.Bg2));
                    }

                    float right = r.xMax - 8;
                    if (_tracker.IsDirty(so))
                    {
                        DrawIcon(new Rect(right - 8, r.y + (r.height - 8) * 0.5f, 8, 8), "dot", T.Changed);
                        right -= 14;
                    }
                    if (IsFavorite(so))
                    {
                        DrawIcon(new Rect(right - 11, r.y + (r.height - 11) * 0.5f, 11, 11), "star_filled", T.Pro);
                        right -= 16;
                    }
                    if (row.Secondary != null)
                    {
                        GUI.Label(new Rect(r.x, r.y, right - r.x - 2, r.height), row.Secondary, _countStyle);
                    }

                    GUI.Label(new Rect(r.x + row.Indent, r.y, right - r.x - row.Indent - 4, r.height), row.Label,
                              selected ? _rowSelectedStyle : _rowStyle);

                    if (clicked)
                    {
                        SelectObject(so);
                        if (e.button == 1) OpenAssetMenu(new Rect(e.mousePosition.x + _sidebarListRect.x, e.mousePosition.y + _sidebarListRect.y - _leftPanelScroll.y, 1, 1));
                        e.Use();
                    }
                    break;
                }

                case RowKind.FieldHit:
                {
                    bool focused = _focusType == row.Type && _focusFieldName == row.Field.Name;
                    if (focused) GUI.DrawTexture(r, _bgAccent);
                    else if (hover) GUI.DrawTexture(r, Tex(T.Bg2));
                    DrawIcon(new Rect(r.x + 12, r.y + (r.height - 12) * 0.5f, 12, 12), "search", T.Accent);
                    GUI.Label(new Rect(r.x + row.Indent, r.y, r.width - row.Indent - 8, r.height), row.Label, _rowStyle);
                    GUI.Label(new Rect(r.x, r.y, r.width - 10, r.height), row.Secondary, _countStyle);
                    if (clicked && e.button == 0)
                    {
                        _focusType = row.Type;
                        _focusFieldName = row.Field.Name;
                        _rowsDirty = true;
                        e.Use();
                    }
                    break;
                }

                case RowKind.Hint:
                    GUI.Label(new Rect(r.x + 14, r.y, r.width - 24, r.height), row.Label, _rowHintStyle);
                    break;
            }
        }

        // Flattens favourites, recent, search results and type groups into the rows the sidebar
        // shows. Runs when one of those changes, not per frame.
        private void RebuildBrowserRows()
        {
            _rows.Clear();
            _rowsFilter = _searchFilter;
            _rowsDirty = false;
            float y = 2f;
            if (_groupedObjects == null) { _rowsHeight = y; return; }

            float rowH = RowH;
            string q = _searchFilter;
            bool searching = !string.IsNullOrEmpty(q) && q.Trim().Length > 0;

            if (searching)
            {
                q = q.Trim();

                // A field picked from the results lists its type's assets.
                if (_focusType != null)
                {
                    List<ScriptableObject> list;
                    AddSection(ref y, "focus", "ASSETS WITH " + ReflectionEngine.NicifyVariableName(_focusFieldName).ToUpperInvariant(), null);
                    if (_groupedObjects.TryGetValue(_focusType, out list))
                    {
                        foreach (var so in list) AddAsset(ref y, so, 12f, null);
                    }
                    y += 6f;
                }

                // Assets whose name or type matches.
                AddSection(ref y, "results", "ASSETS", null);
                int hits = 0;
                foreach (var group in _groupedObjects)
                {
                    bool typeMatches = group.Key.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    foreach (var so in group.Value)
                    {
                        string name;
                        if (so == null || !_displayNames.TryGetValue(so, out name)) continue;
                        if (!typeMatches && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        AddAsset(ref y, so, 12f, group.Key.Name);
                        if (++hits >= 300) break;
                    }
                    if (hits >= 300) break;
                }
                if (hits == 0) { _rows.RemoveAt(_rows.Count - 1); y = RowsBottom(); } // no empty "ASSETS" header

                // Fields whose name matches, one row per type.
                bool anyField = false;
                foreach (var group in _groupedObjects)
                {
                    foreach (FieldInfo fi in ReflectionCache.GetEditableFields(group.Key))
                    {
                        string nice = ReflectionEngine.NicifyVariableName(fi.Name);
                        if (nice.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && fi.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (!anyField) { y += 4f; AddSection(ref y, "fields", "FIELDS", null); anyField = true; }
                        _rows.Add(new BrowserRow
                        {
                            Kind = RowKind.FieldHit, Type = group.Key, Field = fi, Label = nice,
                            Secondary = group.Key.Name, Indent = 30f, Y = y, Height = rowH
                        });
                        y += rowH;
                    }
                }

                if (hits == 0 && !anyField && _focusType == null)
                {
                    AddHint(ref y, "Nothing matches “" + q + "”.");
                }
            }
            else
            {
                // Favourites
                int favCount = 0;
                foreach (string id in _favoriteIds) if (_assetsById.ContainsKey(id)) favCount++;
                AddSection(ref y, SecFavorites, "FAVORITES", favCount > 0 ? favCount.ToString() : null);
                if (!_collapsedSections.Contains(SecFavorites))
                {
                    if (favCount == 0) AddHint(ref y, "Star an asset to keep it here.");
                    else foreach (var kv in _assetsById) if (_favoriteIds.Contains(kv.Key)) AddAsset(ref y, kv.Value, 12f, kv.Value.GetType().Name);
                }
                y += 4f;

                // Recent
                int recentCount = 0;
                foreach (string id in _recentIds) if (_assetsById.ContainsKey(id)) recentCount++;
                if (recentCount > 0)
                {
                    AddSection(ref y, SecRecent, "RECENT", null);
                    if (!_collapsedSections.Contains(SecRecent))
                    {
                        foreach (string id in _recentIds)
                        {
                            ScriptableObject so;
                            if (_assetsById.TryGetValue(id, out so)) AddAsset(ref y, so, 12f, so.GetType().Name);
                        }
                    }
                    y += 4f;
                }

                // Everything, by type
                AddSection(ref y, SecAll, "ALL ASSETS", _totalObjectCount.ToString());
                if (!_collapsedSections.Contains(SecAll))
                {
                    if (_totalObjectCount == 0)
                    {
                        AddHint(ref y, "No ScriptableObjects found. Create one (Assets > Create) and press refresh below.");
                    }
                    foreach (var group in _groupedObjects)
                    {
                        Type type = group.Key;
                        if (!_categoryFoldouts.ContainsKey(type)) _categoryFoldouts[type] = true;

                        string header, count;
                        if (!_headerLabels.TryGetValue(type, out header)) header = _headerLabels[type] = type.Name;
                        if (!_countLabels.TryGetValue(type, out count)) count = _countLabels[type] = group.Value.Count.ToString();

                        _rows.Add(new BrowserRow { Kind = RowKind.TypeHeader, Type = type, Label = header, Secondary = count, Y = y, Height = rowH });
                        y += rowH;
                        if (!_categoryFoldouts[type]) continue;

                        foreach (var so in group.Value) AddAsset(ref y, so, 26f, null);
                    }
                }
            }

            _rowsHeight = y + 8f;
        }

        private float RowsBottom()
        {
            if (_rows.Count == 0) return 2f;
            var last = _rows[_rows.Count - 1];
            return last.Y + last.Height;
        }

        private void AddSection(ref float y, string key, string label, string count)
        {
            _rows.Add(new BrowserRow { Kind = RowKind.Section, Key = key, Label = label, Secondary = count, Y = y, Height = 24f });
            y += 24f;
        }

        private void AddHint(ref float y, string text)
        {
            float h = Mathf.Max(RowH, 34f);
            _rows.Add(new BrowserRow { Kind = RowKind.Hint, Label = text, Y = y, Height = h });
            y += h;
        }

        private void AddAsset(ref float y, ScriptableObject so, float indent, string secondary)
        {
            string label;
            if (so == null || !_displayNames.TryGetValue(so, out label)) return;
            _rows.Add(new BrowserRow { Kind = RowKind.Asset, Object = so, Label = label, Secondary = secondary, Indent = indent, Y = y, Height = RowH });
            y += RowH;
        }

        // Binary search for the first row whose top is at or below y.
        private int FirstRowAtOrBelow(float y)
        {
            int lo = 0, hi = _rows.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_rows[mid].Y < y) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        private void SelectObject(ScriptableObject so)
        {
            if (so == null) return;
            bool changed = _selectedInstance != so;
            _selectedInstance = so;
            ClearColorStates(); // entries are keyed by field path and cannot be reached again
            _currentFields = ReflectionEngine.GetInspectableFields(so);
            RestoreExpandedStates(_currentFields);
            if (changed) _rightPanelScroll = Vector2.zero;
            _tracker.EnsureBaseline(so);
            UpdateDirtyState(so);
            NoteRecent(so);
            if (_focusFieldName != null && so.GetType() == _focusType) _scrollToFocusField = true;
            if (_compareTarget != null && _compareTarget.GetType() != so.GetType()) _compareTarget = null;
            _compareDirty = true;
        }

        // Called by RefreshData: names, ids and header labels are read once per scan, because
        // Object.name crosses into native code and allocates a string on every read.
        private void IndexAssets(List<ScriptableObject> all)
        {
            _displayNames.Clear();
            _assetIds.Clear();
            _assetsById.Clear();
            _countLabels.Clear();
            foreach (var so in all)
            {
                _displayNames[so] = string.IsNullOrEmpty(so.name) ? "Unnamed" : so.name;
                string id = LiveDataAssetId.Of(so);
                if (id == null) continue;
                _assetIds[so] = id;
                _assetsById[id] = so;
            }
            _rowsDirty = true;
        }
    }
}
