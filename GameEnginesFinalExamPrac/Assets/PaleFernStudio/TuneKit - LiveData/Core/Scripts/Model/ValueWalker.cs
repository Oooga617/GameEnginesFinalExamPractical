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
using LiveData.Core.Reflection;

namespace LiveData.Core.Model
{
    /// <summary>
    /// Reads an object as a flat map of <c>field path → value text</c>, visiting exactly the fields the
    /// overlay shows.
    /// </summary>
    /// <remarks>
    /// Paths use the editor's serialized-property format (<c>waves.Array.data[2].count</c>), so a path
    /// recorded at runtime can be applied in the editor through <c>SerializedObject</c> unchanged.
    /// Collections also record their size as <c>list.Array.size</c>, which is how an added or removed
    /// element shows up as a change.
    /// </remarks>
    public static class ValueWalker
    {
        private const int MaxDepth = 7; // same limit as the overlay's field tree

        /// <summary>Adds every leaf of <paramref name="root"/> to <paramref name="into"/>.</summary>
        public static void Flatten(object root, Dictionary<string, string> into)
        {
            if (root == null || into == null) return;
            WalkObject(root, null, 0, into);
        }

        /// <summary>Joins a parent path and a member name.</summary>
        public static string Join(string parent, string name)
        {
            return string.IsNullOrEmpty(parent) ? name : parent + "." + name;
        }

        /// <summary>The path of element <paramref name="index"/> of the collection at <paramref name="listPath"/>.</summary>
        public static string Element(string listPath, int index)
        {
            return listPath + ".Array.data[" + index.ToString(CultureInfo.InvariantCulture) + "]";
        }

        /// <summary>
        /// Reads the value at <paramref name="path"/>. <paramref name="type"/> is the declared type of
        /// that slot (the element type for a collection element).
        /// </summary>
        public static bool TryGet(object root, string path, out object value, out Type type)
        {
            value = null;
            type = null;
            if (root == null || string.IsNullOrEmpty(path)) return false;

            object current = root;
            Type currentType = root.GetType();
            string[] parts = path.Split('.');

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];

                if (part == "Array")
                {
                    if (i + 1 >= parts.Length) return false;
                    string next = parts[++i];
                    var list = current as IList;
                    if (list == null) return false;

                    if (next == "size") { value = list.Count; type = typeof(int); return i == parts.Length - 1; }

                    int index;
                    if (!TryParseIndex(next, out index) || index < 0 || index >= list.Count) return false;
                    current = list[index];
                    currentType = ElementType(currentType);
                    continue;
                }

                if (current == null) return false;
                FieldInfo field = FindField(current.GetType(), part);
                if (field == null) return false;
                current = field.GetValue(current);
                currentType = field.FieldType;
            }

            value = current;
            type = currentType;
            return true;
        }

        public static Type ElementType(Type collectionType)
        {
            if (collectionType == null) return null;
            if (collectionType.IsArray) return collectionType.GetElementType();
            if (collectionType.IsGenericType) return collectionType.GetGenericArguments()[0];
            return typeof(object);
        }

        // --- walking ---

        private static void WalkObject(object obj, string prefix, int depth, Dictionary<string, string> into)
        {
            foreach (FieldInfo field in ReflectionCache.GetEditableFields(obj.GetType()))
            {
                object value;
                try { value = field.GetValue(obj); }
                catch (Exception) { continue; }
                WalkValue(value, field.FieldType, Join(prefix, field.Name), depth, into);
            }
        }

        private static void WalkValue(object value, Type declared, string path, int depth, Dictionary<string, string> into)
        {
            if (IsCollection(declared))
            {
                var list = value as IList;
                if (list == null) { into[path + ".Array.size"] = "null"; return; }

                into[path + ".Array.size"] = list.Count.ToString(CultureInfo.InvariantCulture);
                if (depth >= MaxDepth) return;

                Type elementType = ElementType(declared);
                for (int i = 0; i < list.Count; i++)
                {
                    WalkValue(list[i], elementType, Element(path, i), depth + 1, into);
                }
                return;
            }

            Type runtime = value != null ? value.GetType() : declared;

            if (ValueCodec.IsLeaf(declared) || ValueCodec.IsLeaf(runtime))
            {
                into[path] = ValueCodec.Format(value);
                return;
            }

            if (value == null) { into[path] = "null"; return; }

            // The runtime type, so a [SerializeReference] field declared as an interface is walked
            // as whatever concrete class it actually holds.
            if (depth < MaxDepth && ReflectionEngine.IsCustomSerializable(runtime))
            {
                WalkObject(value, path, depth + 1, into);
            }
        }

        private static bool IsCollection(Type t)
        {
            return t != null && (t.IsArray || (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>)));
        }

        private static FieldInfo FindField(Type type, string name)
        {
            foreach (FieldInfo f in ReflectionCache.GetEditableFields(type))
            {
                if (f.Name == name) return f;
            }
            return null;
        }

        private static bool TryParseIndex(string token, out int index)
        {
            index = -1;
            if (!token.StartsWith("data[", StringComparison.Ordinal) || !token.EndsWith("]", StringComparison.Ordinal)) return false;
            return int.TryParse(token.Substring(5, token.Length - 6), NumberStyles.Integer, CultureInfo.InvariantCulture, out index);
        }
    }
}
