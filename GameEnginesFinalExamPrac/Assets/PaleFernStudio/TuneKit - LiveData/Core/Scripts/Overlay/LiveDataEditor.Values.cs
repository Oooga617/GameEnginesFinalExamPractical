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
using LiveData.Core.Model;
using LiveData.Core.Reflection;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    // Value editors. Numbers are always shown and read with a dot and never in exponent form (see
    // ReflectionEngine.Num), and accept expressions: "+10%", "*1.5", "/2", "=100/3".
    public partial class LiveDataEditor
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// A number text field. Plain numbers commit as they are typed; an expression shows its
        /// result and commits on Enter, or when the field is left. Returns true with the new value
        /// when something was committed.
        /// </summary>
        private bool NumberInput(FieldData field, double current, bool isInt, float width, out double result)
        {
            result = current;
            if (field.ControlName == null) field.ControlName = "LDNum_" + field.Path;

            // Read Enter before the text field sees it: the field uses the key event itself, so a check
            // made after it never fired and Enter did nothing.
            Event e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) &&
                         GUI.GetNameOfFocusedControl() == field.ControlName;

            string before = field.TempString ?? "";
            GUI.SetNextControlName(field.ControlName);
            string text = GUILayout.TextField(before, _searchFieldStyle, GUILayout.Width(width));
            bool focused = GUI.GetNameOfFocusedControl() == field.ControlName;

            if (NumberExpression.IsExpression(text))
            {
                field.TempString = text;
                double value;
                bool ok = NumberExpression.TryEvaluate(text, current, out value);
                if (ok && isInt) value = Math.Round(value);
                string shown = ok ? (isInt ? ((long)value).ToString(Inv) : ReflectionEngine.Num(value)) : null;
                GUILayout.Label(ok ? "= " + shown : "…", _unitStyle, GUILayout.Width(80));

                if (enter)
                {
                    if (e.type != EventType.Used) e.Use();
                    if (!ok) return false;
                    result = value;
                    field.TempString = shown;
                    return true;
                }
                // Leaving the field commits a finished expression, as the Inspector does; an unfinished
                // one ("7+") is dropped rather than left as odd text.
                if (!focused && e.type == EventType.Repaint)
                {
                    field.TempString = ok ? shown : ReflectionEngine.FormatValue(field.Value);
                    if (ok) { result = value; return true; }
                }
                return false;
            }

            string clean = SanitizeNumberInput(text, isInt);
            if (clean == before) return false;
            field.TempString = clean;
            double parsed;
            if (double.TryParse(clean, NumberStyles.Float, Inv, out parsed) && Math.Abs(parsed - current) > 1e-7)
            {
                result = parsed;
                return true;
            }
            return false;
        }

        private void DrawIntField(FieldData field)
        {
            if (field.HasRange)
            {
                int current = (int)field.Value;
                int newVal = Mathf.RoundToInt(GUILayout.HorizontalSlider(current, field.RangeMin, field.RangeMax));
                GUILayout.Label(ReflectionEngine.Num(newVal), _miniLabelStyle, GUILayout.Width(40));
                if (newVal != current)
                {
                    field.TempString = ReflectionEngine.Num(newVal);
                    ApplyChange(field, newVal);
                }
                return;
            }

            double result;
            if (NumberInput(field, (int)field.Value, true, 80, out result))
            {
                ApplyChange(field, (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, result)));
            }
        }

        private void DrawLongField(FieldData field)
        {
            double result;
            if (NumberInput(field, (long)field.Value, true, 140, out result)) ApplyChange(field, (long)result);
        }

        private void DrawDoubleField(FieldData field)
        {
            double result;
            if (NumberInput(field, (double)field.Value, false, 140, out result)) ApplyChange(field, result);
        }

        private void DrawFloatField(FieldData field)
        {
            if (field.HasRange)
            {
                float current = (float)field.Value;
                float newVal = GUILayout.HorizontalSlider(current, field.RangeMin, field.RangeMax);
                GUILayout.Label(newVal.ToString("F2", Inv), _miniLabelStyle, GUILayout.Width(40));
                if (Math.Abs(newVal - current) > 0.001f)
                {
                    field.TempString = ReflectionEngine.Num(newVal);
                    ApplyChange(field, newVal);
                }
                return;
            }

            double result;
            if (NumberInput(field, (float)field.Value, false, 80, out result)) ApplyChange(field, (float)result);
        }

        // Keeps digits, a leading minus and (for decimals) one decimal point. A typed comma is taken as
        // the decimal point, since that is what people on comma-decimal systems will type. Returns the
        // input itself when it is already clean, which is every event on which nothing was typed, so
        // the common path allocates nothing.
        private string SanitizeNumberInput(string input, bool isInt)
        {
            if (input == null) return "";
            if (IsCleanNumber(input, isInt)) return input;

            var clean = new System.Text.StringBuilder(input.Length);
            bool hasDot = false;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '-' && i == 0) { clean.Append(c); continue; }
                if (c >= '0' && c <= '9') clean.Append(c);
                else if (!isInt && (c == '.' || c == ',') && !hasDot) { clean.Append('.'); hasDot = true; }
            }

            string s = clean.ToString();
            if (s.Length > 1 && s[0] == '0' && s[1] != '.') s = s.Substring(1);
            if (s.Length > 2 && s[0] == '-' && s[1] == '0' && s[2] != '.') s = "-" + s.Substring(2);
            return s;
        }

        private static bool IsCleanNumber(string s, bool isInt)
        {
            bool hasDot = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '0' && c <= '9') continue;
                if (c == '-' && i == 0) continue;
                if (!isInt && c == '.' && !hasDot) { hasDot = true; continue; }
                return false;
            }
            if (s.Length > 1 && s[0] == '0' && s[1] != '.') return false;
            if (s.Length > 2 && s[0] == '-' && s[1] == '0' && s[2] != '.') return false;
            return true;
        }

        private void DrawEnumField(FieldData field)
        {
            var current = (Enum)field.Value;
            Rect r = GUILayoutUtility.GetRect(GUIContent.none, _dropdownStyle, GUILayout.Height(20), GUILayout.MinWidth(90), GUILayout.MaxWidth(220));
            bool open = GUI.Button(r, EnumLabel(field, current), _dropdownStyle);
            DrawIcon(new Rect(r.xMax - 16, r.y + (r.height - 10) * 0.5f, 10, 10), "chevron_down", T.Text3);
            if (!open) return;

            Rect anchor = ToWindow(r);
            Type type = field.FieldType;
            bool flags = Attribute.IsDefined(type, typeof(FlagsAttribute));
            long bits = Convert.ToInt64(current);
            var items = new List<OverlayMenuItem>();
            foreach (Enum v in Enum.GetValues(type))
            {
                Enum value = v;
                long b = Convert.ToInt64(v);
                bool on = flags ? (b == 0 ? bits == 0 : (bits & b) == b) : v.Equals(current);
                items.Add(new OverlayMenuItem
                {
                    Label = v.ToString(), Checked = on,
                    Run = () =>
                    {
                        object next = value;
                        if (flags && b != 0) next = Enum.ToObject(type, on ? (bits & ~b) : (bits | b));
                        ApplyChange(field, next);
                    }
                });
            }
            OpenMenu(anchor, items);
        }

        // Enum.ToString allocates, so the label is kept on the field until the value changes.
        private static string EnumLabel(FieldData field, Enum current)
        {
            if (field.TempString == null || !ReferenceEquals(field.EnumLabelFor, field.Value))
            {
                field.TempString = current.ToString();
                field.EnumLabelFor = field.Value;
            }
            return field.TempString;
        }

        // Helper for drawing a single float component (like X/Y/Z) with a label, text field, and drag-to-change functionality.
        // Returns true if the value was changed via dragging or text input.
        private bool DrawFloatComponent(string label, ref string buffer, out float result)
        {
            Rect labelRect = GUILayoutUtility.GetRect(new GUIContent(label), _miniLabelStyle, GUILayout.Width(15));
            GUI.Label(labelRect, label, _miniLabelStyle);

            float val = 0f;
            float.TryParse(buffer, NumberStyles.Float, Inv, out val);
            if (HandleNumericDrag(labelRect, ref val, false))
            {
                buffer = ReflectionEngine.Num(val);
            }

            buffer = SanitizeNumberInput(GUILayout.TextField(buffer, _searchFieldStyle, GUILayout.MinWidth(28)), false);
            return float.TryParse(buffer, NumberStyles.Float, Inv, out result);
        }

        private bool DrawIntComponent(string label, ref string buffer, out int result)
        {
            Rect labelRect = GUILayoutUtility.GetRect(new GUIContent(label), _miniLabelStyle, GUILayout.Width(15));
            GUI.Label(labelRect, label, _miniLabelStyle);

            int current;
            int.TryParse(buffer, NumberStyles.Integer, Inv, out current);
            float val = current;
            if (HandleNumericDrag(labelRect, ref val, true))
            {
                buffer = ReflectionEngine.Num(Mathf.RoundToInt(val));
            }

            buffer = SanitizeNumberInput(GUILayout.TextField(buffer, _searchFieldStyle, GUILayout.MinWidth(28)), true);
            return int.TryParse(buffer, NumberStyles.Integer, Inv, out result);
        }

        private void DrawVector2IntField(FieldData field)
        {
            Vector2Int v = (Vector2Int)field.Value;
            bool changed = false;
            if (DrawIntComponent("X", ref field.ComponentBuffers[0], out int x) && x != v.x) { v.x = x; changed = true; }
            if (DrawIntComponent("Y", ref field.ComponentBuffers[1], out int y) && y != v.y) { v.y = y; changed = true; }
            if (changed) ApplyChange(field, v);
        }

        private void DrawVector3IntField(FieldData field)
        {
            Vector3Int v = (Vector3Int)field.Value;
            bool changed = false;
            if (DrawIntComponent("X", ref field.ComponentBuffers[0], out int x) && x != v.x) { v.x = x; changed = true; }
            if (DrawIntComponent("Y", ref field.ComponentBuffers[1], out int y) && y != v.y) { v.y = y; changed = true; }
            if (DrawIntComponent("Z", ref field.ComponentBuffers[2], out int z) && z != v.z) { v.z = z; changed = true; }
            if (changed) ApplyChange(field, v);
        }

        // Draws fields of type Vector2, Vector3, or Vector4 by drawing individual float components for each axis.
        private void DrawVector2Field(FieldData field)
        {
            Vector2 v = (Vector2)field.Value;
            bool changed = false;
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float x)) { if (Math.Abs(x - v.x) > 0.0001f) { v.x = x; changed = true; } }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float y)) { if (Math.Abs(y - v.y) > 0.0001f) { v.y = y; changed = true; } }
            if (changed) ApplyChange(field, v);
        }

        private void DrawVector3Field(FieldData field)
        {
            Vector3 v = (Vector3)field.Value;
            bool changed = false;
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float x)) { if (Math.Abs(x - v.x) > 0.0001f) { v.x = x; changed = true; } }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float y)) { if (Math.Abs(y - v.y) > 0.0001f) { v.y = y; changed = true; } }
            if (DrawFloatComponent("Z", ref field.ComponentBuffers[2], out float z)) { if (Math.Abs(z - v.z) > 0.0001f) { v.z = z; changed = true; } }
            if (changed) ApplyChange(field, v);
        }

        private void DrawVector4Field(FieldData field)
        {
            Vector4 v = (Vector4)field.Value;
            bool changed = false;
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float x) && Math.Abs(x - v.x) > 0.0001f) { v.x = x; changed = true; }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float y) && Math.Abs(y - v.y) > 0.0001f) { v.y = y; changed = true; }
            if (DrawFloatComponent("Z", ref field.ComponentBuffers[2], out float z) && Math.Abs(z - v.z) > 0.0001f) { v.z = z; changed = true; }
            if (DrawFloatComponent("W", ref field.ComponentBuffers[3], out float w) && Math.Abs(w - v.w) > 0.0001f) { v.w = w; changed = true; }
            if (changed) ApplyChange(field, v);
        }

        // Rotations are edited as angles.
        private void DrawQuaternionField(FieldData field)
        {
            Vector3 e = ((Quaternion)field.Value).eulerAngles;
            Vector3 n = e;
            bool changed = false;
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float x) && Math.Abs(x - e.x) > 0.001f) { n.x = x; changed = true; }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float y) && Math.Abs(y - e.y) > 0.001f) { n.y = y; changed = true; }
            if (DrawFloatComponent("Z", ref field.ComponentBuffers[2], out float z) && Math.Abs(z - e.z) > 0.001f) { n.z = z; changed = true; }
            if (changed) ApplyChange(field, Quaternion.Euler(n));
        }

        private void DrawRectField(FieldData field)
        {
            Rect v = (Rect)field.Value;
            bool changed = false;
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float x) && Math.Abs(x - v.x) > 0.0001f) { v.x = x; changed = true; }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float y) && Math.Abs(y - v.y) > 0.0001f) { v.y = y; changed = true; }
            if (DrawFloatComponent("W", ref field.ComponentBuffers[2], out float w) && Math.Abs(w - v.width) > 0.0001f) { v.width = w; changed = true; }
            if (DrawFloatComponent("H", ref field.ComponentBuffers[3], out float h) && Math.Abs(h - v.height) > 0.0001f) { v.height = h; changed = true; }
            if (changed) ApplyChange(field, v);
        }

        private void DrawBoundsField(FieldData field)
        {
            Bounds b = (Bounds)field.Value;
            Vector3 c = b.center, s = b.size;
            bool changed = false;
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Center", _unitStyle, GUILayout.Width(40));
            if (DrawFloatComponent("X", ref field.ComponentBuffers[0], out float cx) && Math.Abs(cx - c.x) > 0.0001f) { c.x = cx; changed = true; }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[1], out float cy) && Math.Abs(cy - c.y) > 0.0001f) { c.y = cy; changed = true; }
            if (DrawFloatComponent("Z", ref field.ComponentBuffers[2], out float cz) && Math.Abs(cz - c.z) > 0.0001f) { c.z = cz; changed = true; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Size", _unitStyle, GUILayout.Width(40));
            if (DrawFloatComponent("X", ref field.ComponentBuffers[3], out float sx) && Math.Abs(sx - s.x) > 0.0001f) { s.x = sx; changed = true; }
            if (DrawFloatComponent("Y", ref field.ComponentBuffers[4], out float sy) && Math.Abs(sy - s.y) > 0.0001f) { s.y = sy; changed = true; }
            if (DrawFloatComponent("Z", ref field.ComponentBuffers[5], out float sz) && Math.Abs(sz - s.z) > 0.0001f) { s.z = sz; changed = true; }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            if (changed) ApplyChange(field, new Bounds(c, s));
        }

        private void DrawLayerMaskField(FieldData field)
        {
            int mask = ((LayerMask)field.Value).value;
            if (!GUILayout.Button(LayerMaskLabel(mask), _flatButtonStyle, GUILayout.Height(20), GUILayout.MinWidth(110))) return;

            Rect anchor = ToWindow(GUILayoutUtility.GetLastRect());
            var items = new List<OverlayMenuItem>
            {
                new OverlayMenuItem { Label = "Nothing", Checked = mask == 0, Run = () => ApplyChange(field, (LayerMask)0) },
                new OverlayMenuItem { Label = "Everything", Checked = mask == ~0, Run = () => ApplyChange(field, (LayerMask)(~0)) },
                OverlayMenuItem.Divider
            };
            for (int i = 0; i < 32; i++)
            {
                string layer = LayerMask.LayerToName(i);
                if (string.IsNullOrEmpty(layer)) continue;
                int bit = 1 << i;
                bool on = (mask & bit) != 0;
                items.Add(new OverlayMenuItem { Label = layer, Checked = on, Run = () => ApplyChange(field, (LayerMask)(on ? mask & ~bit : mask | bit)) });
            }
            OpenMenu(anchor, items);
        }

        private static string LayerMaskLabel(int mask)
        {
            if (mask == 0) return "Nothing";
            if (mask == ~0) return "Everything";
            string first = null;
            int count = 0;
            for (int i = 0; i < 32; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                count++;
                if (first == null) first = LayerMask.LayerToName(i);
            }
            if (count == 1) return string.IsNullOrEmpty(first) ? "Layer" : first;
            return "Mixed (" + count + ")";
        }

        // AnimationCurve: a small preview, and on expand the keys as numbers. A full curve editor
        // is out of scope; tuning a curve at runtime is nearly always "move this key".
        private void DrawCurveField(FieldData field)
        {
            var curve = field.Value as AnimationCurve;
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            Rect preview = GUILayoutUtility.GetRect(120, 30, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint) DrawCurvePreview(preview, curve);
            int keyCount = curve != null ? curve.length : 0;
            if (GUILayout.Button(field.IsExpanded ? "Done" : keyCount + " keys", _miniButtonStyle, GUILayout.Width(60))) ToggleExpanded(field);
            GUILayout.EndHorizontal();

            if (field.IsExpanded && curve != null)
            {
                Keyframe[] keys = curve.keys;
                if (field.ComponentBuffers == null || field.ComponentBuffers.Length != keys.Length * 2)
                {
                    field.ComponentBuffers = new string[keys.Length * 2];
                    for (int i = 0; i < keys.Length; i++)
                    {
                        field.ComponentBuffers[i * 2] = ReflectionEngine.Num(keys[i].time);
                        field.ComponentBuffers[i * 2 + 1] = ReflectionEngine.Num(keys[i].value);
                    }
                }

                bool changed = false;
                int remove = -1;
                for (int i = 0; i < keys.Length; i++)
                {
                    GUILayout.BeginHorizontal();
                    if (DrawFloatComponent("t", ref field.ComponentBuffers[i * 2], out float t) && Math.Abs(t - keys[i].time) > 0.0001f) { keys[i].time = t; changed = true; }
                    if (DrawFloatComponent("v", ref field.ComponentBuffers[i * 2 + 1], out float v) && Math.Abs(v - keys[i].value) > 0.0001f) { keys[i].value = v; changed = true; }
                    if (keys.Length > 1 && GUILayout.Button("×", _miniButtonStyle, GUILayout.Width(20))) remove = i;
                    GUILayout.EndHorizontal();
                }
                if (GUILayout.Button("+ Key", _miniButtonStyle, GUILayout.Width(60)))
                {
                    var list = new List<Keyframe>(keys);
                    Keyframe last = keys.Length > 0 ? keys[keys.Length - 1] : new Keyframe(0f, 0f);
                    list.Add(new Keyframe(last.time + 1f, last.value));
                    keys = list.ToArray();
                    changed = true;
                    field.ComponentBuffers = null;
                }
                if (remove >= 0)
                {
                    var list = new List<Keyframe>(keys);
                    list.RemoveAt(remove);
                    keys = list.ToArray();
                    changed = true;
                    field.ComponentBuffers = null;
                }
                if (changed)
                {
                    ApplyChange(field, new AnimationCurve(keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode });
                }
            }
            GUILayout.EndVertical();
        }

        private void DrawCurvePreview(Rect r, AnimationCurve curve)
        {
            GUI.DrawTexture(r, Tex(T.Bg2));
            if (curve == null || curve.length == 0) return;
            float t0 = curve[0].time, t1 = curve[curve.length - 1].time;
            if (t1 <= t0) t1 = t0 + 1f;
            const int Samples = 40;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i <= Samples; i++)
            {
                float v = curve.Evaluate(Mathf.Lerp(t0, t1, i / (float)Samples));
                if (v < min) min = v;
                if (v > max) max = v;
            }
            if (max - min < 1e-5f) { max += 0.5f; min -= 0.5f; }
            Texture2D dot = Tex(T.Accent);
            for (int i = 0; i <= Samples; i++)
            {
                float v = curve.Evaluate(Mathf.Lerp(t0, t1, i / (float)Samples));
                float x = r.x + 3 + (r.width - 6) * (i / (float)Samples);
                float y = r.yMax - 3 - (r.height - 6) * ((v - min) / (max - min));
                GUI.DrawTexture(new Rect(x - 1, y - 1, 2, 2), dot);
            }
        }
    }
}
