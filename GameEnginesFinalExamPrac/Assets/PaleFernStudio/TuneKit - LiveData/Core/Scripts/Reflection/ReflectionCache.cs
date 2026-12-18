// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LiveData.Core.Reflection
{
    /// <summary>
    /// Optimization layer that caches FieldInfo for types to avoid
    /// expensive reflection calls every frame or selection.
    /// </summary>
    public static class ReflectionCache
    {
        private static readonly Dictionary<Type, FieldInfo[]> _cache = new Dictionary<Type, FieldInfo[]>();
        private static readonly Dictionary<Type, MethodInfo[]> _methodCache = new Dictionary<Type, MethodInfo[]>();
        private static readonly Dictionary<MethodInfo, ParameterInfo[]> _paramCache = new Dictionary<MethodInfo, ParameterInfo[]>();

        /// <summary>Parameters of an action method, cached (GetParameters allocates a new array each call).</summary>
        public static ParameterInfo[] GetParameters(MethodInfo method)
        {
            ParameterInfo[] ps;
            if (!_paramCache.TryGetValue(method, out ps))
            {
                ps = method.GetParameters();
                _paramCache[method] = ps;
            }
            return ps;
        }

        /// <summary>
        /// Types an action parameter can have: each needs an input the overlay can draw and parse.
        /// </summary>
        public static bool IsSupportedParameter(Type t)
        {
            return t == typeof(int) || t == typeof(float) || t == typeof(double) || t == typeof(long) ||
                   t == typeof(bool) || t == typeof(string) || t.IsEnum;
        }

        /// <summary>
        /// Returns the parameterless methods marked with <see cref="LiveDataButtonAttribute"/>,
        /// cached per type for the same reason field lookup is: this runs from OnGUI.
        /// </summary>
        public static MethodInfo[] GetInvokableMethods(Type type)
        {
            if (type == null) return Array.Empty<MethodInfo>();

            MethodInfo[] cached;
            if (_methodCache.TryGetValue(type, out cached)) return cached;

            var found = new List<MethodInfo>();
            var all = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (var m in all)
            {
                if (!Attribute.IsDefined(m, typeof(LiveDataButtonAttribute))) continue;

                // Each parameter needs an input the overlay can draw. Skipping silently would leave
                // the author wondering where their button went, so say so once, at scan time.
                bool supported = true;
                foreach (var p in m.GetParameters())
                {
                    if (!IsSupportedParameter(p.ParameterType)) { supported = false; break; }
                }
                if (!supported)
                {
                    Debug.LogWarning("[LiveData] '" + type.Name + "." + m.Name +
                                     "' is marked with [LiveDataButton] but has a parameter the overlay cannot " +
                                     "offer an input for. Supported: int, float, double, long, bool, string and enums.");
                    continue;
                }

                found.Add(m);
            }

            found.Sort(CompareByOrder);

            cached = found.ToArray();
            _methodCache[type] = cached;
            return cached;
        }

        // List.Sort is not a stable sort, and Type.GetMethods makes no ordering guarantee either,
        // so comparing on Order alone leaves buttons with equal Order in an arbitrary sequence
        // that can differ between runs. Breaking ties on the method name makes the layout
        // deterministic, which is what someone laying out a debug menu actually needs.
        private static int CompareByOrder(MethodInfo a, MethodInfo b)
        {
            int ao = OrderOf(a);
            int bo = OrderOf(b);
            if (ao != bo) return ao.CompareTo(bo);
            return string.CompareOrdinal(a.Name, b.Name);
        }

        private static int OrderOf(MethodInfo m)
        {
            var attr = (LiveDataButtonAttribute)Attribute.GetCustomAttribute(m, typeof(LiveDataButtonAttribute));
            return attr != null ? attr.Order : 0;
        }

        /// <summary>
        /// Returns all editable fields for a given type, using the cache if available.
        /// </summary>
        public static FieldInfo[] GetEditableFields(Type type)
        {
            if (type == null) return Array.Empty<FieldInfo>();

            if (_cache.TryGetValue(type, out FieldInfo[] cachedFields))
            {
                return cachedFields;
            }

            // Find fields once. GetFields never returns a base class's PRIVATE fields, and a private
            // [SerializeField] on an abstract base (ItemData.cost under WeaponData) is the most common
            // shape of inherited game data - so walk the chain and ask each level for its own fields.
            // Base first, which is the order the built-in Inspector uses.
            var chain = new List<Type>();
            for (Type t = type; t != null && !IsEngineType(t); t = t.BaseType) chain.Add(t);
            chain.Reverse();

            var fields = chain
                .SelectMany(t => t.GetFields(BindingFlags.Instance | BindingFlags.Public |
                                             BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(IsEditable)
                .ToArray();

            _cache[type] = fields;
            return fields;
        }

        // ScriptableObject, MonoBehaviour, UnityEngine.Object and System.Object carry no user data.
        private static bool IsEngineType(Type t)
        {
            return t == typeof(object) || t == typeof(ScriptableObject) || t == typeof(MonoBehaviour) ||
                   t == typeof(Behaviour) || t == typeof(Component) || t == typeof(UnityEngine.Object);
        }

        private static bool IsEditable(FieldInfo field)
        {
            if (Attribute.IsDefined(field, typeof(HideInInspector))) return false;
            if (Attribute.IsDefined(field, typeof(LiveDataHideAttribute))) return false;

            if (field.IsPublic) return true;

            if (Attribute.IsDefined(field, typeof(SerializeField))) return true;

            return false;
        }

        private static readonly Dictionary<Type, Type[]> _concreteTypes = new Dictionary<Type, Type[]>();

        /// <summary>
        /// Classes a [SerializeReference] field of type <paramref name="baseType"/> can hold: concrete,
        /// serializable, with a parameterless constructor, and not engine types. Cached per base type.
        /// </summary>
        public static Type[] GetAssignableConcreteTypes(Type baseType)
        {
            Type[] cached;
            if (baseType == null) return Array.Empty<Type>();
            if (_concreteTypes.TryGetValue(baseType, out cached)) return cached;

            var found = new List<Type>();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name;
                if (name.StartsWith("System", StringComparison.Ordinal) || name.StartsWith("Unity", StringComparison.Ordinal) ||
                    name.StartsWith("mscorlib", StringComparison.Ordinal) || name.StartsWith("Mono.", StringComparison.Ordinal)) continue;

                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }

                foreach (var t in types)
                {
                    if (t.IsAbstract || t.IsInterface || t.IsGenericTypeDefinition || !t.IsClass) continue;
                    if (!baseType.IsAssignableFrom(t)) continue;
                    if (typeof(UnityEngine.Object).IsAssignableFrom(t)) continue;
                    if (!Attribute.IsDefined(t, typeof(SerializableAttribute))) continue;
                    if (t.GetConstructor(Type.EmptyTypes) == null) continue;
                    found.Add(t);
                }
            }
            found.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            cached = found.ToArray();
            _concreteTypes[baseType] = cached;
            return cached;
        }

        /// <summary>
        /// Clears the cache. Useful if scripts are recompiled hot.
        /// </summary>
        public static void Clear()
        {
            _cache.Clear();
            _methodCache.Clear();
            _paramCache.Clear();
            _concreteTypes.Clear();
        }
    }
}