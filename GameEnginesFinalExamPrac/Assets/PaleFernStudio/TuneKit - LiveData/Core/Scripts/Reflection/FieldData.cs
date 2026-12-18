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

namespace LiveData.Core.Reflection
{
    /// <summary>
    /// Data structure representing a field of a ScriptableObject, including its metadata, value, hierarchy information for nested objects,
    /// and editor state for display in the LiveData editor.
    /// </summary>

    public class FieldData
    {
        public string Name;
        public object Value;
        public Type FieldType;
        public FieldInfo Info;
        public bool IsReadOnly;

        // --- Hierarchy & Struct Bubbling ---
        public object Target;
        public FieldData Parent;

        // Serialized-property path from the root object, e.g. "waves.Array.data[2].count". The one
        // stable address of this value: change tracking, revert, history and comparisons use it.
        public string Path;

        // [SerializeReference]: the value's type is chosen at edit time, not fixed by the field.
        public bool IsManagedReference;

        // [LiveDataCategory], [LiveDataStep], [LiveDataUnit].
        public string Category;
        public float Step;
        public string Unit;

        // IMGUI control name, created on first use by fields that need to know when they have focus.
        public string ControlName;

        // The label drawn for this field, built once instead of on every IMGUI event.
        public UnityEngine.GUIContent Label;

        public bool IsNestedObject;
        public List<FieldData> Children;

        /// <summary>
        /// Index of this node within its parent collection, or -1 when this is an ordinary field.
        /// </summary>
        /// <remarks>
        /// Load-bearing. A collection element of a value type is handed to us as a boxed copy, and
        /// there is no FieldInfo for a list slot, so the usual parent-chain write-back has nothing
        /// to write through. Without this index the edit is applied to the box and then discarded,
        /// silently, while the UI continues to display the new value.
        /// </remarks>
        public int ListIndex = -1;

        // --- Editor State ---
        public string TempString;
        /// <summary>The boxed enum value <see cref="TempString"/> was made from (enum fields only).</summary>
        public object EnumLabelFor;
        public string[] ComponentBuffers;

        // --- Collection Support ---
        public bool IsList;
        public bool IsArray;
        public Type ElementType;
        public List<string> ListBuffers;

        // --- Attributes ---
        public bool HasRange;
        public float RangeMin;
        public float RangeMax;
        public string HeaderText;
        public float SpaceBefore;
        public string Tooltip;
        public bool IsMultiline;

        // --- UI State ---
        public bool IsExpanded;

        // Which page of a long collection the overlay is showing. UI state, like IsExpanded.
        public int ListPage;
    }
}