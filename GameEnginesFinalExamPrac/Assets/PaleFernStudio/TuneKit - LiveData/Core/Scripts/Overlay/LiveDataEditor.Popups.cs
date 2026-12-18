// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    /// <summary>One entry in an overlay menu.</summary>
    internal sealed class OverlayMenuItem
    {
        public string Label;
        public string Icon;
        public bool Enabled = true;
        public bool Checked;
        public bool Separator;
        public Action Run;

        // A Pro feature shown in Lite: it opens a card explaining what it does instead of running.
        public bool Pro;
        public string ProTitle;
        public string ProBody;

        public static readonly OverlayMenuItem Divider = new OverlayMenuItem { Separator = true, Enabled = false };
    }

    // Everything that floats above the window: menus, the view options panel, the Pro card and
    // the first-run tips. IMGUI hands events to controls in the order they are drawn, so a popup
    // drawn last would still let the controls underneath react first; BeginPopupInputShield hides
    // the pointer from everything underneath while it is over a popup.
    public partial class LiveDataEditor
    {
        public const string ProStoreUrl = "https://assetstore.unity.com/packages/tools/utilities/runtime-scriptableobject-tuner-tunekit-livedata-375178";

        private List<OverlayMenuItem> _menuItems;
        private Rect _menuRect;
        private float _menuContentH, _menuScroll;
        private bool _viewOptionsOpen;
        private Rect _viewOptionsRect;
        private float _viewOptionsFromRight, _viewOptionsTop;   // where the gear is, so the panel follows the window
        private float _pendingScale = -1f;
        // Transient: a recompile during Play Mode would otherwise bring these back as "" (an open, empty card).
        [NonSerialized] private string _proCardTitle;
        [NonSerialized] private string _proCardBody;
        private Rect _proCardRect;
        private int _coachStep = -1;

        private bool AnyPopupOpen
        {
            get { return _menuItems != null || _viewOptionsOpen || _proCardTitle != null || _coachStep >= 0; }
        }

        private Rect PopupRect
        {
            get
            {
                if (_menuItems != null) return _menuRect;
                if (_viewOptionsOpen) return _viewOptionsRect;
                if (_proCardTitle != null) return _proCardRect;
                return _coachRect;
            }
        }

        // Returns true if the pointer was hidden from the controls underneath; the caller restores it.
        private bool BeginPopupInputShield(Event e)
        {
            if (!AnyPopupOpen) return false;
            bool inside = PopupRect.Contains(e.mousePosition);

            // A click outside a menu or panel closes it and does nothing else. The first-run tips
            // are modal: only their own buttons respond.
            if (e.type == EventType.MouseDown && !inside)
            {
                if (_coachStep < 0) CloseAllPopups();
                e.Use();
                return false;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                if (_coachStep >= 0) FinishCoach(); else CloseAllPopups();
                e.Use();
                return false;
            }

            if (inside || _coachStep >= 0)
            {
                e.mousePosition = new Vector2(-100000f, -100000f);
                return true;
            }
            return false;
        }

        private void ApplyPendingScale()
        {
            if (_pendingScale < 0f) return;
            uiScale = _pendingScale;
            _lastUiScale = uiScale;
            _pendingScale = -1f;
            SaveWindowPrefs();
        }

        private void CloseAllPopups()
        {
            ApplyPendingScale();                 // closing the panel keeps what the slider shows
            _menuItems = null;
            _viewOptionsOpen = false;
            _proCardTitle = null;
        }

        private void OpenMenu(Rect anchor, List<OverlayMenuItem> items)
        {
            CloseAllPopups();
            _menuItems = items;
            float w = 230f;
            float h = 8f;
            foreach (var it in items) h += it.Separator ? 9f : 28f;
            float windowW = _currentDrawRect.width, windowH = _currentDrawRect.height;
            // A long menu (a type with many columns) is cut to the window and scrolls; it used to run
            // off the bottom with no way to reach the rest.
            _menuContentH = h;
            _menuScroll = 0f;
            float shownH = Mathf.Min(h, Mathf.Max(80f, windowH - 8f));
            float x = Mathf.Clamp(anchor.xMax - w, 4f, windowW - w - 4f);
            float y = anchor.yMax + 2f;
            if (y + shownH > windowH - 4f)
            {
                float above = anchor.y - shownH - 2f;
                y = above >= 4f ? above : Mathf.Max(4f, windowH - 4f - shownH);
            }
            _menuRect = new Rect(x, y, w, shownH);
        }

        private void ShowProCard(string title, string body)
        {
            CloseAllPopups();
            _proCardTitle = title;
            _proCardBody = body;
            float w = Mathf.Min(360f, _currentDrawRect.width - 40f);
            float h = _bubbleTextStyle.CalcHeight(new GUIContent(body), w - 32f) + 110f;
            _proCardRect = new Rect((_currentDrawRect.width - w) * 0.5f, (_currentDrawRect.height - h) * 0.4f, w, h);
        }

        private void ToggleViewOptions(Rect anchor)
        {
            bool open = !_viewOptionsOpen;
            CloseAllPopups();
            _viewOptionsOpen = open;
            _viewOptionsFromRight = _currentDrawRect.width - anchor.xMax;
            _viewOptionsTop = anchor.yMax + 4f;
            _pendingScale = -1f;
            PlaceViewOptions(_currentDrawRect.width);
        }

        // Every frame while open: docking or rescaling changes the window under the panel, which was cut
        // off (and clicked through) when it stayed where it had opened.
        private void PlaceViewOptions(float windowWidth)
        {
            _viewOptionsRect = new Rect(Mathf.Max(4f, windowWidth - _viewOptionsFromRight - 320f), _viewOptionsTop, 320f, 236f);
        }

        private void DrawPopups(float w, float h)
        {
            if (_menuItems != null) DrawMenu();
            else if (_viewOptionsOpen) DrawViewOptions();
            else if (_proCardTitle != null) DrawProCard();
        }

        private void Panel(Rect r)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(new Rect(r.x + 2, r.y + 3, r.width, r.height), Tex(new Color(0f, 0f, 0f, 0.35f))); // shadow
            GUI.DrawTexture(r, Tex(T.Line));
            GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Tex(T.Bg0));
        }

        private void DrawMenu()
        {
            // Keep it inside the window if the window changes under it (resized, docked, rescaled).
            float windowH = _currentDrawRect.height;
            _menuRect.height = Mathf.Min(_menuContentH, Mathf.Max(80f, windowH - 8f));
            if (_menuRect.yMax > windowH - 4f) _menuRect.y = Mathf.Max(4f, windowH - 4f - _menuRect.height);
            Panel(_menuRect);
            Event e = Event.current;
            float scrollMax = Mathf.Max(0f, _menuContentH - _menuRect.height);
            if (scrollMax > 0f && e.type == EventType.ScrollWheel && _menuRect.Contains(e.mousePosition))
            {
                _menuScroll = Mathf.Clamp(_menuScroll + e.delta.y * 24f, 0f, scrollMax);
                e.Use();
            }
            _menuScroll = Mathf.Clamp(_menuScroll, 0f, scrollMax);

            // Items are laid out in the menu's own space, inside a group that clips the scrolled ones.
            Rect clip = new Rect(_menuRect.x + 1f, _menuRect.y + 1f, _menuRect.width - 2f, _menuRect.height - 2f);
            GUI.BeginGroup(clip);
            float itemW = clip.width - 6f - (scrollMax > 0f ? 6f : 0f);
            float y = 3f - _menuScroll;
            bool pointerIn = new Rect(0f, 0f, clip.width, clip.height).Contains(e.mousePosition);   // not over a scrolled-away item
            OverlayMenuItem clicked = null;
            foreach (var it in _menuItems)
            {
                if (it.Separator)
                {
                    Line(new Rect(7f, y + 4, itemW - 8f, 1));
                    y += 9f;
                    continue;
                }
                Rect r = new Rect(3f, y, itemW, 28f);
                bool hover = pointerIn && r.Contains(e.mousePosition);
                bool usable = it.Enabled || it.Pro;
                if (hover && usable) GUI.DrawTexture(r, Tex(T.Bg3));
                if (!string.IsNullOrEmpty(it.Icon)) DrawIcon(new Rect(r.x + 8, r.y + 7, 14, 14), it.Icon, it.Enabled ? T.Text2 : T.Text3);
                if (it.Checked) DrawIcon(new Rect(r.x + 8, r.y + 7, 14, 14), "check", T.Accent);
                GUI.Label(r, it.Label, it.Enabled || it.Pro ? _menuItemStyle : _menuItemDisabledStyle);
                if (it.Pro) GUI.Label(new Rect(r.xMax - 40, r.y + 7, 34, 14), "PRO", _proPillStyle);
                if (hover && usable && e.type == EventType.MouseDown && e.button == 0) { clicked = it; e.Use(); }
                y += 28f;
            }
            GUI.EndGroup();

            if (scrollMax > 0f && e.type == EventType.Repaint)
            {
                float track = _menuRect.height - 8f;
                float thumb = Mathf.Max(24f, track * _menuRect.height / _menuContentH);
                float ty = _menuRect.y + 4f + (track - thumb) * (_menuScroll / scrollMax);
                GUI.DrawTexture(new Rect(_menuRect.xMax - 7f, ty, 3f, thumb), Tex(T.Text3));
            }

            if (clicked != null)
            {
                _menuItems = null;
                if (clicked.Pro && clicked.Run == null) ShowProCard(clicked.ProTitle, clicked.ProBody);
                else if (clicked.Run != null) clicked.Run();
            }
        }

        private void DrawProCard()
        {
            Rect r = _proCardRect;
            Panel(r);
            GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, 3), Tex(T.Pro));
            DrawIcon(new Rect(r.x + 16, r.y + 18, 18, 18), "crown", T.Pro);
            GUI.Label(new Rect(r.x + 42, r.y + 16, r.width - 58, 22), _proCardTitle, _bubbleTitleStyle);
            float bodyH = r.height - 110f;
            GUI.Label(new Rect(r.x + 16, r.y + 46, r.width - 32, bodyH), _proCardBody, _bubbleTextStyle);
            GUI.Label(new Rect(r.x + 16, r.yMax - 58, r.width - 32, 16), "TuneKit LiveData Pro · everything in Lite, plus builds, testers and teams", _miniLabelStyle);

            // A link opens only when clicked (store rules: no redirects without the user's action).
            if (GUI.Button(new Rect(r.xMax - 150, r.yMax - 36, 134, 26), "See Pro in the store", _accentButtonStyle))
            {
                Application.OpenURL(ProStoreUrl);
                _proCardTitle = null;
            }
            if (GUI.Button(new Rect(r.xMax - 232, r.yMax - 36, 76, 26), "Not now", _ghostButtonStyle)) _proCardTitle = null;
        }

        private static readonly string[] DensityLabels = { "Comfortable", "Compact" };
        private static readonly string[] DockLabels = { "Floating", "Left", "Right" };
        private static readonly string[] TouchLabels = { "Auto", "On", "Off" };

        private void DrawViewOptions()
        {
            Rect r = _viewOptionsRect;
            Panel(r);
            float x = r.x + 14, w = r.width - 28, y = r.y + 12;

            GUI.Label(new Rect(x, y, w, 18), "VIEW", _sectionStyle); y += 24;

            GUI.Label(new Rect(x, y, 58, 20), "Scale", _statusStyle);
            float shown = _pendingScale >= 0f ? _pendingScale : EffectiveScale;
            float s = GUI.HorizontalSlider(new Rect(x + 58, y + 5, w - 102, 12), shown, 0.5f, 2f);
            if (!Mathf.Approximately(s, shown)) _pendingScale = Mathf.Round(s * 10f) / 10f;
            GUI.Label(new Rect(x + w - 38, y, 38, 20), shown.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "x", _countStyle);
            // Applied as soon as the slider is let go (nothing holds the pointer any more): rescaling
            // mid-drag moved the slider under the pointer and the value jumped between the ends, and
            // waiting for the release event missed releases the panel never saw.
            if (_pendingScale >= 0f && GUIUtility.hotControl == 0) ApplyPendingScale();
            y += 30;

            int d = Segmented(new Rect(x, y, w, 24), "Rows", (int)_density, DensityLabels);
            if (d != (int)_density) { _density = (LiveDataDensity)d; _rowsDirty = true; SaveWindowPrefs(); }
            y += 32;

            int k = Segmented(new Rect(x, y, w, 24), "Dock", (int)_dock, DockLabels);
            if (k != (int)_dock) { _dock = (LiveDataDock)k; SaveWindowPrefs(); }
            y += 32;

            int t = Segmented(new Rect(x, y, w, 24), "Touch", (int)_touchPref, TouchLabels);
            if (t != (int)_touchPref) { _touchPref = (LiveDataTouchMode)t; _rowsDirty = true; SaveWindowPrefs(); }
            y += 34;

            bool fade = Checkbox(new Rect(x, y, w, 20), _fadeWhenIdle, "Fade when the pointer is elsewhere");
            if (fade != _fadeWhenIdle) { _fadeWhenIdle = fade; SaveWindowPrefs(); }
            y += 30;

            if (GUI.Button(new Rect(x, y, 130, 24), "Show the tips again", _ghostButtonStyle))
            {
                _viewOptionsOpen = false;
                StartCoach();
            }
        }

        private int Segmented(Rect r, string label, int value, string[] options)
        {
            GUI.Label(new Rect(r.x, r.y, 58, r.height), label, _statusStyle);
            float x = r.x + 58, w = (r.width - 58) / options.Length;
            for (int i = 0; i < options.Length; i++)
            {
                Rect b = new Rect(x + i * w, r.y, w - 2, r.height);
                if (GUI.Button(b, options[i], i == value ? _accentButtonStyle : _ghostButtonStyle)) value = i;
            }
            return value;
        }

        // ---------------------------------------------------------------------------------------
        // First-run tips: three short steps, once per person.
        // ---------------------------------------------------------------------------------------

        private const string CoachPref = PrefPrefix + "coachSeen";
        private Rect _coachRect;

        private static readonly string[] CoachTitles =
        {
            "Your data, found for you",
            "Change it while it runs",
            "Keep what works"
        };

        private static readonly string[] CoachTexts =
        {
            "Every ScriptableObject in your project, grouped by type. Search finds assets <b>and</b> fields - " +
            "type “damage” to find every damage value. Star the ones you tune often.",
            "Type a value, drag a field's label, or type <b>+10%</b>, <b>*1.5</b> or <b>=100/3</b>. " +
            "The game uses the new value at once. Changed fields get an amber mark; right-click one to revert it.",
            "Save keeps your changes. Anything you do not save is put back when Play Mode ends, so " +
            "experiments never leak into your project. The History tab can undo any single change."
        };

        private void StartCoach()
        {
            CloseAllPopups();
            _coachStep = 0;
        }

        private void FinishCoach()
        {
            _coachStep = -1;
            PlayerPrefs.SetInt(CoachPref, 1);
        }

        private void MaybeStartCoach()
        {
            if (_coachStep < 0 && PlayerPrefs.GetInt(CoachPref, 0) == 0) StartCoach();
        }

        private void DrawCoachMarks(float w, float h)
        {
            if (_coachStep < 0) return;

            Rect target = _coachStep == 0 ? _sidebarListRect : _coachStep == 1 ? _mainRect : _saveAllRect;
            if (Event.current.type == EventType.Repaint)
            {
                // Dim everything, then outline what the step is about.
                GUI.DrawTexture(new Rect(0, 0, w, h), Tex(new Color(0f, 0f, 0f, 0.45f)));
                Rect t = new Rect(target.x - 2, target.y - 2, target.width + 4, target.height + 4);
                GUI.DrawTexture(new Rect(t.x, t.y, t.width, 2), Tex(T.Accent));
                GUI.DrawTexture(new Rect(t.x, t.yMax - 2, t.width, 2), Tex(T.Accent));
                GUI.DrawTexture(new Rect(t.x, t.y, 2, t.height), Tex(T.Accent));
                GUI.DrawTexture(new Rect(t.xMax - 2, t.y, 2, t.height), Tex(T.Accent));
            }

            float bw = Mathf.Min(320f, w - 40f);
            float bh = _bubbleTextStyle.CalcHeight(new GUIContent(CoachTexts[_coachStep]), bw - 28f) + 88f;
            float bx, by;
            if (_coachStep == 0) { bx = Mathf.Min(target.xMax + 14f, w - bw - 10f); by = target.y + 20f; }
            else if (_coachStep == 1) { bx = target.x + (target.width - bw) * 0.5f; by = target.y + 90f; }
            else { bx = w - bw - 10f; by = target.y - bh - 14f; }
            _coachRect = new Rect(Mathf.Max(10f, bx), Mathf.Max(10f, by), bw, bh);

            Rect r = _coachRect;
            Panel(r);
            GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, 3), Tex(T.Accent));
            GUI.Label(new Rect(r.x + 14, r.y + 12, r.width - 60, 22), CoachTitles[_coachStep], _bubbleTitleStyle);
            GUI.Label(new Rect(r.x, r.y + 12, r.width - 14, 22), (_coachStep + 1) + " / 3", _countStyle);
            GUI.Label(new Rect(r.x + 14, r.y + 40, r.width - 28, r.height - 88), CoachTexts[_coachStep], _bubbleTextStyle);

            bool last = _coachStep == CoachTitles.Length - 1;
            Rect next = new Rect(r.xMax - 94, r.yMax - 38, 80, 26);
            Rect skip = new Rect(r.x + 14, r.yMax - 38, 70, 26);
            if (GUI.Button(next, last ? "Got it" : "Next", _accentButtonStyle)) { if (last) FinishCoach(); else _coachStep++; }
            if (!last && GUI.Button(skip, "Skip", _ghostButtonStyle)) FinishCoach();
        }
    }
}
