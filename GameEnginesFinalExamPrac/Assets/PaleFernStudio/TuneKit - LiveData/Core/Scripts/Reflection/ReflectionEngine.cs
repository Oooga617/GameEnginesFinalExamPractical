// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using LiveData.Core.Model;
using UnityEngine;

namespace LiveData.Core.Reflection
{
    /// <summary>
    /// High-level engine that constructs the UI model (FieldData) from raw objects.
    /// </summary>
    public static class ReflectionEngine
    {
        /// <summary>
        /// Extract all editable fields from a target object, using cached reflection data.
        /// </summary>
        public static List<FieldData> GetInspectableFields(object target)
        {
            // Start the recursive extraction at depth 0 with no parent
            return GetInspectableFieldsRecursive(target, 0, null);
        }

        /// <summary>
        /// Writes <paramref name="newValue"/> into <paramref name="field"/> and propagates it up the
        /// parent chain until it reaches storage that is genuinely shared with the root object.
        /// </summary>
        /// <remarks>
        /// This is the single most failure-prone operation in the package, because .NET hands out
        /// copies of value types in two different places and each needs undoing differently.
        ///
        /// A nested struct arrives as a boxed copy, so the modified box must be reassigned into its
        /// parent through the parent's FieldInfo. A collection element also arrives as a boxed copy,
        /// but there is no FieldInfo for a list slot - the write has to go through the collection's
        /// indexer instead. Missing the second case is what makes edits to a List of structs appear
        /// to work and then vanish on save.
        ///
        /// Reference types are unaffected by all of this; the writes below are harmless no-ops for
        /// them, which is why the demo, whose data model is entirely classes, never exposed the bug.
        /// </remarks>
        public static void CommitValue(FieldData field, object newValue)
        {
            if (field == null) return;

            field.Value = newValue;

            if (field.Info != null && field.Target != null)
            {
                field.Info.SetValue(field.Target, newValue);
            }

            FieldData current = field;

            while (current.Parent != null)
            {
                FieldData parent = current.Parent;

                // Crossing a collection boundary. Write the element back into the slot it came from.
                if (current.ListIndex >= 0)
                {
                    var owner = parent.Value as IList;
                    if (owner != null && current.ListIndex < owner.Count)
                    {
                        owner[current.ListIndex] = current.Target;
                    }

                    // Keep going: the collection itself may live inside a struct.
                    current = parent;
                    continue;
                }

                // Nested struct. Reassign the modified copy into whatever holds it.
                if (parent.FieldType != null && parent.FieldType.IsValueType)
                {
                    parent.Value = current.Target;
                    if (parent.Info != null && parent.Target != null)
                    {
                        parent.Info.SetValue(parent.Target, current.Target);
                    }

                    current = parent;
                    continue;
                }

                // A reference-type parent already holds the live object. Nothing to write back.
                break;
            }
        }

        /// <summary>
        /// Finds the node with <paramref name="path"/> in a field tree built by
        /// <see cref="GetInspectableFields"/>. Null if it is not there (collapsed data is still built,
        /// so "not there" means the path does not exist).
        /// </summary>
        public static FieldData FindByPath(List<FieldData> roots, string path)
        {
            if (roots == null || string.IsNullOrEmpty(path)) return null;
            foreach (var f in roots)
            {
                if (f.Path == path) return f;
                if (f.Path != null && f.Children != null && path.StartsWith(f.Path + ".", StringComparison.Ordinal))
                {
                    var hit = FindByPath(f.Children, path);
                    if (hit != null) return hit;
                }
            }
            return null;
        }

        /// <summary>
        /// Writes <paramref name="value"/> to <paramref name="path"/> inside <paramref name="root"/>, through
        /// <see cref="CommitValue"/> so struct and collection write-back is honoured exactly as it is for
        /// an edit made in the UI.
        /// </summary>
        public static bool TrySetByPath(object root, string path, object value)
        {
            var fields = GetInspectableFields(root);

            FieldData node = FindByPath(fields, path);
            if (node != null && node.ListIndex < 0)
            {
                CommitValue(node, value);
                return true;
            }

            // A collection element. Primitive elements have no node of their own; element nodes of
            // custom types are replaced whole. Either way the write goes through the indexer.
            int marker = path.LastIndexOf(".Array.data[", StringComparison.Ordinal);
            if (marker < 0) return false;

            FieldData list = FindByPath(fields, path.Substring(0, marker));
            var collection = list != null ? list.Value as IList : null;
            int index;
            string token = path.Substring(marker + ".Array.data[".Length).TrimEnd(']');
            if (collection == null || !int.TryParse(token, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out index) || index < 0 || index >= collection.Count)
            {
                return false;
            }

            collection[index] = value;

            // The collection object itself is shared by reference, but if it sits inside a struct
            // the struct still has to be written back up the chain.
            if (list.Parent != null) CommitValue(list, collection);
            return true;
        }

