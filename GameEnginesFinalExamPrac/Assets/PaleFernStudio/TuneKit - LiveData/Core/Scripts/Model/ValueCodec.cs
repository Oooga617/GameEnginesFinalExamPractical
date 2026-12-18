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
using System.Text;
using LiveData.Core.Reflection;
using UnityEngine;

namespace LiveData.Core.Model
{
    /// <summary>
    /// Turns any value the overlay can edit into text and back, independently of the machine's
    /// regional settings.
    /// </summary>
    /// <remarks>
    /// Change tracking, per-field revert and history all compare and restore values through this
    /// one format, so it has to be lossless for every supported type and must never depend on the
    /// current culture (see <see cref="ReflectionEngine.Num(float)"/> for why that matters).
    /// Components are separated with ';' so the text never collides with a decimal separator.
    /// </remarks>
    public static class ValueCodec
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>True for types stored as a single value rather than walked into.</summary>
        public static bool IsLeaf(Type t)
        {
            if (t == null) return false;
            return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)
                || t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Vector4)
                || t == typeof(Vector2Int) || t == typeof(Vector3Int) || t == typeof(Color) || t == typeof(Color32)
                || t == typeof(Quaternion) || t == typeof(Rect) || t == typeof(Bounds) || t == typeof(LayerMask)
                || t == typeof(AnimationCurve)
                || typeof(UnityEngine.Object).IsAssignableFrom(t);
        }

        public static string Format(object value)
        {
            if (value == null) return "null";

            // UnityEngine.Object overloads ==; a destroyed object is not a C# null.
            var unityObject = value as UnityEngine.Object;
            if (unityObject != null) return "ref:" + unityObject.GetInstanceID().ToString(Inv);
            if (value is UnityEngine.Object) return "null";

            if (value is float f) return ReflectionEngine.Num(f);
            if (value is double d) return ReflectionEngine.Num(d);
            if (value is bool b) return b ? "true" : "false";
            if (value is string s) return s;
            if (value is Enum) return value.ToString();
            if (value is Vector2 v2) return J(v2.x, v2.y);
            if (value is Vector3 v3) return J(v3.x, v3.y, v3.z);
            if (value is Vector4 v4) return J(v4.x, v4.y, v4.z, v4.w);
            if (value is Vector2Int i2) return i2.x.ToString(Inv) + ";" + i2.y.ToString(Inv);
            if (value is Vector3Int i3) return i3.x.ToString(Inv) + ";" + i3.y.ToString(Inv) + ";" + i3.z.ToString(Inv);
            if (value is Color c) return J(c.r, c.g, c.b, c.a);
            if (value is Color32 c32) return c32.r + ";" + c32.g + ";" + c32.b + ";" + c32.a;
            if (value is Quaternion q) return J(q.x, q.y, q.z, q.w);
            if (value is Rect r) return J(r.x, r.y, r.width, r.height);
            if (value is Bounds bo) return J(bo.center.x, bo.center.y, bo.center.z, bo.size.x, bo.size.y, bo.size.z);
            if (value is LayerMask lm) return lm.value.ToString(Inv);
            if (value is AnimationCurve curve) return FormatCurve(curve);
            if (value is IFormattable fo) return fo.ToString(null, Inv);
            return value.ToString();
        }

        public static bool TryParse(string text, Type t, out object value)
        {
            value = null;
            if (t == null || text == null) return false;

            try
            {
                if (typeof(UnityEngine.Object).IsAssignableFrom(t))
                {
                    if (text == "null") return true; // value stays null
                    if (!text.StartsWith("ref:", StringComparison.Ordinal)) return false;
                    int id = int.Parse(text.Substring(4), Inv);
                    value = ObjectFromId(id);
                    return value != null;
                }

                if (t == typeof(string)) { value = text; return true; }
                if (t == typeof(bool)) { value = text == "true" || text == "True"; return true; }
                if (t.IsEnum) { value = Enum.Parse(t, text); return true; }
                if (t == typeof(float)) { value = float.Parse(text, NumberStyles.Float, Inv); return true; }
                if (t == typeof(double)) { value = double.Parse(text, NumberStyles.Float, Inv); return true; }
                if (t == typeof(decimal)) { value = decimal.Parse(text, NumberStyles.Float, Inv); return true; }
                if (t.IsPrimitive) { value = Convert.ChangeType(decimal.Parse(text, NumberStyles.Float, Inv), t, Inv); return true; }

                if (t == typeof(AnimationCurve)) { value = ParseCurve(text); return value != null; }

                float[] p = F(text);
                if (t == typeof(Vector2)) { value = new Vector2(p[0], p[1]); return true; }
                if (t == typeof(Vector3)) { value = new Vector3(p[0], p[1], p[2]); return true; }
                if (t == typeof(Vector4)) { value = new Vector4(p[0], p[1], p[2], p[3]); return true; }
                if (t == typeof(Vector2Int)) { value = new Vector2Int((int)p[0], (int)p[1]); return true; }
                if (t == typeof(Vector3Int)) { value = new Vector3Int((int)p[0], (int)p[1], (int)p[2]); return true; }
                if (t == typeof(Color)) { value = new Color(p[0], p[1], p[2], p[3]); return true; }
                if (t == typeof(Color32)) { value = new Color32((byte)p[0], (byte)p[1], (byte)p[2], (byte)p[3]); return true; }
                if (t == typeof(Quaternion)) { value = new Quaternion(p[0], p[1], p[2], p[3]); return true; }
                if (t == typeof(Rect)) { value = new Rect(p[0], p[1], p[2], p[3]); return true; }
                if (t == typeof(Bounds)) { value = new Bounds(new Vector3(p[0], p[1], p[2]), new Vector3(p[3], p[4], p[5])); return true; }
                if (t == typeof(LayerMask)) { value = (LayerMask)(int)p[0]; return true; }
            }
            catch (Exception) // FormatException, OverflowException, ArgumentException, IndexOutOfRange
            {
                value = null;
                return false;
            }

            return false;
        }

        /// <summary>
        /// A value that is safe to store in an asset: reference-type values that the overlay edits in
        /// place (currently only AnimationCurve) are copied, so a restored baseline is never shared.
        /// </summary>
        public static object Copy(object value)
        {
            var curve = value as AnimationCurve;
            if (curve != null) return new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
            return value;
        }

        // --- helpers ---

        private static string J(params float[] values)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(ReflectionEngine.Num(values[i]));
            }
            return sb.ToString();
        }

        private static float[] F(string text)
        {
            string[] parts = text.Split(';');
            var result = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++) result[i] = float.Parse(parts[i], NumberStyles.Float, Inv);
            return result;
        }

        private static string FormatCurve(AnimationCurve curve)
        {
            var sb = new StringBuilder("curve:");
            sb.Append((int)curve.preWrapMode).Append(';').Append((int)curve.postWrapMode);
            foreach (var k in curve.keys)
            {
                sb.Append('|').Append(J(k.time, k.value, k.inTangent, k.outTangent));
            }
            return sb.ToString();
        }

        private static AnimationCurve ParseCurve(string text)
        {
            if (!text.StartsWith("curve:", StringComparison.Ordinal)) return null;
            string[] parts = text.Substring(6).Split('|');
            string[] wrap = parts[0].Split(';');
            var keys = new List<Keyframe>();
            for (int i = 1; i < parts.Length; i++)
            {
                float[] k = F(parts[i]);
                keys.Add(new Keyframe(k[0], k[1], k[2], k[3]));
            }
            return new AnimationCurve(keys.ToArray())
            {
                preWrapMode = (WrapMode)int.Parse(wrap[0], Inv),
                postWrapMode = (WrapMode)int.Parse(wrap[1], Inv)
            };
        }

        // Unity 6.3 marks the int overloads obsolete in favour of EntityId, which 6.0 - the version
        // floor - does not have. They still work.
#pragma warning disable 0618
        internal static UnityEngine.Object ObjectFromId(int id)
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.InstanceIDToObject(id);
#else
            return Resources.InstanceIDToObject(id);
#endif
        }
#pragma warning restore 0618
    }
}
