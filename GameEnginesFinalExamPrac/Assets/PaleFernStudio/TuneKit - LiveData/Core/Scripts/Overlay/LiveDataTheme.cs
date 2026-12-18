// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.Collections.Generic;
using UnityEngine;

namespace LiveData.Core
{
    /// <summary>
    /// The one visual system shared by the overlay and the editor windows: neutral dark surfaces, a
    /// teal accent, amber for anything changed or unsaved, gold for Pro, red only for destruction.
    /// </summary>
    public static class LiveDataTheme
    {
        public static readonly Color Bg0 = Hex(0x16181C);      // title and status bars
        public static readonly Color Bg1 = Hex(0x1D2025);      // panels
        public static readonly Color Bg2 = Hex(0x252930);      // rows, inputs, raised surfaces
        public static readonly Color Bg3 = Hex(0x2E333B);      // hover
        public static readonly Color Line = Hex(0x30353D);
        public static readonly Color Text = Hex(0xE6E9EE);
        public static readonly Color Text2 = Hex(0xA9B0BA);
        public static readonly Color Text3 = Hex(0x6E7682);
        public static readonly Color Accent = Hex(0x2BC4B0);
        public static readonly Color AccentHover = Hex(0x3AD6C1);
        public static readonly Color AccentSoft = new Color(0.169f, 0.769f, 0.690f, 0.18f);
        public static readonly Color Changed = Hex(0xF2B84B);
        public static readonly Color Danger = Hex(0xE5534B);
        public static readonly Color Pro = Hex(0xE9B949);
        public static readonly Color ProText = Hex(0x1D1A12);

        // Unscaled UI units.
        public const float TitleHeight = 34f;
        public const float StatusHeight = 30f;
        public const float TabsHeight = 30f;
        public const float HeaderHeight = 58f;
        public const float Pad = 10f;

        public static float RowHeight(LiveDataDensity density, bool touch)
        {
            if (touch) return 40f;
            return density == LiveDataDensity.Compact ? 21f : 26f;
        }

        public static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }
    }

    /// <summary>
    /// The icon set (see docs/icons/make_icons.py), turned into textures on demand. Each owner keeps
    /// its own set and disposes it, because textures made at runtime are never collected.
    /// </summary>
    internal sealed class LiveDataIconSet
    {
        private readonly Dictionary<string, Texture2D> _cache = new Dictionary<string, Texture2D>();

        public Texture2D Get(string name)
        {
            Texture2D tex;
            if (_cache.TryGetValue(name, out tex) && tex != null) return tex;

            int index = System.Array.IndexOf(LiveDataIcons.Names, name);
            if (index < 0) return null;

            byte[] alpha = System.Convert.FromBase64String(LiveDataIcons.Alpha[index]);
            int size = LiveDataIcons.Size;
            var pixels = new Color32[size * size];
            // Stored top row first; textures are bottom row first.
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    pixels[(size - 1 - y) * size + x] = new Color32(255, 255, 255, alpha[y * size + x]);

            tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "LiveData Icon " + name,
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            tex.SetPixels32(pixels);
            tex.Apply(false, true); // no CPU copy needed after upload
            _cache[name] = tex;
            return tex;
        }

        public void Dispose()
        {
            foreach (var kv in _cache)
            {
                if (kv.Value == null) continue;
                if (Application.isPlaying) Object.Destroy(kv.Value);
                else Object.DestroyImmediate(kv.Value);
            }
            _cache.Clear();
        }
    }
}