        public static bool IsCustomSerializable(Type type)
        {
            if (type == null) return false;
            if (ValueCodec.IsLeaf(type)) return false; // Quaternion, Rect, AnimationCurve... are edited as one value
            bool isList = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
            bool isArray = type.IsArray;

            return Attribute.IsDefined(type, typeof(SerializableAttribute))
                   && !type.IsPrimitive
                   && !type.IsEnum
                   && type != typeof(string)
                   && !typeof(UnityEngine.Object).IsAssignableFrom(type)
                   && !isList
                   && !isArray
                   && type != typeof(Vector2)
                   && type != typeof(Vector3)
                   && type != typeof(Vector4)
                   && type != typeof(Color);
        }


        // Core recursive method that builds a list of FieldData for a given object, including nested objects up to a certain depth to prevent infinite recursion.
        private static List<FieldData> GetInspectableFieldsRecursive(object target, int depth, FieldData parent)
        {
            var results = new List<FieldData>();
            if (target == null) return results;

            Type type = target.GetType();
            var fields = ReflectionCache.GetEditableFields(type);

            foreach (var field in fields)
            {
                try
                {
                    object currentValue = field.GetValue(target);

                    var fieldData = new FieldData
                    {
                        Name = NicifyVariableName(field.Name),
                        FieldType = field.FieldType,
                        Info = field,
                        Value = currentValue,
                        IsReadOnly = field.IsInitOnly || field.IsLiteral,
                        IsExpanded = false,
                        Target = target,
                        Parent = parent,
                        Path = ValueWalker.Join(parent != null ? parent.Path : null, field.Name)
                    };

                    bool isList = field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition() == typeof(List<>);
                    bool isArray = field.FieldType.IsArray;

                    // [SerializeReference] fields hold whatever concrete type was chosen, so they are
                    // walked by the runtime type of the value rather than the declared field type.
                    bool isManagedRef = field.IsDefined(typeof(SerializeReference), false);
                    fieldData.IsManagedReference = isManagedRef;

                    bool isCustomSerializable = IsCustomSerializable(field.FieldType) || (isManagedRef && !isList && !isArray);

                    if (isList || isArray)
                    {
                        fieldData.IsList = isList;
                        fieldData.IsArray = isArray;
                        fieldData.ElementType = isArray ? field.FieldType.GetElementType() : field.FieldType.GetGenericArguments()[0];
                        fieldData.ListBuffers = new List<string>();

                        bool isElementCustom = IsCustomSerializable(fieldData.ElementType) || isManagedRef;
                        if (isElementCustom)
                        {
                            fieldData.Children = new List<FieldData>();
                        }

                        if (currentValue is System.Collections.IList collection)
                        {
                            int index = 0;
                            foreach (var item in collection)
                            {
                                fieldData.ListBuffers.Add(FormatValue(item));

                                if (isElementCustom && depth < 7)
                                {
                                    // A null element still gets a node: the UI addresses children by
                                    // element index, so skipping one shifted every later element onto
                                    // the wrong row.
                                    fieldData.Children.Add(MakeElement(fieldData, item, index, depth));
                                }
                                index++;
                            }
                        }
                    }
                    else if (isCustomSerializable)
                    {
                        fieldData.IsNestedObject = true;
                        fieldData.Children = new List<FieldData>();
                        if (isManagedRef && currentValue != null) fieldData.FieldType = currentValue.GetType();

                        if (currentValue != null && depth < 7)
                        {
                            fieldData.Children = GetInspectableFieldsRecursive(currentValue, depth + 1, fieldData);
                        }
                    }
                    else
                    {
                        InitializeBuffers(fieldData, currentValue);
                    }

                    // --- ATTRIBUTE PARSING ---
                    if (Attribute.IsDefined(field, typeof(RangeAttribute)))
                    {
                        var rangeAttr = (RangeAttribute)Attribute.GetCustomAttribute(field, typeof(RangeAttribute));
                        fieldData.HasRange = true;
                        fieldData.RangeMin = rangeAttr.min;
                        fieldData.RangeMax = rangeAttr.max;
                    }

                    if (Attribute.IsDefined(field, typeof(HeaderAttribute)))
                    {
                        var headerAttr = (HeaderAttribute)Attribute.GetCustomAttribute(field, typeof(HeaderAttribute));
                        fieldData.HeaderText = headerAttr.header;
                    }

                    if (Attribute.IsDefined(field, typeof(SpaceAttribute)))
                    {
                        var spaceAttr = (SpaceAttribute)Attribute.GetCustomAttribute(field, typeof(SpaceAttribute));
                        fieldData.SpaceBefore = spaceAttr.height;
                    }

                    if (Attribute.IsDefined(field, typeof(TooltipAttribute)))
                    {
                        var tooltipAttr = (TooltipAttribute)Attribute.GetCustomAttribute(field, typeof(TooltipAttribute));
                        fieldData.Tooltip = tooltipAttr.tooltip;
                    }

                    if (field.IsDefined(typeof(MultilineAttribute), true) || field.IsDefined(typeof(TextAreaAttribute), true))
                    {
                        fieldData.IsMultiline = true;
                    }

                    var category = (LiveDataCategoryAttribute)Attribute.GetCustomAttribute(field, typeof(LiveDataCategoryAttribute));
                    if (category != null) fieldData.Category = category.Name;
                    var step = (LiveDataStepAttribute)Attribute.GetCustomAttribute(field, typeof(LiveDataStepAttribute));
                    if (step != null && step.Step > 0f) fieldData.Step = step.Step;
                    var unit = (LiveDataUnitAttribute)Attribute.GetCustomAttribute(field, typeof(LiveDataUnitAttribute));
                    if (unit != null) fieldData.Unit = unit.Unit;
                    if (Attribute.IsDefined(field, typeof(LiveDataReadOnlyAttribute))) fieldData.IsReadOnly = true;

                    results.Add(fieldData);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[LiveData] Failed to inspect field '{field.Name}' on '{type.Name}': {e.Message}");
                }
            }

            return results;
        }

