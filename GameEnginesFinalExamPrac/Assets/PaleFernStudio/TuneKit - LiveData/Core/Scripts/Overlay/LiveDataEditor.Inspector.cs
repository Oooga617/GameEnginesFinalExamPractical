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
using System.Reflection;
using LiveData.Core.Model;
using LiveData.Core.Persistence;
using LiveData.Core.Reflection;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    // The main panel: asset header, then Inspect / Compare / History.
    public partial class LiveDataEditor
    {
        private enum Tab { Inspect, Compare, History, Board, Session, Watch }
        private Tab _tab = Tab.Inspect;

        /// <summary>Adds the Pro items to an asset's menu. Pro only; Lite shows them as locked.</summary>
        partial void AddProAssetMenuItems(List<OverlayMenuItem> items, ScriptableObject target);

        // Fields grouped by [LiveDataCategory], rebuilt with the field tree.
        private sealed class FieldBlock
        {
            public string Category;
            public readonly List<FieldData> Fields = new List<FieldData>();
        }
        private readonly List<FieldBlock> _fieldBlocks = new List<FieldBlock>();
        private List<FieldData> _blocksFor; // the field tree the blocks were built from
        private readonly HashSet<string> _collapsedCategories = new HashSet<string>();
        private float _labelWidth = 140f;

        private string _headerName;
        private float _headerNameWidth;
        private string _changedLabel;
        private int _changedLabelCount = -1;

        private static readonly GUIContent CStar = new GUIContent("", "Add to favorites");
        private static readonly GUIContent CUnstar = new GUIContent("", "Remove from favorites");
        private static readonly GUIContent CMore = new GUIContent("", "More");
        private static readonly GUIContent CSave = new GUIContent("Save"), CSaveJson = new GUIContent("Save JSON");

        private void DrawMain(Rect r)
        {

            if (_tab == Tab.Board)
            {
                DrawBoardView(r);
                return;
            }
            if (_tab == Tab.Watch)
            {
                DrawWatchView(r);
                return;
            }
            if (_tab == Tab.Session)
            {
                DrawSessionView(r);
                return;
            }

            if (_selectedInstance == null)
            {
                DrawEmptyMain(r);
                return;
            }

            // Game code can write to the selected asset too, so re-check it now and then. Twice a
            // second is enough, and costs one serialisation of one object.
            if (Event.current.type == EventType.Repaint && Time.realtimeSinceStartup >= _nextDirtyCheck)
            {
                _nextDirtyCheck = Time.realtimeSinceStartup + 0.5f;
                UpdateDirtyState(_selectedInstance);

                // The game changed the asset itself (a score, a counter): show the new values - but never
                // while someone is typing into a field or dragging one.
                string json = _tracker.LastJsonOf(_selectedInstance);
                if (json != null && json != _fieldsJson && GUIUtility.keyboardControl == 0 && GUIUtility.hotControl == 0)
                {
                    RebuildFields();
                }
            }

            DrawAssetHeader(new Rect(r.x, r.y, r.width, T.HeaderHeight));
            DrawTabs(new Rect(r.x, r.y + T.HeaderHeight, r.width, T.TabsHeight));

            Rect content = new Rect(r.x, r.y + T.HeaderHeight + T.TabsHeight, r.width, r.height - T.HeaderHeight - T.TabsHeight);
            switch (_tab)
            {
                case Tab.Inspect: DrawInspectTab(content); break;
                case Tab.Compare: DrawCompareTab(content); break;
                case Tab.History: DrawHistoryTab(content); break;
            }
        }

        private void DrawEmptyMain(Rect r)
        {
            float cy = r.y + r.height * 0.42f;
            DrawIcon(new Rect(r.center.x - 20, cy - 56, 40, 40), "logo", T.Text3);
            GUI.Label(new Rect(r.x + 20, cy - 8, r.width - 40, 24), "Pick an asset to start tuning", _emptyTitleStyle);
            GUI.Label(new Rect(r.x + 30, cy + 18, r.width - 60, 60),
                      "Everything you change applies to the running game at once.\n" +
                      "Tip: type <b>+10%</b> or <b>*1.5</b> into a number, or drag its label.", _emptyTextStyle);

            // The other way in: every asset of a type, side by side.
            Rect board = new Rect(r.center.x - 92, cy + 84, 184, 28);
            if (GUI.Button(board, GUIContent.none, _ghostButtonStyle)) OpenBoard(null);
            DrawIcon(new Rect(board.x + 14, board.y + 8, 12, 12), "table", T.Accent);
            GUI.Label(new Rect(board.x + 32, board.y, board.width - 36, board.height), "Open the Balance Board", _statusStyle);
        }

        private void DrawAssetHeader(Rect r)
        {
            Line(new Rect(r.x, r.yMax - 1, r.width, 1));
            var so = _selectedInstance;
            bool dirty = _tracker.IsDirty(so);

            string name;
            if (!_displayNames.TryGetValue(so, out name)) name = so.name;
            if (!ReferenceEquals(name, _headerName))
            {
                _headerName = name;
                _headerNameWidth = _assetTitleStyle.CalcSize(new GUIContent(name)).x;
            }

            // Buttons are laid out from the right first; the name gets what is left. In a narrow panel
            // (docked, or a small screen) Revert moves to the ⋮ menu, which always has it.
            bool compact = r.width < 420f;
            float right = r.xMax - 12;
            Rect more = new Rect(right - 28, r.y + 15, 28, 28);
            Rect star = new Rect(right - 60, r.y + 15, 28, 28);
            // Sized to its label: a build's "Save JSON" was cut off in a width made for "Save".
            GUIContent saveLabel = Application.isEditor ? CSave : CSaveJson;
            float saveW = Mathf.Max(compact ? 64f : 78f, _accentButtonStyle.CalcSize(saveLabel).x + 20f);
            Rect save = new Rect(star.x - 8 - saveW, r.y + 16, saveW, 26);
            Rect revert = compact ? Rect.zero : new Rect(save.x - 84, save.y, 78, 26);
            float nameMax = Mathf.Max(0f, (compact ? save.x : revert.x) - 10f - (r.x + 14));
            float nameW = Mathf.Max(0f, Mathf.Min(_headerNameWidth, nameMax - (dirty ? 70f : 0f)));
            GUI.Label(new Rect(r.x + 14, r.y + 8, nameW, 24), name, _assetTitleStyle);
            if (dirty) GUI.Label(new Rect(r.x + 20 + nameW, r.y + 13, 60, 15), "UNSAVED", _changedPillStyle);

            int changed = _tracker.ChangedCount(so);
            if (changed != _changedLabelCount)
            {
                _changedLabelCount = changed;
                _changedLabel = changed == 0 ? null : (changed == 1 ? "  ·  1 field changed" : "  ·  " + changed + " fields changed");
            }
            string typeName;
            if (!_headerLabels.TryGetValue(so.GetType(), out typeName)) typeName = so.GetType().Name;
            GUI.Label(new Rect(r.x + 14, r.y + 32, nameMax, 18), _changedLabel == null ? typeName : typeName + _changedLabel, _headerMetaStyle);

            if (IconButton(more, "more", CMore)) OpenAssetMenu(more);
            bool fav = IsFavorite(so);
            if (IconButton(star, fav ? "star_filled" : "star", fav ? CUnstar : CStar, null, fav ? T.Pro : (Color?)null))
            {
                ToggleFavorite(so);
            }

            GUI.enabled = dirty;
            if (!compact && GUI.Button(revert, "Revert", _ghostButtonStyle))
            {
                // A whole-asset revert is final: this asset's history no longer describes it.
                _tracker.RevertAll(so);
                _tracker.ForgetHistory(so);
                RebuildFields();
            }
            GUI.enabled = dirty || !Application.isEditor;
            if (GUI.Button(save, saveLabel, _accentButtonStyle)) SaveAsset(so);
            GUI.enabled = true;
        }

        private void DrawTabs(Rect r)
        {
            Line(new Rect(r.x, r.yMax - 1, r.width, 1));
            float x = r.x + 8;
            x = Tab_(new Rect(x, r.y, 0, r.height), "Inspect", Tab.Inspect);
            x = Tab_(new Rect(x, r.y, 0, r.height), "Board", Tab.Board);
            x = Tab_(new Rect(x, r.y, 0, r.height), "Compare", Tab.Compare);
            int n = 0;
            foreach (var h in _tracker.History) if (h.Asset == _selectedInstance) n++;
            Tab_(new Rect(x, r.y, 0, r.height), n > 0 ? HistoryTabLabel(n) : "History", Tab.History);
        }

        private string _historyTabLabel;
        private int _historyTabCount = -1;
        private string HistoryTabLabel(int n)
        {
            if (n != _historyTabCount) { _historyTabCount = n; _historyTabLabel = "History (" + n + ")"; }
            return _historyTabLabel;
        }

        private float Tab_(Rect r, string label, Tab tab)
        {
            bool active = _tab == tab;
            GUIStyle style = active ? _tabActiveStyle : _tabStyle;
            float w = style.CalcSize(new GUIContent(label)).x;
            Rect t = new Rect(r.x, r.y, w, r.height);
            if (GUI.Button(t, label, style))
            {
                if (tab == Tab.Board) OpenBoard(_selectedInstance != null ? _selectedInstance.GetType() : null);
                else _tab = tab;
                _compareDirty = true;
            }
            if (active) GUI.DrawTexture(new Rect(t.x + 8, t.yMax - 2, t.width - 16, 2), Tex(T.Accent));
            return t.xMax + 2;
        }

        // ---------------------------------------------------------------------------------------
        // Inspect
        // ---------------------------------------------------------------------------------------

        private void DrawInspectTab(Rect r)
        {
            _labelWidth = Mathf.Clamp(r.width * 0.36f, 110f, 220f);
            _inspectOrigin = r.position;

            GUILayout.BeginArea(r);
            _rightPanelScroll = GUILayout.BeginScrollView(_rightPanelScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.BeginVertical(_inspectorPaddingStyle);

            float spacing = _density == LiveDataDensity.Compact ? 1f : 4f;
            // Any code path may rebuild the field tree; the grouping follows it automatically.
            if (!ReferenceEquals(_blocksFor, _currentFields)) BuildFieldBlocks();
            if (_currentFields != null)
            {
                if (_currentFields.Count == 0) GUILayout.Label("This asset has no fields the overlay can show.", _rowHintStyle);

                foreach (var block in _fieldBlocks)
                {
                    if (block.Category != null && !DrawCategoryHeader(block.Category)) continue;
                    foreach (var field in block.Fields)
                    {
                        DrawField(field, 0);
                        GUILayout.Space(spacing);
                    }
                }
            }

            DrawActions();

            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private bool DrawCategoryHeader(string category)
        {
            string key = _selectedInstance.GetType().FullName + "/" + category;
            bool open = !_collapsedCategories.Contains(key);
            GUILayout.Space(6);
            Rect r = GUILayoutUtility.GetRect(10, 24, GUILayout.ExpandWidth(true));
            GUI.DrawTexture(r, Tex(T.Bg2));
            DrawIcon(new Rect(r.x + 6, r.y + 7, 10, 10), open ? "chevron_down" : "chevron_right", T.Text3);
            GUI.Label(new Rect(r.x + 22, r.y, r.width - 22, r.height), category, _typeHeaderStyle);
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
            {
                if (!_collapsedCategories.Remove(key)) _collapsedCategories.Add(key);
                Event.current.Use();
            }
            GUILayout.Space(4);
            return open;
        }

        private string _fieldsJson;   // the asset's state when the field tree was last built

        private void RebuildFields()
        {
            if (_selectedInstance == null) return;
            _currentFields = ReflectionEngine.GetInspectableFields(_selectedInstance);
            RestoreExpandedStates(_currentFields);
            UpdateDirtyState(_selectedInstance);
            _fieldsJson = _tracker.LastJsonOf(_selectedInstance);
            _compareDirty = true;
        }

        private void BuildFieldBlocks()
        {
            _blocksFor = _currentFields;
            _fieldBlocks.Clear();
            if (_currentFields == null) return;
            var byCategory = new Dictionary<string, FieldBlock>();
            foreach (var f in _currentFields)
            {
                if (f.Category == null)
                {
                    var last = _fieldBlocks.Count > 0 ? _fieldBlocks[_fieldBlocks.Count - 1] : null;
                    if (last == null || last.Category != null) { last = new FieldBlock(); _fieldBlocks.Add(last); }
                    last.Fields.Add(f);
                    continue;
                }
                FieldBlock block;
                if (!byCategory.TryGetValue(f.Category, out block))
                {
                    block = new FieldBlock { Category = f.Category };
                    byCategory[f.Category] = block;
                    _fieldBlocks.Add(block);
                }
                block.Fields.Add(f);
            }
        }

        /// <summary>
        /// Draws a button for every method marked with <see cref="LiveDataButtonAttribute"/>, with an
        /// input for each parameter.
        /// </summary>
        /// <remarks>
        /// Data covers half of what a debug menu does. The other half is actions - give currency,
        /// clear the board, jump to wave N - and those are methods. Drawn last so they read as
        /// "things you can do to this asset" after "things you can change about it".
        /// </remarks>
        private void DrawActions()
        {
            if (_selectedInstance == null) return;

            var methods = ReflectionCache.GetInvokableMethods(_selectedInstance.GetType());
            if (methods.Length == 0) return;

            GUILayout.Space(12);
            Rect divider = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(1));
            GUI.DrawTexture(divider, Tex(T.Line));
            GUILayout.Space(8);
            GUILayout.Label("ACTIONS", _sectionStyle);
            GUILayout.Space(4);

            for (int i = 0; i < methods.Length; i++)
            {
                var m = methods[i];
                GUIContent content;
                if (!_actionLabels.TryGetValue(m, out content))
                {
                    var attr = (LiveDataButtonAttribute)Attribute.GetCustomAttribute(m, typeof(LiveDataButtonAttribute));
                    string label = attr != null && !string.IsNullOrEmpty(attr.Label) ? attr.Label : ReflectionEngine.NicifyVariableName(m.Name);
                    content = new GUIContent(label, attr != null ? attr.Tooltip : null);
                    _actionLabels[m] = content;
                }

                ParameterInfo[] ps = ReflectionCache.GetParameters(m);
                if (ps.Length == 0)
                {
                    if (GUILayout.Button(content, _flatButtonStyle, GUILayout.Height(TouchMode ? 40 : 26))) InvokeAction(m, null);
                }
                else
                {
                    string[] args = ActionArgs(m, ps);
                    GUILayout.BeginHorizontal();
                    for (int p = 0; p < ps.Length; p++)
                    {
                        GUILayout.Label(ps[p].Name, _miniLabelStyle, GUILayout.ExpandWidth(false));
                        args[p] = DrawArgInput(ps[p].ParameterType, args[p]);
                    }
                    if (GUILayout.Button(content, _flatButtonStyle, GUILayout.Height(TouchMode ? 40 : 26), GUILayout.MinWidth(90)))
                    {
                        object[] values;
                        string error;
                        if (TryParseArgs(ps, args, out values, out error)) InvokeAction(m, values);
                        else Debug.LogWarning("[LiveData] " + content.text + ": " + error);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.Space(2);
            }
        }

        private readonly Dictionary<MethodInfo, string[]> _actionArgs = new Dictionary<MethodInfo, string[]>();

        private string[] ActionArgs(MethodInfo m, ParameterInfo[] ps)
        {
            string[] args;
            if (_actionArgs.TryGetValue(m, out args)) return args;
            args = new string[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                Type t = ps[i].ParameterType;
                object def = ps[i].HasDefaultValue ? ps[i].DefaultValue
                           : t.IsValueType ? Activator.CreateInstance(t) : (t == typeof(string) ? "" : null);
                if (t.IsEnum && def == null) def = Enum.GetValues(t).GetValue(0);
                args[i] = def == null ? "" : ValueCodec.Format(def);
            }
            _actionArgs[m] = args;
            return args;
        }

        private string DrawArgInput(Type t, string text)
        {
            if (t == typeof(bool))
            {
                bool v = text == "true";
                return Checkbox(GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20)), v, null) ? "true" : "false";
            }
            if (t.IsEnum)
            {
                if (GUILayout.Button(text, _flatButtonStyle, GUILayout.MinWidth(70)))
                {
                    // Cycle through the values: a dropdown inside an action row would be overkill.
                    Array values = Enum.GetValues(t);
                    int i = Array.IndexOf(values, Enum.Parse(t, text));
                    text = values.GetValue((i + 1) % values.Length).ToString();
                }
                return text;
            }
            return GUILayout.TextField(text ?? "", _searchFieldStyle, GUILayout.MinWidth(t == typeof(string) ? 110 : 56));
        }

        private static bool TryParseArgs(ParameterInfo[] ps, string[] args, out object[] values, out string error)
        {
            values = new object[ps.Length];
            error = null;
            for (int i = 0; i < ps.Length; i++)
            {
                Type t = ps[i].ParameterType;
                string text = (args[i] ?? "").Trim();
                if (t != typeof(string)) text = text.Replace(',', '.');
                object v;
                if (!ValueCodec.TryParse(text, t, out v))
                {
                    error = "'" + args[i] + "' is not a valid " + t.Name + " for " + ps[i].Name + ".";
                    return false;
                }
                values[i] = v;
            }
            return true;
        }

        private void InvokeAction(MethodInfo method, object[] args)
        {
            var so = _selectedInstance;
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(so, "LiveData Action: " + method.Name);
#endif
            string before = PersistenceEngine.CreateSnapshot(so);

            try
            {
                method.Invoke(so, args);
            }
            catch (Exception e)
            {
                // User code. A throw here must not take the overlay down with it.
                Debug.LogError("[LiveData] Action '" + method.Name + "' threw: " +
                               (e.InnerException != null ? e.InnerException.ToString() : e.ToString()));
            }

            if (PersistenceEngine.CreateSnapshot(so) != before)
            {
                GUIContent label;
                _actionLabels.TryGetValue(method, out label);
                _tracker.RecordWhole(so, "Ran “" + (label != null ? label.text : method.Name) + "”", before);
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(so);
#endif
            }

            // The method may have changed anything, so the displayed tree is now stale.
            RebuildFields();
        }

        private void ApplyChange(FieldData field, object newValue)
        {
            if (field.IsReadOnly) return;

            // [LiveDataStep]: snap to multiples of the step.
            if (field.Step > 0f)
            {
                if (newValue is float f) newValue = Mathf.Round(f / field.Step) * field.Step;
                else if (newValue is double d) newValue = Math.Round(d / field.Step) * field.Step;
                else if (newValue is int n) newValue = (int)(Mathf.Round(n / field.Step) * field.Step);
            }

            if (field.Value != null && field.Value.Equals(newValue)) return;
            if (field.Value == null && newValue == null) return;

#if UNITY_EDITOR
            if (_selectedInstance != null) UnityEditor.Undo.RecordObject(_selectedInstance, "Change " + field.Name);
#endif
            string before = ValueCodec.Format(field.Value);

            // Value write plus the full struct/collection write-back. Lives in ReflectionEngine so
            // the invariant can be tested without standing up a MonoBehaviour - see
            // Tools > LiveData > Run Self-Test.
            ReflectionEngine.CommitValue(field, newValue);

            if (_selectedInstance != null)
            {
                _tracker.RecordField(_selectedInstance, field.Path, field.Name, before, ValueCodec.Format(newValue));
                RaiseFieldChanged(field, newValue);
                UpdateDirtyState(_selectedInstance);
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(_selectedInstance);
#endif
            }
        }

        // ---------------------------------------------------------------------------------------
        // Menus
        // ---------------------------------------------------------------------------------------

        private void OpenAssetMenu(Rect anchor)
        {
            var so = _selectedInstance;
            if (so == null) return;
            var items = new List<OverlayMenuItem>();

            bool fav = IsFavorite(so);
            items.Add(new OverlayMenuItem { Label = fav ? "Remove from favorites" : "Add to favorites", Icon = fav ? "star" : "star_filled", Run = () => ToggleFavorite(so) });
            items.Add(new OverlayMenuItem { Label = "Compare with…", Icon = "compare", Run = () => { _tab = Tab.Compare; _compareDirty = true; } });
            items.Add(new OverlayMenuItem { Label = "Open " + so.GetType().Name + " in the Board", Icon = "table", Run = () => OpenBoard(so.GetType()) });
            items.Add(OverlayMenuItem.Divider);
            items.Add(new OverlayMenuItem { Label = "Copy all values", Icon = "copy", Run = () => CopyAllValues(so) });
            items.Add(new OverlayMenuItem { Label = "Paste all values", Icon = "paste", Enabled = ClipboardHasValuesFor(so), Run = () => PasteAllValues(so) });
            items.Add(new OverlayMenuItem { Label = "Revert all changes", Icon = "revert", Enabled = _tracker.IsDirty(so), Run = () => { _tracker.RevertAll(so); _tracker.ForgetHistory(so); RebuildFields(); } });
#if UNITY_EDITOR
            items.Add(new OverlayMenuItem { Label = "Show in Project window", Icon = "external", Run = () => UnityEditor.EditorGUIUtility.PingObject(so) });
#endif
            items.Add(OverlayMenuItem.Divider);

            int before = items.Count;
            AddProAssetMenuItems(items, so);
            if (items.Count == before)
            {
                // Lite: the same entries, locked, each explaining what it would do.
                string title = "Let testers tune your build";
                string body = "Pro runs this overlay inside standalone builds. Testers find the numbers that feel right, " +
                              "save them as a file, and you import it here in one click - with every reference to " +
                              "prefabs and other assets intact.";
                items.Add(new OverlayMenuItem { Label = "Import a tester's changes…", Icon = "save", Pro = true, ProTitle = title, ProBody = body });
                items.Add(new OverlayMenuItem { Label = "Save as JSON", Icon = "save", Pro = true, ProTitle = title, ProBody = body });
            }

            OpenMenu(anchor, items);
        }

        private const string ClipboardPrefix = "TuneKitLiveData:";

        private void CopyAllValues(ScriptableObject so)
        {
            // JsonUtility, not the editor snapshot format: it carries no object name, so pasting
            // cannot rename the target asset.
            GUIUtility.systemCopyBuffer = ClipboardPrefix + so.GetType().FullName + "\n" + JsonUtility.ToJson(so, true);
        }

        private static bool ClipboardHasValuesFor(ScriptableObject so)
        {
            string text = GUIUtility.systemCopyBuffer;
            return text != null && text.StartsWith(ClipboardPrefix + so.GetType().FullName + "\n", StringComparison.Ordinal);
        }

        private void PasteAllValues(ScriptableObject so)
        {
            if (!ClipboardHasValuesFor(so)) return;
            string json = GUIUtility.systemCopyBuffer.Substring(GUIUtility.systemCopyBuffer.IndexOf('\n') + 1);
            string before = PersistenceEngine.CreateSnapshot(so);
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(so, "Paste values");
#endif
            try { JsonUtility.FromJsonOverwrite(json, so); }
            catch (ArgumentException) { return; }
            _tracker.RecordWhole(so, "Pasted all values", before);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(so);
#endif
            RebuildFields();
        }

        private void OpenFieldMenu(FieldData field, Rect anchor)
        {
            var so = _selectedInstance;
            var items = new List<OverlayMenuItem>();
            string current = ValueCodec.Format(field.Value);
            bool leaf = ValueCodec.IsLeaf(field.FieldType);

            if (leaf)
            {
                items.Add(new OverlayMenuItem { Label = "Copy value", Icon = "copy", Run = () => GUIUtility.systemCopyBuffer = current });
                items.Add(new OverlayMenuItem
                {
                    Label = "Paste value", Icon = "paste", Enabled = !field.IsReadOnly,
                    Run = () =>
                    {
                        object v;
                        string text = GUIUtility.systemCopyBuffer ?? "";
                        if (ValueCodec.TryParse(text.Trim(), field.FieldType, out v) ||
                            ValueCodec.TryParse(text.Trim().Replace(',', '.'), field.FieldType, out v))
                        {
                            ApplyChange(field, v);
                            RebuildFields();
                        }
                    }
                });
            }

            string baseline;
            bool changed = _tracker.IsChanged(so, field.Path) || _tracker.HasChangesUnder(so, field.Path);
            if (_tracker.IsChanged(so, field.Path) && _tracker.TryGetBaseline(so, field.Path, out baseline))
            {
                items.Add(new OverlayMenuItem
                {
                    Label = "Revert to " + Shorten(baseline), Icon = "revert",
                    Run = () => { RevertField(field); }
                });
            }
            else if (changed)
            {
                items.Add(new OverlayMenuItem { Label = "Revert all changes", Icon = "revert", Run = () => { _tracker.RevertAll(so); RebuildFields(); } });
            }

            items.Add(new OverlayMenuItem { Label = "Copy field path", Icon = "copy", Run = () => GUIUtility.systemCopyBuffer = field.Path });
            if (leaf) items.Add(new OverlayMenuItem { Label = "Watch this value", Icon = "graph", Run = () => AddWatch(so, field.Path, field.Name) });
            OpenMenu(anchor, items);
        }

        private void RevertField(FieldData field)
        {
            var so = _selectedInstance;
            string before = ValueCodec.Format(field.Value);
            string baseline;
            if (!_tracker.TryGetBaseline(so, field.Path, out baseline)) return;
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(so, "Revert " + field.Name);
#endif
            if (_tracker.RevertField(so, field.Path))
            {
                _tracker.RecordField(so, field.Path, field.Name, before, baseline);
                RebuildFields();
            }
        }

        private static string Shorten(string s)
        {
            if (s == null) return "";
            if (s.StartsWith("ref:", StringComparison.Ordinal)) return "the previous reference";
            if (s.StartsWith("curve:", StringComparison.Ordinal)) return "the previous curve";
            return s.Length > 24 ? s.Substring(0, 23) + "…" : s;
        }

        // ---------------------------------------------------------------------------------------
        // Compare
        // ---------------------------------------------------------------------------------------

        private sealed class CompareRow
        {
            public string Path;
            public string Label;
            public string A;
            public string B;
            public bool Differs;
            public bool Structural; // a collection size: shown, not copied
        }

        private ScriptableObject _compareTarget;
        private bool _compareOnlyDifferences = true;
        private bool _compareDirty = true;
        private float _nextCompareRefresh;
        private int _compareDiffCount;
        private readonly List<CompareRow> _compareRows = new List<CompareRow>();
        private Vector2 _compareScroll;

        private void DrawCompareTab(Rect r)
        {
            var a = _selectedInstance;
            Rect bar = new Rect(r.x, r.y, r.width, 36);
            GUI.Label(new Rect(bar.x + 14, bar.y, 90, bar.height), "Compare with", _statusStyle);
            string bName = _compareTarget != null && _displayNames.ContainsKey(_compareTarget) ? _displayNames[_compareTarget] : "Choose an asset…";
            Rect pick = new Rect(bar.x + 104, bar.y + 6, Mathf.Min(220, r.width - 260), 24);
            if (GUI.Button(pick, bName, _flatButtonStyle)) OpenCompareMenu(pick);
            _compareOnlyDifferences = Checkbox(new Rect(pick.xMax + 12, bar.y + 9, 160, 20), _compareOnlyDifferences, "Only differences");
            Line(new Rect(r.x, bar.yMax - 1, r.width, 1));

            if (_compareTarget == null)
            {
                GUI.Label(new Rect(r.x + 30, r.y + 70, r.width - 60, 60),
                          "Pick another " + a.GetType().Name + " to see both side by side. Differences are highlighted, " +
                          "and any value can be copied across with one click.", _emptyTextStyle);
                return;
            }

            if (_compareDirty || (Event.current.type == EventType.Layout && Time.realtimeSinceStartup >= _nextCompareRefresh))
            {
                RebuildCompareRows();
                _nextCompareRefresh = Time.realtimeSinceStartup + 0.5f;
            }

            float rowH = RowH;
            float colW = (r.width - 200f - 40f) * 0.5f;
            Rect head = new Rect(r.x, bar.yMax, r.width, 24);
            GUI.Label(new Rect(head.x + 14, head.y, 190, head.height), _compareDiffCount == 1 ? "1 difference" : _compareDiffCount + " differences", _sectionStyle);
            GUI.Label(new Rect(head.x + 210, head.y, colW, head.height), _displayNames.ContainsKey(a) ? _displayNames[a].ToUpperInvariant() : "THIS", _sectionStyle);
            GUI.Label(new Rect(head.x + 210 + colW + 34, head.y, colW, head.height), bName.ToUpperInvariant(), _sectionStyle);

            Rect list = new Rect(r.x, head.yMax, r.width, r.yMax - head.yMax);
            int visible = 0;
            foreach (var row in _compareRows) if (!_compareOnlyDifferences || row.Differs) visible++;
            Rect content = new Rect(0, 0, list.width - 12, visible * rowH);
            _compareScroll = GUI.BeginScrollView(list, _compareScroll, content, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);

            float y = 0f;
            foreach (var row in _compareRows)
            {
                if (_compareOnlyDifferences && !row.Differs) continue;
                if (y + rowH >= _compareScroll.y && y <= _compareScroll.y + list.height)
                {
                    Rect rr = new Rect(0, y, content.width, rowH);
                    if (row.Differs) GUI.DrawTexture(new Rect(rr.x + 6, rr.y + 3, 3, rr.height - 6), Tex(T.Changed));
                    GUI.Label(new Rect(rr.x + 14, rr.y, 190, rr.height), row.Label, _fieldLabelStyle);
                    GUI.Label(new Rect(rr.x + 210, rr.y, colW, rr.height), row.A, _rowStyle);
                    Rect take = new Rect(rr.x + 210 + colW + 4, rr.y + (rr.height - 22) * 0.5f, 26, 22);
                    if (row.Differs && !row.Structural && IconButton(take, "take", CTake)) TakeFromCompare(row);
                    GUI.Label(new Rect(rr.x + 210 + colW + 34, rr.y, colW, rr.height), row.B, row.Differs ? _dirtyItemStyle : _rowStyle);
                }
                y += rowH;
            }
            GUI.EndScrollView();
        }

        private static readonly GUIContent CTake = new GUIContent("", "Use this value");

        private void OpenCompareMenu(Rect anchor)
        {
            var items = new List<OverlayMenuItem>();
            List<ScriptableObject> sameType;
            if (_groupedObjects != null && _groupedObjects.TryGetValue(_selectedInstance.GetType(), out sameType))
            {
                foreach (var so in sameType)
                {
                    if (so == _selectedInstance) continue;
                    var target = so;
                    items.Add(new OverlayMenuItem { Label = _displayNames[so], Checked = so == _compareTarget, Run = () => { _compareTarget = target; _compareDirty = true; } });
                    if (items.Count >= 40) break;
                }
            }
            if (items.Count == 0) items.Add(new OverlayMenuItem { Label = "No other assets of this type", Enabled = false });
            OpenMenu(anchor, items);
        }

        private void RebuildCompareRows()
        {
            _compareDirty = false;
            _compareRows.Clear();
            _compareDiffCount = 0;
            if (_selectedInstance == null || _compareTarget == null) return;

            var a = new Dictionary<string, string>();
            var b = new Dictionary<string, string>();
            ValueWalker.Flatten(_selectedInstance, a);
            ValueWalker.Flatten(_compareTarget, b);

            foreach (var kv in a)
            {
                string other;
                bool has = b.TryGetValue(kv.Key, out other);
                var row = new CompareRow
                {
                    Path = kv.Key,
                    Label = PrettyPath(kv.Key),
                    A = Readable(kv.Value),
                    B = has ? Readable(other) : "—",
                    Differs = !has || other != kv.Value,
                    Structural = kv.Key.EndsWith(".Array.size", StringComparison.Ordinal)
                };
                if (row.Differs) _compareDiffCount++;
                _compareRows.Add(row);
            }
            foreach (var kv in b)
            {
                if (a.ContainsKey(kv.Key)) continue;
                _compareRows.Add(new CompareRow { Path = kv.Key, Label = PrettyPath(kv.Key), A = "—", B = Readable(kv.Value), Differs = true, Structural = true });
                _compareDiffCount++;
            }
        }

        private void TakeFromCompare(CompareRow row)
        {
            var so = _selectedInstance;
            object current, value;
            Type type;
            string text;
            var b = new Dictionary<string, string>();
            ValueWalker.Flatten(_compareTarget, b);
            if (!b.TryGetValue(row.Path, out text)) return;
            if (!ValueWalker.TryGet(so, row.Path, out current, out type)) return;
            if (!ValueCodec.TryParse(text, type, out value)) return;

#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(so, "Copy value");
#endif
            string before = ValueCodec.Format(current);
            if (!ReflectionEngine.TrySetByPath(so, row.Path, ValueCodec.Copy(value))) return;
            _tracker.RecordField(so, row.Path, PrettyPath(row.Path), before, text);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(so);
#endif
            RebuildFields();
        }

        // "waves.Array.data[2].groups.Array.data[0].count" -> "Waves [2] › Groups [0] › Count"
        private static string PrettyPath(string path)
        {
            var sb = new System.Text.StringBuilder();
            string[] parts = path.Split('.');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p == "Array" && i + 1 < parts.Length)
                {
                    string next = parts[++i];
                    if (next == "size") sb.Append(" (count)");
                    else sb.Append(" [").Append(next.Substring(5, next.Length - 6)).Append(']');
                    continue;
                }
                if (sb.Length > 0) sb.Append(" › ");
                sb.Append(ReflectionEngine.NicifyVariableName(p));
            }
            return sb.ToString();
        }

        private static string Readable(string text)
        {
            if (text == null) return "";
            if (text.StartsWith("ref:", StringComparison.Ordinal))
            {
                int id;
                if (int.TryParse(text.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                {
                    var obj = ValueCodec.ObjectFromId(id);
                    return obj != null ? obj.name : "None";
                }
            }
            if (text.StartsWith("curve:", StringComparison.Ordinal)) return "curve (" + (text.Split('|').Length - 1) + " keys)";
            return text.Replace(";", ",  ");
        }

        // ---------------------------------------------------------------------------------------
        // History
        // ---------------------------------------------------------------------------------------

        private bool _historyAllAssets;
        private Vector2 _historyScroll;
        private static readonly GUIContent CUndo = new GUIContent("Undo", "Put this back the way it was");

        private void DrawHistoryTab(Rect r)
        {
            Rect bar = new Rect(r.x, r.y, r.width, 36);
            _historyAllAssets = Checkbox(new Rect(bar.x + 14, bar.y + 9, 200, 20), _historyAllAssets, "Show every asset");
            GUI.Label(new Rect(bar.x, bar.y, bar.width - 14, bar.height), "Newest first · kept for this session", _countStyle);
            Line(new Rect(r.x, bar.yMax - 1, r.width, 1));

            var history = _tracker.History;
            int count = 0;
            for (int i = 0; i < history.Count; i++) if (_historyAllAssets || history[i].Asset == _selectedInstance) count++;

            Rect list = new Rect(r.x, bar.yMax, r.width, r.yMax - bar.yMax);
            if (count == 0)
            {
                GUI.Label(new Rect(list.x + 30, list.y + 40, list.width - 60, 60),
                          "Every change you make is listed here, and each one can be undone on its own - " +
                          "in a build too.", _emptyTextStyle);
                return;
            }

            float rowH = Mathf.Max(RowH, 34f);
            Rect content = new Rect(0, 0, list.width - 12, count * rowH);
            _historyScroll = GUI.BeginScrollView(list, _historyScroll, content, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            float y = 0f;
            float now = Time.realtimeSinceStartup;
            ChangeTracker.HistoryEntry undo = null;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                var h = history[i];
                if (!_historyAllAssets && h.Asset != _selectedInstance) continue;
                if (y + rowH >= _historyScroll.y && y <= _historyScroll.y + list.height)
                {
                    Rect rr = new Rect(0, y, content.width, rowH);
                    Line(new Rect(rr.x + 14, rr.yMax - 1, rr.width - 28, 1));
                    string title = _historyAllAssets ? h.AssetName + "  ›  " + h.Label : h.Label;
                    GUI.Label(new Rect(rr.x + 14, rr.y + 2, rr.width - 190, 16), title, _rowStyle);
                    string detail = h.Path != null ? Readable(h.Before) + "  →  " + Readable(h.After) : "whole asset";
                    GUI.Label(new Rect(rr.x + 14, rr.y + 17, rr.width - 190, 14), Ago(now - h.Time) + "   " + detail, _miniLabelStyle);
                    if (GUI.Button(new Rect(rr.xMax - 74, rr.y + (rr.height - 22) * 0.5f, 62, 22), CUndo, _ghostButtonStyle)) undo = h;
                }
                y += rowH;
            }
            GUI.EndScrollView();

            if (undo != null && _tracker.Undo(undo))
            {
                if (undo.Asset == _selectedInstance) RebuildFields();
            }
        }

        private static string Ago(float seconds)
        {
            if (seconds < 60f) return ((int)seconds) + "s ago";
            if (seconds < 3600f) return ((int)(seconds / 60f)) + "m ago";
            return ((int)(seconds / 3600f)) + "h ago";
        }
    }
}
