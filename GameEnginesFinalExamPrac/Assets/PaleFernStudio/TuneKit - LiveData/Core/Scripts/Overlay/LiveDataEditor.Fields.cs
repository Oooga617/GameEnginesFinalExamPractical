// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using LiveData.Core.Model;
using LiveData.Core.Reflection;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    public partial class LiveDataEditor
    {
        // Where the Inspect tab's layout area starts, so a rect inside its scroll view can be turned
        // into window coordinates (for menus opened from a field).
        private Vector2 _inspectOrigin;
        private GUIStyle _focusRowStyle;
        private GUIStyle _changedLabelStyle;

        private static readonly GUIContent CRevertField = new GUIContent("", "Revert this field");
        private static readonly GUIContent CChangeType = new GUIContent("", "Change type");

        private void EnsureFieldStyles()
        {
            if (_focusRowStyle != null && _focusRowStyle.normal.background != null) return;
            _focusRowStyle = new GUIStyle(GUIStyle.none) { normal = { background = Tex(T.AccentSoft) } };
            _changedLabelStyle = new GUIStyle(_fieldLabelStyle) { normal = { textColor = T.Text } };
            _dropdownStyle = new GUIStyle(_flatButtonStyle)
            {
                alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(8, 22, _flatButtonStyle.padding.top, _flatButtonStyle.padding.bottom)
            };
        }

        private GUIStyle _dropdownStyle;

        // --- FIELD DRAWING ROUTING ---
        private void DrawField(FieldData field, int depth)
        {
            const int MAX_DEPTH = 7;
            if (depth > MAX_DEPTH)
            {
                GUILayout.Label(" [Max Depth Reached]", _rowHintStyle);
                return;
            }
            EnsureFieldStyles();

            if (field.SpaceBefore > 0) GUILayout.Space(field.SpaceBefore);
            if (!string.IsNullOrEmpty(field.HeaderText))
            {
                GUILayout.Space(8);
                GUILayout.Label(field.HeaderText, _headerAttributeStyle);
                GUILayout.Space(2);
            }

            if (field.IsList || field.IsArray)
            {
                DrawListField(field, depth);
                return;
            }

            if (field.IsNestedObject)
            {
                DrawNestedObjectField(field, depth);
                return;
            }

            Event e = Event.current;
            var so = _selectedInstance;
            bool changed = so != null && _tracker.IsChanged(so, field.Path);
            bool focus = IsFocusField(field, depth);

            GUILayout.BeginHorizontal(focus ? _focusRowStyle : GUIStyle.none);
            if (depth > 0) GUILayout.Space(depth * 12);

            GUIContent labelContent = LabelOf(field);
            Rect labelRect = GUILayoutUtility.GetRect(labelContent, _fieldLabelStyle, GUILayout.Width(Mathf.Max(60f, _labelWidth - depth * 12)));
            GUI.Label(labelRect, labelContent, changed ? _changedLabelStyle : _fieldLabelStyle);

            if (e.type == EventType.MouseDown && e.button == 1 && labelRect.Contains(e.mousePosition))
            {
                OpenFieldMenu(field, ToWindow(labelRect));
                e.Use();
            }

            bool wasEnabled = GUI.enabled;
            if (field.IsReadOnly) GUI.enabled = false;

            if (field.FieldType == typeof(int))
            {
                if (!field.HasRange && !field.IsReadOnly)
                {
                    float val = (int)field.Value;
                    if (HandleNumericDrag(labelRect, ref val, true))
                    {
                        int newVal = Mathf.RoundToInt(val);
                        field.TempString = ReflectionEngine.Num(newVal);
                        ApplyChange(field, newVal);
                    }
                }
                DrawIntField(field);
            }
            else if (field.FieldType == typeof(float))
            {
                if (!field.HasRange && !field.IsReadOnly)
                {
                    float val = (float)field.Value;
                    if (HandleNumericDrag(labelRect, ref val, false))
                    {
                        field.TempString = ReflectionEngine.Num(val);
                        ApplyChange(field, val);
                    }
                }
                DrawFloatField(field);
            }
            else if (field.FieldType == typeof(long)) DrawLongField(field);
            else if (field.FieldType == typeof(double)) DrawDoubleField(field);
            else if (field.FieldType == typeof(Vector2Int)) DrawVector2IntField(field);
            else if (field.FieldType == typeof(Vector3Int)) DrawVector3IntField(field);
            else if (field.FieldType == typeof(string))
            {
                string current = (string)field.Value ?? "";
                string newVal = field.IsMultiline
                    ? GUILayout.TextArea(current, _textAreaStyle, GUILayout.MinHeight(60))
                    : GUILayout.TextField(current, _searchFieldStyle);
                if (newVal != current) ApplyChange(field, newVal);
            }
            else if (field.FieldType == typeof(bool))
            {
                bool prev = (bool)field.Value;
                bool curr = Checkbox(GUILayoutUtility.GetRect(20, 20, GUILayout.Width(20)), prev, null);
                if (prev != curr) ApplyChange(field, curr);
            }
            else if (field.FieldType.IsEnum) DrawEnumField(field);
            else if (field.FieldType == typeof(Vector2)) DrawVector2Field(field);
            else if (field.FieldType == typeof(Vector3)) DrawVector3Field(field);
            else if (field.FieldType == typeof(Vector4)) DrawVector4Field(field);
            else if (field.FieldType == typeof(Quaternion)) DrawQuaternionField(field);
            else if (field.FieldType == typeof(Rect)) DrawRectField(field);
            else if (field.FieldType == typeof(Bounds)) DrawBoundsField(field);
            else if (field.FieldType == typeof(LayerMask)) DrawLayerMaskField(field);
            else if (field.FieldType == typeof(AnimationCurve)) DrawCurveField(field);
            else if (field.FieldType == typeof(Color)) DrawColorField(field);
            else if (typeof(ScriptableObject).IsAssignableFrom(field.FieldType)) DrawReferenceField(field, depth);
            else if (typeof(UnityEngine.Object).IsAssignableFrom(field.FieldType)) DrawGenericUnityObjectField(field);
            else GUILayout.Label(field.FieldType.Name + " - not supported", _miniLabelStyle);

            GUI.enabled = wasEnabled;

            if (!string.IsNullOrEmpty(field.Unit)) GUILayout.Label(field.Unit, _unitStyle, GUILayout.ExpandWidth(false));

            if (changed && !field.IsReadOnly)
            {
                if (IconButtonLayout("revert", CRevertField)) RevertField(field);
            }
            else
            {
                GUILayout.Space(22f); // keeps value columns aligned whether or not the button shows
            }

            GUILayout.EndHorizontal();

            if (e.type == EventType.Repaint)
            {
                Rect row = GUILayoutUtility.GetLastRect();
                if (changed) GUI.DrawTexture(new Rect(row.x - 8, row.y + 2, 3, row.height - 4), Tex(T.Changed));
                if (focus && _scrollToFocusField)
                {
                    _rightPanelScroll.y = Mathf.Max(0f, row.y - 40f);
                    _scrollToFocusField = false;
                }
            }
        }

        private bool IsFocusField(FieldData field, int depth)
        {
            return depth == 0 && _focusFieldName != null && field.Info != null && field.Info.Name == _focusFieldName &&
                   _selectedInstance != null && _selectedInstance.GetType() == _focusType;
        }

        private GUIContent LabelOf(FieldData field)
        {
            if (field.Label == null)
            {
                string text = field.Name;
                if (!string.IsNullOrEmpty(field.Tooltip)) text += " <color=#6E7682>ⓘ</color>";
                field.Label = new GUIContent(text, field.Tooltip);
            }
            return field.Label;
        }

        private Rect ToWindow(Rect inScroll)
        {
            return new Rect(inScroll.x + _inspectOrigin.x - _rightPanelScroll.x,
                            inScroll.y + _inspectOrigin.y - _rightPanelScroll.y, inScroll.width, inScroll.height);
        }

        private bool IconButtonLayout(string icon, GUIContent tooltip)
        {
            // As tall as a value field with its margins (2 + 22 + 2), so the icon centres on the field.
            bool clicked = GUILayout.Button(tooltip, _iconButtonStyle, GUILayout.Width(22), GUILayout.Height(26));
            if (Event.current.type == EventType.Repaint)
            {
                Rect r = GUILayoutUtility.GetLastRect();
                DrawIcon(new Rect(r.x + 4, r.y + (r.height - 14f) * 0.5f, 14, 14), icon, r.Contains(Event.current.mousePosition) ? T.Text : T.Changed);
            }
            return clicked;
        }

        private bool HandleNumericDrag(Rect rect, ref float value, bool isInt)
        {
            int controlID = GUIUtility.GetControlID(FocusType.Passive);
            Event e = Event.current;

        #if UNITY_EDITOR
            UnityEditor.EditorGUIUtility.AddCursorRect(rect, UnityEditor.MouseCursor.SlideArrow);
        #endif

            switch (e.GetTypeForControl(controlID))
            {
                case EventType.MouseDown:
                    if (rect.Contains(e.mousePosition) && e.button == 0)
                    {
                        GUIUtility.hotControl = controlID;
                        _dragAccumulator = value;
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == controlID)
                    {
                        float multiplier = e.shift ? 10f : (e.alt ? 0.1f : 1f);
                        if (isInt)
                        {
                            _dragAccumulator += e.delta.x * multiplier;
                            int newVal = Mathf.RoundToInt(_dragAccumulator);
                            if (newVal != Mathf.RoundToInt(value))
                            {
                                value = newVal;
                                e.Use();
                                return true;
                            }
                        }
                        else
                        {
                            value += e.delta.x * multiplier * 0.05f;
                            value = (float)Math.Round(value, 3);
                            e.Use();
                            return true;
                        }
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == controlID)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
            return false;
        }

        private void DrawNestedObjectField(FieldData field, int depth)
        {
            var so = _selectedInstance;
            bool changedInside = so != null && _tracker.HasChangesUnder(so, field.Path);

            GUILayout.BeginHorizontal();
            if (depth > 0) GUILayout.Space(depth * 12);

            if (field.Value == null)
            {
                GUILayout.Label(new GUIContent("<b>" + field.Name + "</b>  <color=#6E7682>none</color>", field.Tooltip), _richLabelGrayStyle);
                GUILayout.FlexibleSpace();
                if (field.IsManagedReference)
                {
                    if (GUILayout.Button("Choose type…", _miniButtonStyle, GUILayout.Width(96)))
                    {
                        OpenManagedTypeMenu(field, ToWindow(GUILayoutUtility.GetLastRect()));
                    }
                }
                else if (GUILayout.Button("Initialize", _miniButtonStyle, GUILayout.Width(70)))
                {
                    ApplyChange(field, Activator.CreateInstance(field.FieldType));
                    RebuildFields();
                }
                GUILayout.EndHorizontal();
                return;
            }

            Rect arrowRect = GUILayoutUtility.GetRect(16, 20, GUILayout.Width(16));
            DrawIcon(new Rect(arrowRect.x + 2, arrowRect.y + 5, 10, 10), field.IsExpanded ? "chevron_down" : "chevron_right", T.Text3);

            // The label toggles too. A small arrow is a needlessly small target when the whole
            // header reads as one clickable row, which is how the built-in Inspector behaves.
            if (GUILayout.Button(new GUIContent("<b>" + field.Name + "</b>", field.Tooltip), _richLabelWhiteStyle) ||
                (Event.current.type == EventType.MouseDown && Event.current.button == 0 && arrowRect.Contains(Event.current.mousePosition)))
            {
                ToggleExpanded(field);
                if (Event.current.type == EventType.MouseDown) Event.current.Use();
            }
            if (changedInside)
            {
                Rect dot = GUILayoutUtility.GetRect(10, 20, GUILayout.Width(10));
                DrawIcon(new Rect(dot.x + 1, dot.y + 6, 8, 8), "dot", T.Changed);
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(field.FieldType.Name, _miniLabelStyle);
            if (field.IsManagedReference && field.ListIndex < 0 && IconButtonLayout("more", CChangeType))
            {
                OpenManagedTypeMenu(field, ToWindow(GUILayoutUtility.GetLastRect()));
            }
            GUILayout.EndHorizontal();

            if (field.IsExpanded && field.Children != null)
            {
                foreach (var child in field.Children)
                {
                    DrawField(child, depth + 1);
                }
            }
        }

        // [SerializeReference]: pick which concrete class the field holds.
        private void OpenManagedTypeMenu(FieldData field, Rect anchor)
        {
            Type declared = field.Info != null ? field.Info.FieldType : field.FieldType;
            var items = new List<OverlayMenuItem>();
            items.Add(new OverlayMenuItem { Label = "None", Checked = field.Value == null, Run = () => { ApplyChange(field, null); RebuildFields(); } });
            foreach (Type t in ReflectionCache.GetAssignableConcreteTypes(declared))
            {
                Type chosen = t;
                items.Add(new OverlayMenuItem
                {
                    Label = t.Name, Checked = field.Value != null && field.Value.GetType() == t,
                    Run = () => { ApplyChange(field, Activator.CreateInstance(chosen)); RebuildFields(); }
                });
                if (items.Count > 40) break;
            }
            OpenMenu(anchor, items);
        }

        // Draws a field that references a ScriptableObject.
        // Displays the name of the referenced object (or "None' if null), and opens an object picker when clicked.
        // The picker lists all compatible ScriptableObjects in the project, allowing the user to select one or clear the reference.
        private void DrawReferenceField(FieldData field, int depth)
        {
            var currentSO = field.Value as ScriptableObject;
            string display = currentSO != null ? currentSO.name : "None";

            GUILayout.BeginVertical();

            if (GUILayout.Button(display, _flatButtonStyle, GUILayout.Height(20)))
            {
                if (_currentPickerTarget == field)
                {
                    _currentPickerTarget = null;
                }
                else
                {
                    _currentPickerTarget = field;
                    _currentPickerIndex = -1;
                }
            }

            if (_currentPickerTarget == field && _currentPickerIndex == -1)
            {
                DrawObjectPicker(field.FieldType, (selected) => {
                    ApplyChange(field, selected);
                    _currentPickerTarget = null;
                });
            }

            GUILayout.EndVertical();
        }

        // Generic drawer for UnityEngine.Object types that aren't ScriptableObjects.
        // Displays the name and type, and includes a ping button if it's a valid reference.
        private void DrawGenericUnityObjectField(FieldData field)
        {
            var obj = field.Value as UnityEngine.Object;
            string display = obj != null ? obj.name + "  (" + obj.GetType().Name + ")" : "None";

            GUILayout.BeginHorizontal();
            GUILayout.Label(display, _miniLabelStyle, GUILayout.ExpandWidth(true));

#if UNITY_EDITOR
            if (obj != null && GUILayout.Button("Ping", _miniButtonStyle, GUILayout.Width(45)))
            {
                UnityEditor.EditorGUIUtility.PingObject(obj);
            }
#endif
            GUILayout.EndHorizontal();
        }

        // Keyed by the serialized path, so expanded state survives a refresh and two fields with the
        // same display name never share it.
        private string GetFieldPath(FieldData field)
        {
            string path = field.Path ?? field.Name;
            if (_selectedInstance == null) return path;
            return _selectedInstance.GetInstanceID() + "." + path;
        }

        private void ToggleExpanded(FieldData field)
        {
            field.IsExpanded = !field.IsExpanded;
            _expandedStates[GetFieldPath(field)] = field.IsExpanded;
        }

        private void RestoreExpandedStates(List<FieldData> fields)
        {
            if (fields == null) return;
            foreach (var f in fields)
            {
                string path = GetFieldPath(f);
                if (_expandedStates.TryGetValue(path, out bool exp))
                {
                    f.IsExpanded = exp;
                }
                if (f.Children != null) RestoreExpandedStates(f.Children);
            }
        }
    }
}