        private static FieldData MakeElement(FieldData listField, object item, int index, int depth)
        {
            var elementData = new FieldData
            {
                Name = "Element " + index,
                FieldType = item != null && listField.IsManagedReference ? item.GetType() : listField.ElementType,
                Value = item,
                Target = item,
                Parent = listField,
                ListIndex = index,
                Path = ValueWalker.Element(listField.Path, index),
                IsNestedObject = true,
                IsManagedReference = listField.IsManagedReference,
                IsExpanded = false
            };
            elementData.Children = item != null
                ? GetInspectableFieldsRecursive(item, depth + 1, elementData)
                : new List<FieldData>();
            return elementData;
        }

        public static void RebuildListChildren(FieldData listField, int depth)
        {
            if (!IsCustomSerializable(listField.ElementType) && !listField.IsManagedReference) return;

            if (listField.Value is System.Collections.IList collection)
            {
                var oldStates = new Dictionary<object, bool>();
                if (listField.Children != null)
                {
                    foreach(var c in listField.Children)
                    {
                        if (c.Value != null) oldStates[c.Value] = c.IsExpanded;
                    }
                }

                listField.Children = new List<FieldData>();
                int index = 0;
                foreach (var item in collection)
                {
                    var elementData = MakeElement(listField, item, index, depth);
                    bool expanded;
                    if (item != null && oldStates.TryGetValue(item, out expanded)) elementData.IsExpanded = expanded;
                    listField.Children.Add(elementData);
                    index++;
                }
            }
        }

