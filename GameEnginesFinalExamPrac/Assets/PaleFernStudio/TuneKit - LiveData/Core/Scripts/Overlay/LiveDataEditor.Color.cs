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

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LiveData.Core
{
    public partial class LiveDataEditor
    {
        // Ensures the hue texture is created and populated with a gradient of hues. This is used for the hue bar in the color picker.
        private void EnsureColorTextures()
        {
            if (_hueTexture == null)
            {
                _hueTexture = new Texture2D(128, 1);
                _hueTexture.wrapMode = TextureWrapMode.Clamp;
                for (int i = 0; i < 128; i++)
                {
                    _hueTexture.SetPixel(i, 0, Color.HSVToRGB(i / 127f, 1f, 1f));
                }
                _hueTexture.Apply();
            }
        }

        // Generates the SV (Saturation-Value) texture for the color picker based on the current hue. 
        // This texture is a 2D gradient where the X-axis represents saturation and the Y-axis represents value (brightness).
        private void UpdateSVTexture(ColorState state)
        {
            int size = 64;
            if (state.SVTexture == null)
            {
                state.SVTexture = new Texture2D(size, size);
                state.SVTexture.wrapMode = TextureWrapMode.Clamp;
            }

            if (_svPixelBuffer == null || _svPixelBuffer.Length != size * size)
            {
                _svPixelBuffer = new Color[size * size];
            }

            Color[] pixels = _svPixelBuffer;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[y * size + x] = Color.HSVToRGB(state.H, x / (float)(size - 1), y / (float)(size - 1));
                }
            }
            state.SVTexture.SetPixels(pixels);
            state.SVTexture.Apply();
        }

        // Draws a color field with a custom color picker. The picker allows switching between a visual HSV picker, RGB sliders, and an HSV slider interface. 
        // It also includes a hex input field for direct color entry.
        private void DrawColorField(FieldData field)
        {
            Color c = (Color)field.Value;
            EnsureColorTextures();

            string key = field.Info.DeclaringType.FullName + "." + field.Name;
            
            if (!_colorStates.TryGetValue(key, out ColorState state))
            {
                state = new ColorState();
                Color.RGBToHSV(c, out state.H, out state.S, out state.V);
                state.IsInit = true;
                UpdateSVTexture(state);
                _colorStates[key] = state;
            }

            Color computed = Color.HSVToRGB(state.H, state.S, state.V);
            computed.a = c.a;
            if (Mathf.Abs(computed.r - c.r) > 0.01f || Mathf.Abs(computed.g - c.g) > 0.01f || Mathf.Abs(computed.b - c.b) > 0.01f)
            {
                Color.RGBToHSV(c, out state.H, out state.S, out state.V);
                UpdateSVTexture(state);
            }

            if (!_colorFieldModes.ContainsKey(key)) _colorFieldModes[key] = 0;

            GUILayout.BeginVertical("box");

            GUILayout.BeginHorizontal();
            
            Rect previewRect = GUILayoutUtility.GetRect(24, 20, GUI.skin.box);
            GUI.Box(previewRect, "");
            Color oldC = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(previewRect, Texture2D.whiteTexture);
            GUI.color = oldC;

            GUILayout.Space(5);

            int currentMode = _colorFieldModes[key];
            if (DrawFlatTab("Picker", currentMode == 0)) _colorFieldModes[key] = 0;
            if (DrawFlatTab("RGB", currentMode == 1)) _colorFieldModes[key] = 1;
            if (DrawFlatTab("HSV", currentMode == 2)) _colorFieldModes[key] = 2;

            GUILayout.FlexibleSpace();

            GUILayout.Label("#", _miniLabelStyle, GUILayout.Width(10));
            string html = ColorUtility.ToHtmlStringRGBA(c);
            string newHtml = GUILayout.TextField(html, _miniLabelStyle, GUILayout.Width(60));
            if (newHtml != html && ColorUtility.TryParseHtmlString("#" + newHtml, out Color hexColor))
            {
                c = hexColor;
                Color.RGBToHSV(c, out state.H, out state.S, out state.V);
                UpdateSVTexture(state);
                ApplyChange(field, c);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(5);

            bool changed = false;
            if (currentMode == 0)
            {
                Rect svRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(100), GUILayout.ExpandWidth(true));
                GUI.DrawTexture(svRect, state.SVTexture);

                // Capture the drag on mouse-down and keep it until mouse-up, the same way every
                // other draggable control in this file does. Testing Rect.Contains per frame
                // instead means the drag dies the moment the cursor leaves the rect, and worse,
                // that any OTHER drag passing over this rect gets hijacked by it.
                int svId = GUIUtility.GetControlID(FocusType.Passive);
                switch (Event.current.GetTypeForControl(svId))
                {
                    case EventType.MouseDown:
                        if (svRect.Contains(Event.current.mousePosition) && Event.current.button == 0)
                        {
                            GUIUtility.hotControl = svId;
                            Event.current.Use();
                        }
                        break;
                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == svId)
                        {
                            GUIUtility.hotControl = 0;
                            Event.current.Use();
                        }
                        break;
                }

                if (GUIUtility.hotControl == svId &&
                    (Event.current.type == EventType.MouseDrag || Event.current.type == EventType.MouseDown))
                {
                    // Clamped, so dragging beyond the edge pins to it rather than stopping.
                    state.S = Mathf.Clamp01((Event.current.mousePosition.x - svRect.x) / svRect.width);
                    state.V = 1f - Mathf.Clamp01((Event.current.mousePosition.y - svRect.y) / svRect.height);

                    changed = true;
                    Event.current.Use();
                }

                float chX = svRect.x + (state.S * svRect.width);
                float chY = svRect.y + ((1f - state.V) * svRect.height);
                DrawRectOutline(new Rect(chX - 3, chY - 3, 6, 6), Color.black);
                DrawRectOutline(new Rect(chX - 2, chY - 2, 4, 4), Color.white);

                GUILayout.Space(5);

                Rect hueRect = GUILayoutUtility.GetRect(GUIContent.none, GUIStyle.none, GUILayout.Height(12), GUILayout.ExpandWidth(true));
                GUI.DrawTexture(hueRect, _hueTexture);

                int hueId = GUIUtility.GetControlID(FocusType.Passive);
                switch (Event.current.GetTypeForControl(hueId))
                {
                    case EventType.MouseDown:
                        if (hueRect.Contains(Event.current.mousePosition) && Event.current.button == 0)
                        {
                            GUIUtility.hotControl = hueId;
                            Event.current.Use();
                        }
                        break;
                    case EventType.MouseUp:
                        if (GUIUtility.hotControl == hueId)
                        {
                            GUIUtility.hotControl = 0;
                            Event.current.Use();
                        }
                        break;
                }

                // Only the X axis matters, so vertical cursor travel is irrelevant - the drag
                // now survives moving down over the saturation square, which previously stole it.
                if (GUIUtility.hotControl == hueId &&
                    (Event.current.type == EventType.MouseDrag || Event.current.type == EventType.MouseDown))
                {
                    state.H = Mathf.Clamp01((Event.current.mousePosition.x - hueRect.x) / hueRect.width);
                    UpdateSVTexture(state);
                    changed = true;
                    Event.current.Use();
                }

                // Hue Indicator
                float hX = hueRect.x + (state.H * hueRect.width);
                DrawRectOutline(new Rect(hX - 2, hueRect.y, 4, hueRect.height), Color.white);
            }
            else if (currentMode == 1) // RGB SLIDERS
            {
                float r = DrawColorSlider("R", c.r, 0f, 1f, Color.white);
                float g = DrawColorSlider("G", c.g, 0f, 1f, Color.white);
                float b = DrawColorSlider("B", c.b, 0f, 1f, Color.white);
                
                if (r != c.r || g != c.g || b != c.b)
                {
                    c.r = r; c.g = g; c.b = b;
                    Color.RGBToHSV(c, out state.H, out state.S, out state.V);
                    UpdateSVTexture(state);
                    changed = true;
                }
            }
            else if (currentMode == 2) // HSV SLIDERS
            {
                float h = DrawColorSlider("H", state.H, 0f, 1f, Color.white);
                float s = DrawColorSlider("S", state.S, 0f, 1f, Color.white);
                float v = DrawColorSlider("V", state.V, 0f, 1f, Color.white);

                if (h != state.H || s != state.S || v != state.V)
                {
                    state.H = h; state.S = s; state.V = v;
                    UpdateSVTexture(state);
                    changed = true;
                }
            }

            // Alpha Slider
            GUILayout.Space(4);
            float a = DrawColorSlider("A", c.a, 0f, 1f, Color.white);
            if (a != c.a) { c.a = a; changed = true; }

            if (changed)
            {
                // Reconstruct Color from State
                Color result = Color.HSVToRGB(state.H, state.S, state.V);
                result.a = c.a;
                ApplyChange(field, result);
            }

            GUILayout.EndVertical();
        }

        private bool DrawFlatTab(string label, bool active)
        {
            GUIStyle style = active ? _flatTabActiveStyle : _flatTabInactiveStyle;

            // Allocate space for the tab
            Rect r = GUILayoutUtility.GetRect(new GUIContent(label), style, GUILayout.Width(45), GUILayout.Height(18));
            
            if (active)
            {
                GUI.DrawTexture(r, _bgAccent);
            }
            else 
            {
                GUI.DrawTexture(r, _bgDarker);
            }

            // Draw interaction button with an empty string so it doesn't render double text
            bool clicked = GUI.Button(r, "", GUIStyle.none);

            // Draw the actual label text once
            GUI.Label(r, label, style);

            return clicked;
        }

        private void DrawRectOutline(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1), Texture2D.whiteTexture); // Top
            GUI.DrawTexture(new Rect(r.x, r.yMax, r.width, 1), Texture2D.whiteTexture); // Bottom
            GUI.DrawTexture(new Rect(r.x, r.y, 1, r.height), Texture2D.whiteTexture); // Left
            GUI.DrawTexture(new Rect(r.xMax, r.y, 1, r.height), Texture2D.whiteTexture); // Right
            GUI.color = old;
        }

        private float DrawColorSlider(string label, float val, float min, float max, Color tint)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _miniLabelStyle, GUILayout.Width(15));
            float newVal = GUILayout.HorizontalSlider(val, min, max);
            GUILayout.Label(newVal.ToString("F2"), _miniLabelStyle, GUILayout.Width(30));
            GUILayout.EndHorizontal();
            return newVal;
        }
    }
}
