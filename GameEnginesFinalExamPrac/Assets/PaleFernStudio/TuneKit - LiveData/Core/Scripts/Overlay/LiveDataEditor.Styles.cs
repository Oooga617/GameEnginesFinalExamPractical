// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.Collections.Generic;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    public partial class LiveDataEditor
    {
        // --- V2 styles (the field drawers keep using the 1.x style names, restyled below) ---
        private GUIStyle _barTitleStyle;
        private GUIStyle _headerMetaStyle;
        private GUIStyle _recStyle, _countStyleLeft, _pinStyle, _pinKeyStyle, _pinOkStyle;
        private GUIStyle _pillStyle;
        private GUIStyle _proPillStyle;
        private GUIStyle _changedPillStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _typeHeaderStyle;
        private GUIStyle _rowStyle;
        private GUIStyle _rowSelectedStyle;
        private GUIStyle _rowHintStyle;
        private GUIStyle _countStyle;
        private GUIStyle _iconButtonStyle;
        private GUIStyle _accentButtonStyle;
        private GUIStyle _ghostButtonStyle;
        private GUIStyle _dangerButtonStyle;
        private GUIStyle _menuItemStyle;
        private GUIStyle _menuItemDisabledStyle;
        private GUIStyle _bubbleTitleStyle;
        private GUIStyle _bubbleTextStyle;
        private GUIStyle _emptyTitleStyle;
        private GUIStyle _emptyTextStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _tabStyle;
        private GUIStyle _tabActiveStyle;
        private GUIStyle _fieldLabelStyle;
        private GUIStyle _unitStyle;
        private GUIStyle _searchInputStyle;

        private readonly Dictionary<Color, Texture2D> _solid = new Dictionary<Color, Texture2D>();
        private LiveDataIconSet _icons;

        // A cached 1x1 texture of one colour. Owned, so it is destroyed with everything else.
        private Texture2D Tex(Color c)
        {
            Texture2D t;
            if (_solid.TryGetValue(c, out t) && t != null) return t;
            t = MakeTex(1, 1, c);
            _solid[c] = t;
            return t;
        }

        private Texture2D Icon(string name)
        {
            if (_icons == null) _icons = new LiveDataIconSet();
            return _icons.Get(name);
        }

        // Initializes textures and GUI styles. Called lazily on first OnGUI to avoid doing unnecessary work if the editor is never opened.
        private void InitStyles()
        {
            if (_stylesInitialized && _bgDark != null) return;

            _bgDark = Tex(T.Bg1);
            _bgDarker = Tex(T.Bg2);
            _bgTitle = Tex(T.Bg0);
            _bgAccent = Tex(T.AccentSoft);
            _bgGreen = Tex(T.Accent);
            _bgRed = Tex(T.Danger);
            _bgHover = Tex(T.Bg3);

            // Single-line by default. The runtime skin's label word-wraps, and a label drawn in a rect
            // measured to its own width can wrap on rounding ("Boar/d", "Compar/e" on the tabs). Styles
            // meant for paragraphs set wordWrap themselves.
            GUIStyle label = new GUIStyle(GUI.skin.label) { wordWrap = false };
            bool skinWraps = GUI.skin.label.wordWrap;

            _windowStyle = new GUIStyle(GUI.skin.window);
            foreach (var s in new[] { _windowStyle.normal, _windowStyle.onNormal, _windowStyle.hover, _windowStyle.onHover,
                                      _windowStyle.active, _windowStyle.onActive, _windowStyle.focused, _windowStyle.onFocused })
            {
                s.background = Tex(T.Line);
            }
            _windowStyle.border = new RectOffset(1, 1, 1, 1);
            _windowStyle.padding = new RectOffset(0, 0, 0, 0);

            _titleBarStyle = new GUIStyle(GUIStyle.none) { normal = { background = Tex(T.Bg0) } };

            _titleLabelStyle = new GUIStyle(label)
            {
                fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0), normal = { textColor = T.Text }
            };
            _barTitleStyle = new GUIStyle(_titleLabelStyle) { fontSize = 13 };

            _pillStyle = new GUIStyle(label)
            {
                fontSize = 9, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(6, 6, 1, 1), normal = { textColor = T.Accent, background = Tex(T.AccentSoft) }
            };
            _proPillStyle = new GUIStyle(_pillStyle) { normal = { textColor = T.ProText, background = Tex(T.Pro) } };
            _changedPillStyle = new GUIStyle(_pillStyle)
            {
                normal = { textColor = T.ProText, background = Tex(T.Changed) }
            };

            _iconButtonStyle = new GUIStyle(GUIStyle.none)
            {
                alignment = TextAnchor.MiddleCenter, padding = new RectOffset(5, 5, 5, 5),
                hover = { background = Tex(T.Bg3) }, active = { background = Tex(T.Line) }
            };
            _titleButtonStyle = _iconButtonStyle;
            _closeButtonStyle = new GUIStyle(_iconButtonStyle) { hover = { background = Tex(T.Danger) } };
            _boltButtonStyle = new GUIStyle(_iconButtonStyle);

            _accentButtonStyle = new GUIStyle(GUI.skin.button)
            {
                // Single line: a label in a button sized to its text wrapped on rounding and vanished
                // onto a hidden second line ("Back" showed as an empty button).
                wordWrap = false,
                fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0), margin = new RectOffset(2, 2, 2, 2), padding = new RectOffset(10, 10, 4, 4),
                normal = { background = Tex(T.Accent), textColor = T.ProText },
                hover = { background = Tex(T.AccentHover), textColor = T.ProText },
                active = { background = Tex(T.Accent), textColor = T.ProText }
            };
            _ghostButtonStyle = new GUIStyle(_accentButtonStyle)
            {
                fontStyle = FontStyle.Normal,
                normal = { background = Tex(T.Bg2), textColor = T.Text },
                hover = { background = Tex(T.Bg3), textColor = T.Text },
                active = { background = Tex(T.Line), textColor = T.Text }
            };

            _sectionStyle = new GUIStyle(label)
            {
                fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0), normal = { textColor = T.Text3 }
            };
            _typeHeaderStyle = new GUIStyle(_sectionStyle) { normal = { textColor = T.Text2 } };
            _countStyle = new GUIStyle(_sectionStyle) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Normal };

            _rowStyle = new GUIStyle(label)
            {
                fontSize = 12, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(0, 0, 0, 0), normal = { textColor = T.Text }
            };
            _rowSelectedStyle = new GUIStyle(_rowStyle) { fontStyle = FontStyle.Bold, normal = { textColor = T.Text } };
            _rowHintStyle = new GUIStyle(_rowStyle) { fontSize = 11, fontStyle = FontStyle.Italic, wordWrap = true, normal = { textColor = T.Text3 } };

            // 1.x browser styles, still used by a couple of drawers.
            _headerStyle = _typeHeaderStyle;
            _itemStyle = _rowStyle;
            _selectedItemStyle = _rowSelectedStyle;
            _dirtyItemStyle = new GUIStyle(_rowStyle) { normal = { textColor = T.Changed } };
            _foldoutStyle = new GUIStyle(label) { fontSize = 10, alignment = TextAnchor.MiddleCenter, normal = { textColor = T.Text3 } };

            _zebraStyleEven = new GUIStyle(GUI.skin.box) { normal = { background = Tex(T.Bg2) }, border = new RectOffset(0, 0, 0, 0) };
            _zebraStyleOdd = _zebraStyleEven;

            _inspectorHeaderStyle = new GUIStyle(GUIStyle.none)
            {
                normal = { background = Tex(T.Bg1) }, padding = new RectOffset(12, 12, 10, 10)
            };
            _inspectorPaddingStyle = new GUIStyle { padding = new RectOffset(12, 12, 10, 12) };

            _flatButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 11, alignment = TextAnchor.MiddleCenter, border = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(2, 2, 2, 2), padding = new RectOffset(6, 6, 3, 3),
                normal = { background = Tex(T.Bg2), textColor = T.Text },
                hover = { background = Tex(T.Bg3), textColor = T.Text },
                active = { background = Tex(T.AccentSoft), textColor = T.Text }
            };
            _saveButtonStyle = _accentButtonStyle;
            _revertButtonStyle = _ghostButtonStyle;
            _dangerButtonStyle = new GUIStyle(_accentButtonStyle)
            {
                normal = { background = Tex(T.Danger), textColor = Color.white },
                hover = { background = Tex(Color.Lerp(T.Danger, Color.white, 0.15f)), textColor = Color.white },
                active = { background = Tex(T.Danger), textColor = Color.white }
            };

            _searchFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 12, border = new RectOffset(2, 2, 2, 2), padding = new RectOffset(6, 6, 3, 3),
                normal = { background = Tex(T.Bg2), textColor = T.Text },
                hover = { background = Tex(T.Bg3), textColor = T.Text },
                focused = { background = Tex(T.Bg3), textColor = T.Text },
                active = { background = Tex(T.Bg3), textColor = T.Text },
                fixedHeight = 22
            };
            _searchInputStyle = new GUIStyle(_searchFieldStyle) { padding = new RectOffset(26, 22, 4, 4), fixedHeight = 26 };

            _textAreaStyle = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 12, wordWrap = true, border = new RectOffset(2, 2, 2, 2), padding = new RectOffset(6, 6, 4, 4),
                normal = { background = Tex(T.Bg2), textColor = T.Text },
                hover = { background = Tex(T.Bg3), textColor = T.Text },
                focused = { background = Tex(T.Bg3), textColor = T.Text },
                active = { background = Tex(T.Bg3), textColor = T.Text }
            };

            _placeholderStyle = new GUIStyle(label)
            {
                fontSize = 12, fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(26, 0, 0, 0), normal = { textColor = T.Text3 }
            };

            _miniLabelStyle = new GUIStyle(label) { fontSize = 10, alignment = TextAnchor.MiddleLeft, normal = { textColor = T.Text2 } };
            _headerMetaStyle = new GUIStyle(_miniLabelStyle) { wordWrap = false, clipping = TextClipping.Clip };
            _hudValueStyle = new GUIStyle(_miniLabelStyle) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold, fontSize = 11, normal = { textColor = T.Text } };
            _countStyleLeft = new GUIStyle(_miniLabelStyle) { normal = { textColor = T.Text3 } };
            _recStyle = new GUIStyle(_miniLabelStyle) { fontStyle = FontStyle.Bold, fontSize = 9, normal = { textColor = T.Danger } };
            _miniButtonStyle = new GUIStyle(_flatButtonStyle) { fontSize = 10, fixedHeight = 18, padding = new RectOffset(4, 4, 1, 1) };

            _searchClearButtonStyle = new GUIStyle(_iconButtonStyle) { padding = new RectOffset(5, 5, 5, 5) };

            _headerAttributeStyle = new GUIStyle(label) { richText = true, fontSize = 11, wordWrap = skinWraps, normal = { textColor = T.Accent } };
            foreach (var s in new[] { _headerAttributeStyle.hover, _headerAttributeStyle.active, _headerAttributeStyle.focused })
            {
                s.textColor = T.Accent;
            }

            _richLabelStyle = new GUIStyle(label) { richText = true, fontSize = 12, wordWrap = skinWraps, clipping = TextClipping.Clip, normal = { textColor = T.Text2 } };
            _fieldLabelStyle = _richLabelStyle;
            _richLabelWhiteStyle = new GUIStyle(_richLabelStyle) { normal = { textColor = T.Text } };
            _richLabelGrayStyle = new GUIStyle(_richLabelStyle) { normal = { textColor = T.Text3 } };
            _unitStyle = new GUIStyle(label) { fontSize = 10, alignment = TextAnchor.MiddleLeft, normal = { textColor = T.Text3 } };

            _scaleLabelStyle = new GUIStyle(_miniLabelStyle) { alignment = TextAnchor.MiddleRight };
            _assetTitleStyle = new GUIStyle(label)
            {
                fontSize = 15, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip, normal = { textColor = T.Text }
            };
            _pinStyle = new GUIStyle(_assetTitleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
            _pinKeyStyle = new GUIStyle(_ghostButtonStyle) { fontSize = 20 };      // a keypad, often on a phone
            _pinOkStyle = new GUIStyle(_accentButtonStyle) { fontSize = 16 };
            _dirtyLabelStyle = _changedPillStyle;

            _flatTabActiveStyle = new GUIStyle(_miniLabelStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = T.Text } };
            _flatTabInactiveStyle = new GUIStyle(_miniLabelStyle) { alignment = TextAnchor.MiddleCenter, normal = { textColor = T.Text3 } };

            _tabStyle = new GUIStyle(label)
            {
                fontSize = 12, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(12, 12, 0, 0),
                normal = { textColor = T.Text2 }, hover = { textColor = T.Text }
            };
            _tabActiveStyle = new GUIStyle(_tabStyle) { fontStyle = FontStyle.Bold, normal = { textColor = T.Text } };

            _menuItemStyle = new GUIStyle(label)
            {
                fontSize = 12, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(30, 10, 0, 0),
                normal = { textColor = T.Text }
            };
            _menuItemDisabledStyle = new GUIStyle(_menuItemStyle) { normal = { textColor = T.Text3 } };

            _bubbleTitleStyle = new GUIStyle(label) { fontSize = 13, fontStyle = FontStyle.Bold, wordWrap = true, normal = { textColor = T.Text } };
            _bubbleTextStyle = new GUIStyle(label) { fontSize = 12, wordWrap = true, richText = true, normal = { textColor = T.Text2 } };
            _emptyTitleStyle = new GUIStyle(_bubbleTitleStyle) { alignment = TextAnchor.MiddleCenter };
            _emptyTextStyle = new GUIStyle(_bubbleTextStyle) { alignment = TextAnchor.MiddleCenter };
            _statusStyle = new GUIStyle(label) { fontSize = 11, alignment = TextAnchor.MiddleLeft, normal = { textColor = T.Text2 } };

            _resizeHandleStyle = new GUIStyle(label);

            GUI.skin.verticalScrollbar.normal.background = Tex(T.Bg1);
            GUI.skin.verticalScrollbar.fixedWidth = 10;
            GUI.skin.verticalScrollbarThumb.normal.background = Tex(T.Bg3);
            GUI.skin.verticalScrollbarThumb.hover.background = Tex(T.Line);
            GUI.skin.verticalScrollbarThumb.fixedWidth = 10;

            GUI.skin.horizontalScrollbar.normal.background = Tex(T.Bg1);
            GUI.skin.horizontalScrollbar.fixedHeight = 10;
            GUI.skin.horizontalScrollbarThumb.normal.background = Tex(T.Bg3);
            GUI.skin.horizontalScrollbarThumb.hover.background = Tex(T.Line);
            GUI.skin.horizontalScrollbarThumb.fixedHeight = 10;

            _stylesInitialized = true;
        }

        // Utility method to create a solid color texture for backgrounds and accents
        private Texture2D MakeTex(int width, int height, Color col)
        {
            Color[] pix = new Color[width * height];
            for (int i = 0; i < pix.Length; ++i) pix[i] = col;
            Texture2D result = new Texture2D(width, height) { hideFlags = HideFlags.HideAndDontSave };
            result.SetPixels(pix);
            result.Apply();
            _ownedTextures.Add(result);
            return result;
        }

        // Textures created with `new Texture2D` are unmanaged and are not collected when the last
        // reference goes away - they have to be destroyed explicitly. Styles are rebuilt on every
        // OnEnable, so without this the previous set is abandoned each time, and in a player that
        // leaks for the lifetime of the process.
        private void ReleaseOwnedTextures()
        {
            for (int i = 0; i < _ownedTextures.Count; i++) DestroyTexture(_ownedTextures[i]);
            _ownedTextures.Clear();
            _solid.Clear();

            if (_icons != null) { _icons.Dispose(); _icons = null; }

            DestroyTexture(_hueTexture);
            _hueTexture = null;

            ClearColorStates();
            _stylesInitialized = false;
        }

        // Picker state is keyed by field path, so entries for a previously selected asset can never
        // be reached again. Dropping them on selection change is what bounds the dictionary.
        private void ClearColorStates()
        {
            foreach (var kvp in _colorStates)
            {
                if (kvp.Value != null) DestroyTexture(kvp.Value.SVTexture);
            }
            _colorStates.Clear();
        }

        private static void DestroyTexture(Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) Destroy(tex);
            else DestroyImmediate(tex);
        }
    }
}
