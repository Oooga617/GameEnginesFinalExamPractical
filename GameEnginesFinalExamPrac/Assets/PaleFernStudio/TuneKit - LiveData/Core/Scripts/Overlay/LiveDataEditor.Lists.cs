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
using UnityEngine;
using LiveData.Core.Reflection;
using LiveData.Core.Persistence;
using LiveData.Core.Model;
using T = LiveData.Core.LiveDataTheme;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LiveData.Core
{
    public partial class LiveDataEditor
    {
        // Renders list and array fields, allowing expansion to show individual elements, inline editing for basic types, and handling null lists with an option to initialize.
        private void DrawListField(FieldData field, int depth)
        {
            var list = field.Value as System.Collections.IList;

            if (list == null)
            {
                GUILayout.BeginHorizontal();
                if (depth > 0) GUILayout.Space(depth * 10);

                string nullName = $"<b>{field.Name}</b> (Null)";
                if (!string.IsNullOrEmpty(field.Tooltip)) nullName += " <color=#777777>ⓘ</color>";

                GUILayout.Label(new GUIContent(nullName, field.Tooltip), _richLabelGrayStyle);

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Initialize", _miniButtonStyle, GUILayout.Width(70)))
                {
                    string snapshot = PersistenceEngine.CreateSnapshot(_selectedInstance);
                    if (field.IsArray) list = Array.CreateInstance(field.ElementType, 0);
                    else list = (System.Collections.IList)Activator.CreateInstance(field.FieldType);

                    ReflectionEngine.CommitValue(field, list);
                    RaiseFieldChanged(field, list);
                    _tracker.RecordWhole(_selectedInstance, "Created " + field.Name, snapshot);
                    UpdateDirtyState(_selectedInstance);
                }
                GUILayout.EndHorizontal();
                return;
            }

            GUILayout.BeginHorizontal();
            if (depth > 0) GUILayout.Space(depth * 10);

            Rect arrowRect = GUILayoutUtility.GetRect(16, 20, GUILayout.Width(16));
            DrawIcon(new Rect(arrowRect.x + 2, arrowRect.y + 5, 10, 10), field.IsExpanded ? "chevron_down" : "chevron_right", T.Text3);

            // The name toggles as well as the arrow, same as the nested-object header.
            if (GUILayout.Button(LabelOf(field), _richLabelWhiteStyle) ||
                (Event.current.type == EventType.MouseDown && Event.current.button == 0 && arrowRect.Contains(Event.current.mousePosition)))
            {
                ToggleExpanded(field);
                if (Event.current.type == EventType.MouseDown) Event.current.Use();
            }
            if (_selectedInstance != null && _tracker.HasChangesUnder(_selectedInstance, field.Path))
            {
                Rect dot = GUILayoutUtility.GetRect(10, 20, GUILayout.Width(10));
                DrawIcon(new Rect(dot.x + 1, dot.y + 6, 8, 8), "dot", T.Changed);
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(list.Count == 1 ? "1 item" : list.Count + " items", _miniLabelStyle);
            GUILayout.EndHorizontal();

            if (!field.IsExpanded) return;

            GUILayout.BeginHorizontal();
            if (depth > 0) GUILayout.Space(depth * 10);
            GUILayout.Space(10);

            GUILayout.BeginVertical();

            bool isCustomElement = ReflectionEngine.IsCustomSerializable(field.ElementType) || field.IsManagedReference;

            int start = 0, end = list.Count;
            if (list.Count > ListPageSize)
            {
                int pages = (list.Count + ListPageSize - 1) / ListPageSize;
                field.ListPage = Mathf.Clamp(field.ListPage, 0, pages - 1);
                start = field.ListPage * ListPageSize;
                end = Mathf.Min(list.Count, start + ListPageSize);

                GUILayout.BeginHorizontal();
                GUI.enabled = field.ListPage > 0;
                if (GUILayout.Button("◀", _miniButtonStyle, GUILayout.Width(24))) field.ListPage--;
                GUI.enabled = true;
                GUILayout.Label((start + 1) + "–" + end + " of " + list.Count, _miniLabelStyle);
                GUI.enabled = field.ListPage < pages - 1;
                if (GUILayout.Button("▶", _miniButtonStyle, GUILayout.Width(24))) field.ListPage++;
                GUI.enabled = true;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }

            for (int i = start; i < end && i < list.Count; i++)
            {
                GUILayout.BeginVertical();
                GUILayout.BeginHorizontal(_zebraStyleEven);

                Rect elLabelRect = GUILayoutUtility.GetRect(new GUIContent($"{i}."), _miniLabelStyle, GUILayout.Width(20));
                GUI.Label(elLabelRect, $"{i}.", _miniLabelStyle);

                object oldVal = list[i];
                object newVal = oldVal;
                bool changed = false;

                if (field.ElementType == typeof(int))
                {
                    float val = (int)oldVal;
                    if (HandleNumericDrag(elLabelRect, ref val, true))
                    {
                        int dragVal = Mathf.RoundToInt(val);
                        newVal = dragVal; changed = true;
                        field.ListBuffers[i] = ReflectionEngine.Num(dragVal);
                    }

                    string buff = field.ListBuffers[i];
                    string newBuff = GUILayout.TextField(buff, _searchFieldStyle, GUILayout.Width(60));
                    newBuff = SanitizeNumberInput(newBuff, true);
                    if (!changed) field.ListBuffers[i] = newBuff;
                    if (!changed && int.TryParse(newBuff, NumberStyles.Integer, CultureInfo.InvariantCulture, out int res) && res != (int)oldVal) { newVal = res; changed = true; }
                }
                else if (field.ElementType == typeof(float))
                {
                    float val = (float)oldVal;
                    if (HandleNumericDrag(elLabelRect, ref val, false))
                    {
                        newVal = val; changed = true;
                        field.ListBuffers[i] = ReflectionEngine.Num(val);
                    }

                    string buff = field.ListBuffers[i];
                    string newBuff = GUILayout.TextField(buff, _searchFieldStyle, GUILayout.Width(60));
                    newBuff = SanitizeNumberInput(newBuff, false);
                    if (!changed) field.ListBuffers[i] = newBuff;
                    if (!changed && float.TryParse(newBuff, NumberStyles.Float, CultureInfo.InvariantCulture, out float res) && Mathf.Abs(res - (float)oldVal) > 0.0001f) { newVal = res; changed = true; }
                }
                else if (field.ElementType == typeof(string))
                {
                    string sVal = GUILayout.TextField((string)oldVal ?? "", _searchFieldStyle, GUILayout.ExpandWidth(true));
                    if (sVal != (string)oldVal) { newVal = sVal; changed = true; }
                }
                else if (typeof(ScriptableObject).IsAssignableFrom(field.ElementType))
                {
                    var current = list[i] as ScriptableObject;
                    string name = current ? current.name : "None";
                    if (GUILayout.Button(name, _flatButtonStyle))
                    {
                        if (_currentPickerTarget == list && _currentPickerIndex == i) _currentPickerTarget = null;
                        else { _currentPickerTarget = list; _currentPickerIndex = i; }
                    }
                }
                else if (typeof(UnityEngine.Object).IsAssignableFrom(field.ElementType))
                {
                    var currentObj = list[i] as UnityEngine.Object;
                    string name = currentObj ? $"{currentObj.name} ({currentObj.GetType().Name})" : "None (null)";
                    GUILayout.Label(name, _miniLabelStyle, GUILayout.ExpandWidth(true));

        #if UNITY_EDITOR
                    if (currentObj != null && GUILayout.Button("Ping", _miniButtonStyle, GUILayout.Width(45)))
                    {
                        UnityEditor.EditorGUIUtility.PingObject(currentObj);
                    }
        #endif
                }
                else if (isCustomElement)
                {
                    if (oldVal == null)
                    {
                        GUILayout.Label("None", _miniLabelStyle, GUILayout.ExpandWidth(true));
                        if (field.IsManagedReference)
                        {
                            if (GUILayout.Button("Choose type…", _miniButtonStyle, GUILayout.Width(96)))
                            {
                                int index = i;
                                OpenElementTypeMenu(field, ToWindow(GUILayoutUtility.GetLastRect()), t => SetElement(list, field, index, Activator.CreateInstance(t)));
                            }
                        }
                        else if (GUILayout.Button("Initialize", _miniButtonStyle, GUILayout.Width(70)))
                        {
                            newVal = Activator.CreateInstance(field.ElementType);
                            changed = true;
                        }
                    }
                    else if (field.Children != null && i < field.Children.Count)
                    {
                        var elementData = field.Children[i];
                        string childArrow = elementData.IsExpanded ? "▼" : "▶";
                        if (GUILayout.Button(childArrow, GUI.skin.label, GUILayout.Width(20))) ToggleExpanded(elementData);

                        // The element's type name toggles too. It spans the rest of the row, so
                        // this turns a 20px arrow into the whole row being a hit target.
                        if (GUILayout.Button(oldVal.GetType().Name, _miniLabelStyle, GUILayout.ExpandWidth(true)))
                        {
                            ToggleExpanded(elementData);
                        }
                    }
                }

                if (changed)
                {
        #if UNITY_EDITOR
                    UnityEditor.Undo.RecordObject(_selectedInstance, "Change Collection Element");
        #endif
                    if (ValueCodec.IsLeaf(field.ElementType))
                    {
                        _tracker.RecordField(_selectedInstance, ValueWalker.Element(field.Path, i), field.Name + " [" + i + "]",
                                             ValueCodec.Format(oldVal), ValueCodec.Format(newVal));
                    }
                    list[i] = newVal;

                    if (isCustomElement)
                    {
                        ReflectionEngine.RebuildListChildren(field, 0);
                        RestoreExpandedStates(field.Children);
                    }

        #if UNITY_EDITOR
                    UnityEditor.EditorUtility.SetDirty(_selectedInstance);
        #endif
                    RaiseFieldChanged(field, list);
                    UpdateDirtyState(_selectedInstance);
                }

                GUILayout.FlexibleSpace();

                if (i > 0)
                {
                    if (GUILayout.Button("▲", _miniButtonStyle, GUILayout.Width(20))) { ReorderListElement(list, field, i, i - 1); break; }
                }
                else GUILayout.Space(24);

                if (i < list.Count - 1)
                {
                    if (GUILayout.Button("▼", _miniButtonStyle, GUILayout.Width(20))) { ReorderListElement(list, field, i, i + 1); break; }
                }
                else GUILayout.Space(24);

                Color oldC = GUI.color;
                GUI.color = new Color(1f, 0.6f, 0.6f);
                if (GUILayout.Button("×", _miniButtonStyle, GUILayout.Width(20)))
                {
                    RemoveListElement(list, field, i);
                    GUI.color = oldC;
                    GUILayout.EndHorizontal();
                    GUILayout.EndVertical();
                    break;
                }
                GUI.color = oldC;

                GUILayout.EndHorizontal();

                if (_currentPickerTarget == list && _currentPickerIndex == i)
                {
                    DrawObjectPicker(field.ElementType, (selected) => {
        #if UNITY_EDITOR
                        UnityEditor.Undo.RecordObject(_selectedInstance, "Change Collection Element");
        #endif
                        _tracker.RecordField(_selectedInstance, ValueWalker.Element(field.Path, i), field.Name + " [" + i + "]",
                                             ValueCodec.Format(list[i]), ValueCodec.Format(selected));
                        list[i] = selected;
        #if UNITY_EDITOR
                        UnityEditor.EditorUtility.SetDirty(_selectedInstance);
        #endif
                        RaiseFieldChanged(field, list);
                        UpdateDirtyState(_selectedInstance);
                        _currentPickerTarget = null;
                    });
                }

                if (isCustomElement && field.Children != null && i < field.Children.Count)
                {
                    var elementData = field.Children[i];
                    if (elementData.IsExpanded && elementData.Children != null && oldVal != null)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Space(20);
                        GUILayout.BeginVertical("box");
                        foreach (var child in elementData.Children)
                        {
                            DrawField(child, depth + 1);
                        }
                        GUILayout.EndVertical();
                        GUILayout.EndHorizontal();
                    }
                }

                GUILayout.EndVertical();
                GUILayout.Space(2);
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Add Item", _flatButtonStyle, GUILayout.Width(100)))
            {
                if (field.IsManagedReference)
                {
                    OpenElementTypeMenu(field, ToWindow(GUILayoutUtility.GetLastRect()), t => AddListElement(list, field, Activator.CreateInstance(t)));
                }
                else
                {
                    AddListElement(list, field, null);
                }
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void DrawObjectPicker(Type targetType, Action<ScriptableObject> onSelect)
        {
            GUILayout.BeginVertical("box");

            // "None" option
            if (GUILayout.Button("None (Null)", _itemStyle))
            {
                onSelect(null);
            }

            if (_groupedObjects != null)
            {
                foreach (var group in _groupedObjects)
                {
                    if (targetType.IsAssignableFrom(group.Key))
                    {
                        GUILayout.Label(group.Key.Name, _miniLabelStyle);

                        foreach (var candidate in group.Value)
                        {
                            // Prevent self-reference if same type
                            bool isSelf = (candidate == _selectedInstance && targetType == _selectedInstance.GetType());

                            // Highlight button
                            if (GUILayout.Button(candidate.name, _flatButtonStyle))
                            {
                                onSelect(candidate);
                            }
                        }
                    }
                }
            }
            GUILayout.EndVertical();
        }

        // [SerializeReference] collections: choose the concrete class of an element.
        private void OpenElementTypeMenu(FieldData field, Rect anchor, Action<Type> onPick)
        {
            var items = new List<OverlayMenuItem>();
            foreach (Type t in ReflectionCache.GetAssignableConcreteTypes(field.ElementType))
            {
                Type chosen = t;
                items.Add(new OverlayMenuItem { Label = t.Name, Run = () => onPick(chosen) });
                if (items.Count >= 40) break;
            }
            if (items.Count == 0) items.Add(new OverlayMenuItem { Label = "No serializable classes implement " + field.ElementType.Name, Enabled = false });
            OpenMenu(anchor, items);
        }

        private void SetElement(System.Collections.IList list, FieldData field, int index, object value)
        {
            string snapshot = PersistenceEngine.CreateSnapshot(_selectedInstance);
            list[index] = value;
            ReflectionEngine.RebuildListChildren(field, 0);
            RestoreExpandedStates(field.Children);
            _tracker.RecordWhole(_selectedInstance, "Set " + field.Name + " [" + index + "]", snapshot);
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_selectedInstance);
#endif
            RaiseFieldChanged(field, list);
            UpdateDirtyState(_selectedInstance);
        }

        private void AddListElement(System.Collections.IList list, FieldData field, object chosenItem)
        {
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(_selectedInstance, "Add Collection Element");
#endif
            string snapshot = PersistenceEngine.CreateSnapshot(_selectedInstance);
            object newItem = chosenItem;
            string newBuffer = "";

            if (chosenItem != null) { }
            else if (field.ElementType == typeof(int)) { newItem = 0; newBuffer = "0"; }
            else if (field.ElementType == typeof(float)) { newItem = 0f; newBuffer = "0"; }
            else if (field.ElementType == typeof(string)) { newItem = "New Item"; newBuffer = "New Item"; }
            else if (typeof(ScriptableObject).IsAssignableFrom(field.ElementType)) { newItem = null; newBuffer = ""; }
            else if (field.ElementType.IsValueType || field.ElementType.GetConstructor(Type.EmptyTypes) != null)
            {
                newItem = Activator.CreateInstance(field.ElementType);
            }

            if (field.IsArray)
            {
                Array oldArray = (Array)list;
                int oldSize = oldArray != null ? oldArray.Length : 0;
                Array newArray = Array.CreateInstance(field.ElementType, oldSize + 1);
                if (oldArray != null) Array.Copy(oldArray, newArray, oldSize);
                newArray.SetValue(newItem, oldSize);

                // Through CommitValue, not straight onto the selected asset: an array nested in a
                // class or struct belongs to that object, and a struct also needs writing back.
                ReflectionEngine.CommitValue(field, newArray);
                list = newArray;
            }
            else
            {
                list.Add(newItem);
            }

            field.ListBuffers.Add(newBuffer);

            if (ReflectionEngine.IsCustomSerializable(field.ElementType) || field.IsManagedReference)
            {
                ReflectionEngine.RebuildListChildren(field, 0);
                RestoreExpandedStates(field.Children);
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_selectedInstance);
#endif
            RaiseFieldChanged(field, field.Value);
            _tracker.RecordWhole(_selectedInstance, "Added an element to " + field.Name, snapshot);
            UpdateDirtyState(_selectedInstance);
        }

        private void ReorderListElement(System.Collections.IList list, FieldData field, int indexA, int indexB)
        {
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(_selectedInstance, "Reorder Collection Element");
#endif
            string snapshot = PersistenceEngine.CreateSnapshot(_selectedInstance);
            object temp = list[indexA];
            string tempBuff = field.ListBuffers[indexA];

            if (field.IsArray)
            {
                Array arr = (Array)list;
                arr.SetValue(arr.GetValue(indexB), indexA);
                arr.SetValue(temp, indexB);
            }
            else
            {
                list[indexA] = list[indexB];
                list[indexB] = temp;
            }

            field.ListBuffers[indexA] = field.ListBuffers[indexB];
            field.ListBuffers[indexB] = tempBuff;

            _currentPickerTarget = null;

            if (ReflectionEngine.IsCustomSerializable(field.ElementType) || field.IsManagedReference)
            {
                ReflectionEngine.RebuildListChildren(field, 0);
                RestoreExpandedStates(field.Children);
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_selectedInstance);
#endif
            RaiseFieldChanged(field, field.Value);
            _tracker.RecordWhole(_selectedInstance, "Reordered " + field.Name, snapshot);
            UpdateDirtyState(_selectedInstance);
        }

        // Remove element at index, shifting others down. For arrays, creates a new array instance.
        private void RemoveListElement(System.Collections.IList list, FieldData field, int index)
        {
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(_selectedInstance, "Remove Collection Element");
#endif
            string snapshot = PersistenceEngine.CreateSnapshot(_selectedInstance);
            if (field.IsArray)
            {
                Array oldArray = (Array)list;
                Array newArray = Array.CreateInstance(field.ElementType, oldArray.Length - 1);

                if (index > 0)
                    Array.Copy(oldArray, 0, newArray, 0, index);
                if (index < oldArray.Length - 1)
                    Array.Copy(oldArray, index + 1, newArray, index, oldArray.Length - index - 1);

                ReflectionEngine.CommitValue(field, newArray);
                list = newArray;
            }
            else
            {
                list.RemoveAt(index);
            }

            field.ListBuffers.RemoveAt(index);
            _currentPickerTarget = null;

            if (ReflectionEngine.IsCustomSerializable(field.ElementType) || field.IsManagedReference)
            {
                ReflectionEngine.RebuildListChildren(field, 0);
                RestoreExpandedStates(field.Children);
            }

#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_selectedInstance);
#endif
            RaiseFieldChanged(field, field.Value);
            _tracker.RecordWhole(_selectedInstance, "Removed an element from " + field.Name, snapshot);
            UpdateDirtyState(_selectedInstance);
        }

        // Helper to cycle objects in lists
        private void CycleListObject(System.Collections.IList list, int index, Type type)
        {
            if (_groupedObjects == null) return;

            var candidates = new List<ScriptableObject>();
            foreach(var kvp in _groupedObjects)
            {
                if (type.IsAssignableFrom(kvp.Key)) candidates.AddRange(kvp.Value);
            }

            if (candidates.Count == 0) return;

            var current = list[index] as ScriptableObject;
            int currentIdx = candidates.IndexOf(current);
            int nextIdx = (currentIdx + 1) % candidates.Count;
            list[index] = candidates[nextIdx];
        }

        // --- DRAWERS ---
    }
}
