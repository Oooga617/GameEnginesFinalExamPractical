// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.Collections.Generic;
using System.Globalization;
using LiveData.Core.Model;
using UnityEngine;

namespace LiveData.Core
{
    // Per-person memory: where the window was, how big, docked where, at what scale, and which
    // assets were starred or recently opened. Project-wide defaults live in LiveDataSettings; this
    // is what one person changes for themselves, so it goes to PlayerPrefs (which, in the editor,
    // are per project).
    public partial class LiveDataEditor
    {
        private const string PrefPrefix = "TuneKitLiveData.v2.";
        private const int MaxRecent = 8;

        private bool _prefsLoaded;
        private LiveDataDock _dock = LiveDataDock.Floating;
        private float _dockWidth = 640f;
        private LiveDataDensity _density = LiveDataDensity.Comfortable;
        private LiveDataTouchMode _touchPref = LiveDataTouchMode.Auto;
        private bool _fadeWhenIdle = true;

        private readonly HashSet<string> _favoriteIds = new HashSet<string>();
        private readonly List<string> _recentIds = new List<string>();
        private readonly HashSet<string> _collapsedSections = new HashSet<string>();

        private bool TouchMode
        {
            get
            {
                if (_touchPref == LiveDataTouchMode.On) return true;
                if (_touchPref == LiveDataTouchMode.Off) return false;
                return Application.isMobilePlatform;
            }
        }

        // The person's choice, 0.5x to 2x. Touch screens start at 1.4x (see LoadPrefs) but are not held
        // there: a floor made the lower half of the slider do nothing with Touch set to On.
        private float EffectiveScale
        {
            get { return uiScale; }
        }

        private float RowH { get { return LiveDataTheme.RowHeight(_density, TouchMode); } }

        private void LoadPrefs()
        {
            _prefsLoaded = true;
            var cfg = Cfg;

            uiScale = Mathf.Clamp(PlayerPrefs.GetFloat(PrefPrefix + "scale", cfg.uiScale), 0.5f, 2f);
            _lastUiScale = uiScale;
            _dock = (LiveDataDock)PlayerPrefs.GetInt(PrefPrefix + "dock", (int)cfg.dock);
            _dockWidth = PlayerPrefs.GetFloat(PrefPrefix + "dockWidth", _dockWidth);
            _density = (LiveDataDensity)PlayerPrefs.GetInt(PrefPrefix + "density", (int)cfg.density);
            _touchPref = (LiveDataTouchMode)PlayerPrefs.GetInt(PrefPrefix + "touch", (int)cfg.touchMode);
            _fadeWhenIdle = PlayerPrefs.GetInt(PrefPrefix + "fade", cfg.fadeWhenIdle ? 1 : 0) == 1;
            _sidebarWidth = PlayerPrefs.GetFloat(PrefPrefix + "sidebar", 250f);
            if (!PlayerPrefs.HasKey(PrefPrefix + "scale") && TouchMode)
            {
                uiScale = Mathf.Max(uiScale, 1.4f);        // bigger targets for fingers, until the person picks
                _lastUiScale = uiScale;
            }

            string rect = PlayerPrefs.GetString(PrefPrefix + "rect", "");
            string[] p = rect.Split(';');
            float x, y, w, h;
            if (p.Length == 4 && F(p[0], out x) && F(p[1], out y) && F(p[2], out w) && F(p[3], out h))
            {
                _windowRect = new Rect(x, y, Mathf.Max(w, 520f), Mathf.Max(h, 320f));
            }
            else
            {
                _windowRect = new Rect(20f, 20f, 760f, 520f);
            }

            _favoriteIds.Clear();
            _recentIds.Clear();
            _collapsedSections.Clear();
            Split(PlayerPrefs.GetString(PrefPrefix + "favorites", ""), _favoriteIds, null);
            Split(PlayerPrefs.GetString(PrefPrefix + "recent", ""), null, _recentIds);
            Split(PlayerPrefs.GetString(PrefPrefix + "collapsed", ""), _collapsedSections, null);
        }

        private void SaveWindowPrefs()
        {
            // Never loaded means never shown: writing now would replace the person's layout with defaults.
            if (!_prefsLoaded) return;
            PlayerPrefs.SetFloat(PrefPrefix + "scale", uiScale);
            PlayerPrefs.SetInt(PrefPrefix + "dock", (int)_dock);
            PlayerPrefs.SetFloat(PrefPrefix + "dockWidth", _dockWidth);
            PlayerPrefs.SetInt(PrefPrefix + "density", (int)_density);
            PlayerPrefs.SetInt(PrefPrefix + "touch", (int)_touchPref);
            PlayerPrefs.SetInt(PrefPrefix + "fade", _fadeWhenIdle ? 1 : 0);
            PlayerPrefs.SetFloat(PrefPrefix + "sidebar", _sidebarWidth);
            PlayerPrefs.SetString(PrefPrefix + "rect", string.Join(";", new[]
            {
                N(_windowRect.x), N(_windowRect.y), N(_windowRect.width), N(_windowRect.height)
            }));
            PlayerPrefs.SetString(PrefPrefix + "collapsed", string.Join("\n", new List<string>(_collapsedSections).ToArray()));
        }

        private bool IsFavorite(ScriptableObject so)
        {
            string id;
            return so != null && _assetIds.TryGetValue(so, out id) && _favoriteIds.Contains(id);
        }

        private void ToggleFavorite(ScriptableObject so)
        {
            if (!_prefsLoaded) LoadPrefs();
            string id;
            if (so == null || !_assetIds.TryGetValue(so, out id)) return;
            if (!_favoriteIds.Remove(id)) _favoriteIds.Add(id);
            PlayerPrefs.SetString(PrefPrefix + "favorites", string.Join("\n", new List<string>(_favoriteIds).ToArray()));
            _rowsDirty = true;
        }

        private void NoteRecent(ScriptableObject so)
        {
            if (!_prefsLoaded) LoadPrefs();   // selected from code before the first draw
            string id;
            if (so == null || !_assetIds.TryGetValue(so, out id)) return;
            _recentIds.Remove(id);
            _recentIds.Insert(0, id);
            while (_recentIds.Count > MaxRecent) _recentIds.RemoveAt(_recentIds.Count - 1);
            PlayerPrefs.SetString(PrefPrefix + "recent", string.Join("\n", _recentIds.ToArray()));
            _rowsDirty = true;
        }

        private static void Split(string text, HashSet<string> set, List<string> list)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (string s in text.Split('\n'))
            {
                if (s.Length == 0) continue;
                if (set != null) set.Add(s);
                if (list != null) list.Add(s);
            }
        }

        private static bool F(string s, out float v)
        {
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        private static string N(float v)
        {
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