        // Utility method to initialize string buffers for complex types like Vector3 or Color, which require multiple input fields in the editor.
        private static void InitializeBuffers(FieldData data, object value)
        {
            data.TempString = FormatValue(value);

            if (data.FieldType == typeof(Vector2))
            {
                var v = (Vector2)value;
                data.ComponentBuffers = new string[] { Num(v.x), Num(v.y) };
            }
            else if (data.FieldType == typeof(Vector3))
            {
                var v = (Vector3)value;
                data.ComponentBuffers = new string[] { Num(v.x), Num(v.y), Num(v.z) };
            }
            else if (data.FieldType == typeof(Vector4))
            {
                var v = (Vector4)value;
                data.ComponentBuffers = new string[] { Num(v.x), Num(v.y), Num(v.z), Num(v.w) };
            }
            else if (data.FieldType == typeof(Color))
            {
                var c = (Color)value;
                data.ComponentBuffers = new string[] { Num(c.r), Num(c.g), Num(c.b), Num(c.a) };
            }
            else if (data.FieldType == typeof(Vector2Int))
            {
                var v = (Vector2Int)value;
                data.ComponentBuffers = new string[] { Num(v.x), Num(v.y) };
            }
            else if (data.FieldType == typeof(Vector3Int))
            {
                var v = (Vector3Int)value;
                data.ComponentBuffers = new string[] { Num(v.x), Num(v.y), Num(v.z) };
            }
            else if (data.FieldType == typeof(Quaternion))
            {
                // Edited as angles, which is how people think about rotations.
                var e = ((Quaternion)value).eulerAngles;
                data.ComponentBuffers = new string[] { Num(e.x), Num(e.y), Num(e.z) };
            }
            else if (data.FieldType == typeof(Rect))
            {
                var r = (Rect)value;
                data.ComponentBuffers = new string[] { Num(r.x), Num(r.y), Num(r.width), Num(r.height) };
            }
            else if (data.FieldType == typeof(Bounds))
            {
                var b = (Bounds)value;
                data.ComponentBuffers = new string[]
                {
                    Num(b.center.x), Num(b.center.y), Num(b.center.z), Num(b.size.x), Num(b.size.y), Num(b.size.z)
                };
            }
        }

        /// <summary>
        /// Formats a value for an editable text buffer, always with the invariant culture.
        /// </summary>
        /// <remarks>
        /// The UI parses these buffers back with the invariant culture, so formatting them with the
        /// machine's culture corrupts data on any system that writes decimals with a comma: 3.91
        /// became "3,91", the input sanitiser dropped the comma, and the field silently committed
        /// 391 - on first display, without the user touching anything.
        /// </remarks>
        public static string FormatValue(object value)
        {
            if (value == null) return "";
            if (value is float fl) return Num(fl);
            if (value is double d) return Num(d);
            if (value is IFormattable f) return f.ToString(null, CultureInfo.InvariantCulture);
            return value.ToString();
        }

        /// <summary>
        /// Plain decimal text for a float: invariant culture, and never exponent notation. The input
        /// sanitiser only keeps digits, one dot and a leading minus, so "1E+07" would have been read
        /// back as 107.
        /// </summary>
        public static string Num(float v)
        {
            string s = v.ToString("R", CultureInfo.InvariantCulture);
            return s.IndexOf('E') < 0 ? s : v.ToString("0.#########", CultureInfo.InvariantCulture);
        }

        public static string Num(double v)
        {
            string s = v.ToString("R", CultureInfo.InvariantCulture);
            return s.IndexOf('E') < 0 ? s : v.ToString("0.#################", CultureInfo.InvariantCulture);
        }

        public static string Num(int v) { return v.ToString(CultureInfo.InvariantCulture); }
        public static string Num(long v) { return v.ToString(CultureInfo.InvariantCulture); }

        /// <summary>
        /// Converts variable names like "attackSpeed" or "m_Health" into "Attack Speed".
        /// Also used for method names when a button carries no explicit label.
        /// </summary>
        public static string NicifyVariableName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";

            // Remove prefixes
            if (name.StartsWith("m_") && name.Length > 2) name = name.Substring(2);
            else if (name.StartsWith("_") && name.Length > 1) name = name.Substring(1);

            // Insert spaces
            name = Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");

            // Capitalize
            if (name.Length > 0)
            {
                char[] chars = name.ToCharArray();
                chars[0] = char.ToUpper(chars[0]);
                return new string(chars);
            }
            return name;
        }
    }
}