// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.Collections.Generic;
using LiveData.Core.Persistence;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LiveData.Core
{
    // The window: title bar, body (sidebar | main), status bar, docking, scaling, fading.
    public partial class LiveDataEditor
    {
        private const int WindowId = 19283;

        // Screen-space rect in pixels, for input interception. Everything else works in GUI units.
        private Rect _screenRect;
        private Rect _titleDragRect;
        private Rect _sidebarListRect;
        private Rect _mainRect;
        private Rect _saveAllRect;
        private int _resizeMode; // 0 none, 1 floating corner, 2 dock edge

        private static readonly GUIContent CTitle = new GUIContent(LiveDataEdition.ProductName);
        private static readonly GUIContent CClose = new GUIContent("", "Close (F12 opens it again)");
        private static readonly GUIContent CMinimize = new GUIContent("", "Minimize");
        private static readonly GUIContent CDock = new GUIContent("", "Dock: floating, left, right");
        private static readonly GUIContent CView = new GUIContent("", "View options");
        private static readonly GUIContent CPause = new GUIContent("", "Pause the game");
        private static readonly GUIContent CResume = new GUIContent("", "Resume the game");
        private static readonly GUIContent CRestart = new GUIContent("", "Restart the scene");
        private static readonly GUIContent CEmpty = new GUIContent("");
        private float _titleWidth = -1f;

        private void OnGUI()
        {
            if (_hideForCapture) return;
            if (!_isVisible)
            {
                if (Event.current.type == EventType.Repaint) DrawWatchHud();
                return;
            }

            // A PIN, if the project asks for one in builds (Pro).
            bool locked = false;
            CheckPinLock(ref locked);
            if (locked)
            {
                InitStyles();
                DrawPinPad(new Rect(0, 0, Screen.width, Screen.height));
                return;
            }
            if (_groupedObjects == null) RefreshData();

            InitStyles();
            if (!_prefsLoaded) LoadPrefs();

            var originalThumb = GUI.skin.verticalScrollbarThumb.normal.background;
            GUI.skin.settings.cursorColor = T.Accent;
            GUI.skin.settings.selectionColor = T.AccentSoft;

            float scale = EffectiveScale;
            float sw = Screen.width / scale, sh = Screen.height / scale;
            Rect rect = ComputeWindowRect(sw, sh);
            _currentDrawRect = rect;
            _screenRect = new Rect(rect.x * scale, rect.y * scale, rect.width * scale, rect.height * scale);

            // Keep focus while dragging outside the window.
            if (Event.current.rawType == EventType.MouseDown && IsHoveringGUI()) _isInteracting = true;
            else if (Event.current.rawType == EventType.MouseUp) _isInteracting = false;

            if (Event.current.type == EventType.Repaint)
            {
                bool opaque = !_fadeWhenIdle || _isMinimized || _isInteracting || GUIUtility.hotControl != 0 ||
                              IsHoveringGUI() || AnyPopupOpen;
                _windowAlpha = Mathf.MoveTowards(_windowAlpha, opaque ? 1f : 0.6f, Time.unscaledDeltaTime * 6f);
            }

            Matrix4x4 originalMatrix = GUI.matrix;
            Color originalColor = GUI.color;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUI.color = new Color(1f, 1f, 1f, _windowAlpha);

            if (_isMinimized)
            {
                DrawMinimizedTab(rect);
            }
            else
            {
                Rect moved = GUI.Window(WindowId, rect, DrawWindowContent, GUIContent.none, _windowStyle);
                if (_dock == LiveDataDock.Floating && moved.position != rect.position)
                {
                    _windowRect.x = Mathf.Clamp(moved.x, 0f, Mathf.Max(0f, sw - _windowRect.width));
                    _windowRect.y = Mathf.Clamp(moved.y, 0f, Mathf.Max(0f, sh - _windowRect.height));
                }
            }

            GUI.matrix = originalMatrix;
            GUI.color = originalColor;
            GUI.skin.verticalScrollbarThumb.normal.background = originalThumb;

            // Minimized is closed as far as the game view goes: pinned values show, as when it is hidden.
            if (_isMinimized && Event.current.type == EventType.Repaint) DrawWatchHud();
        }

        private Rect ComputeWindowRect(float sw, float sh)
        {
            if (_isMinimized) return new Rect(0f, Mathf.Round(sh * 0.5f - 18f), 150f, 36f);

            if (_dock != LiveDataDock.Floating)
            {
                float w = Mathf.Clamp(_dockWidth, 420f, Mathf.Max(420f, sw - 40f));
                return new Rect(_dock == LiveDataDock.Left ? 0f : sw - w, 0f, w, sh);
            }

            _windowRect.width = Mathf.Clamp(_windowRect.width, 520f, Mathf.Max(520f, sw));
            _windowRect.height = Mathf.Clamp(_windowRect.height, 320f, Mathf.Max(320f, sh));
            _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, sw - _windowRect.width));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, sh - _windowRect.height));
            return _windowRect;
        }

        /// <summary>
        /// True while the pointer is over the overlay, in screen space. Game code should skip its own
        /// click handling (raycasts, camera drags) while this is true, so clicks do not fall through.
        /// </summary>
        public static bool IsHoveringGUI()
        {
            if (Instance == null || !Instance._isVisible) return false;

            Vector2 mousePos = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null) mousePos = Mouse.current.position.ReadValue();
#else
            mousePos = Input.mousePosition;
#endif
            mousePos.y = Screen.height - mousePos.y;
            return Instance._screenRect.Contains(mousePos);
        }

        private void DrawMinimizedTab(Rect r)
        {
            GUI.DrawTexture(r, Tex(T.Line));
            Rect inner = new Rect(r.x, r.y + 1, r.width - 1, r.height - 2);
            GUI.DrawTexture(inner, Tex(T.Bg0));
            if (GUI.Button(inner, CEmpty, _iconButtonStyle)) _isMinimized = false;
            DrawIcon(new Rect(inner.x + 10, inner.y + 9, 18, 18), "logo", T.Accent);
            GUI.Label(new Rect(inner.x + 34, inner.y, inner.width - 34, inner.height), CTitle, _titleLabelStyle);
        }

        private void DrawWindowContent(int windowID)
        {
            float w = _currentDrawRect.width, h = _currentDrawRect.height;
            Event e = Event.current;

            // The fade has to be set in here: GUI.Window draws its contents later, after OnGUI has put
            // GUI.color back, so the colour set around the GUI.Window call never reached them.
            Color windowColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, _windowAlpha);

            // Popups sit on top: clicks inside them must not reach the controls underneath, and a click
            // outside closes them without doing anything else.
            if (_viewOptionsOpen) PlaceViewOptions(w);
            Vector2 realMouse = e.mousePosition;
            EventType realType = e.type;
            bool inPopup = BeginPopupInputShield(e);
            // Moving the pointer away is not enough: scroll views and groups work it out again from the
            // real pointer, so the Board's cells took clicks meant for a menu above them. Mouse events
            // over a popup are hidden from everything underneath.
            bool hideEvent = inPopup && (realType == EventType.MouseDown || realType == EventType.MouseUp ||
                                         realType == EventType.MouseDrag || realType == EventType.ScrollWheel ||
                                         realType == EventType.ContextClick);
            if (hideEvent) e.type = EventType.Ignore;

            // One background for the body, and none under the title and status bars (they draw their own).
            // Panels inside do not fill it again: at the faded alpha every stacked fill made the window
            // more opaque, three layers were ~94%, and Fade did nothing you could see.
            GUI.DrawTexture(new Rect(0, T.TitleHeight, w, h - T.TitleHeight - T.StatusHeight), Tex(T.Bg1));

            DrawTitleBar(new Rect(0, 0, w, T.TitleHeight));

            float bodyY = T.TitleHeight;
            float bodyH = h - T.TitleHeight - T.StatusHeight;
            _sidebarWidth = Mathf.Clamp(_sidebarWidth, 170f, Mathf.Max(170f, w - 300f));

            DrawSidebar(new Rect(0, bodyY, _sidebarWidth, bodyH));
            DrawSidebarDivider(new Rect(_sidebarWidth, bodyY, 1, bodyH));
            _mainRect = new Rect(_sidebarWidth + 1, bodyY, w - _sidebarWidth - 1, bodyH);
            DrawMain(_mainRect);
            DrawStatusBar(new Rect(0, h - T.StatusHeight, w, T.StatusHeight));
            DrawResizeHandles(w, h);

            if (inPopup) e.mousePosition = realMouse;
            if (hideEvent && e.type == EventType.Ignore) e.type = realType;
            DrawPopups(w, h);
            DrawCoachMarks(w, h);
            DrawTooltip(w, h);

            GUI.color = windowColor;
            if (_dock == LiveDataDock.Floating && !AnyPopupOpen) GUI.DragWindow(_titleDragRect);
        }

        private void DrawTitleBar(Rect r)
        {
            GUI.DrawTexture(r, Tex(T.Bg0));
            GUI.DrawTexture(new Rect(0, r.yMax - 1, r.width, 1), Tex(T.Line));

            DrawIcon(new Rect(10, 8, 18, 18), "logo", T.Accent);
            if (_titleWidth < 0) _titleWidth = _barTitleStyle.CalcSize(CTitle).x;
            GUI.Label(new Rect(34, 0, _titleWidth + 4, r.height), CTitle, _barTitleStyle);
            GUI.Label(new Rect(40 + _titleWidth, 10, LiveDataEdition.IsPro ? 34 : 36, 15),
                      LiveDataEdition.IsPro ? "PRO" : "LITE", LiveDataEdition.IsPro ? _proPillStyle : _pillStyle);

            // While a playtest session records, say so - and for how long.
            bool recording = false;
            string clock = null;
            SessionStatus(ref recording, ref clock);
            if (recording)
            {
                Rect rec = new Rect(80 + _titleWidth, 9, 76, 17);
                if (GUI.Button(rec, GUIContent.none, GUIStyle.none)) _tab = Tab.Session;
                GUI.DrawTexture(rec, Tex(new Color(T.Danger.r, T.Danger.g, T.Danger.b, 0.22f)));
                DrawIcon(new Rect(rec.x + 5, rec.y + 4, 9, 9), "dot", T.Danger);
                GUI.Label(new Rect(rec.x + 17, rec.y, rec.width - 18, rec.height), "REC " + clock, _recStyle);
            }

            float x = r.width - 32;
            if (IconButton(new Rect(x, 4, 26, 26), "close", CClose, _closeButtonStyle)) SetVisible(false);
            x -= 28;
            if (IconButton(new Rect(x, 4, 26, 26), "minimize", CMinimize)) _isMinimized = true;
            x -= 28;
            string dockIcon = _dock == LiveDataDock.Left ? "dock_left" : _dock == LiveDataDock.Right ? "dock_right" : "dock_float";
            if (IconButton(new Rect(x, 4, 26, 26), dockIcon, CDock)) CycleDock();
            x -= 28;
            Rect viewRect = new Rect(x, 4, 26, 26);
            if (IconButton(viewRect, "gear", CView)) ToggleViewOptions(viewRect);
            x -= 36;
            bool paused = Time.timeScale == 0f;
            if (IconButton(new Rect(x, 4, 26, 26), paused ? "play" : "pause", paused ? CResume : CPause, null, paused ? T.Changed : T.Text2))
            {
                Time.timeScale = paused ? 1f : 0f;
            }
            x -= 28;
            if (IconButton(new Rect(x, 4, 26, 26), "graph", CWatch, null, _tab == Tab.Watch ? T.Accent : (Color?)null))
            {
                _tab = _tab == Tab.Watch ? Tab.Inspect : Tab.Watch;
                if (_tab == Tab.Watch) RefreshDiscoveredWatches();
            }
            x -= 28;
            if (IconButton(new Rect(x, 4, 26, 26), "record", CSession, null, recording ? T.Danger : (Color?)null)) OpenSessionView();
            x -= 28;
            if (IconButton(new Rect(x, 4, 26, 26), "refresh", CRestart))
            {
                Time.timeScale = 1f;
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (scene.buildIndex >= 0) UnityEngine.SceneManagement.SceneManager.LoadScene(scene.buildIndex);
                else Debug.LogWarning("[LiveData] Restart needs the scene in the build's scene list.");
            }

            _titleDragRect = new Rect(0, 0, x - 4, r.height);
        }

        private void CycleDock()
        {
            _dock = _dock == LiveDataDock.Floating ? LiveDataDock.Left
                  : _dock == LiveDataDock.Left ? LiveDataDock.Right : LiveDataDock.Floating;
            SaveWindowPrefs();
        }

        private void DrawSidebarDivider(Rect line)
        {
            GUI.DrawTexture(line, Tex(T.Line));
            Rect grab = new Rect(line.x - 3, line.y, 7, line.height);
#if UNITY_EDITOR
            UnityEditor.EditorGUIUtility.AddCursorRect(grab, UnityEditor.MouseCursor.ResizeHorizontal);
#endif
            int id = GUIUtility.GetControlID(FocusType.Passive);
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (grab.Contains(e.mousePosition) && e.button == 0) { GUIUtility.hotControl = id; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { _sidebarWidth = e.mousePosition.x; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; SaveWindowPrefs(); e.Use(); }
                    break;
            }
        }

        private void DrawStatusBar(Rect r)
        {
            GUI.DrawTexture(r, Tex(T.Bg0));
            GUI.DrawTexture(new Rect(0, r.y, r.width, 1), Tex(T.Line));

            int dirty = _tracker.DirtyCount;
            Rect text = new Rect(r.x + 12, r.y, r.width * 0.5f, r.height);
            if (dirty > 0)
            {
                DrawIcon(new Rect(text.x, r.y + 11, 8, 8), "dot", T.Changed);
                GUI.Label(new Rect(text.x + 14, r.y, text.width, r.height), UnsavedLabel(dirty), _statusStyle);
            }
            else
            {
                bool note = _overlayStatus != null && Time.realtimeSinceStartup < _overlayStatusUntil;
                GUI.Label(text, note ? _overlayStatus : "No unsaved changes", _statusStyle);   // the sidebar footer already shows the count
            }

            GUIContent saveAll = Application.isEditor ? CSaveAll : CSaveAllJson;
            float saveAllW = Mathf.Max(84f, _accentButtonStyle.CalcSize(saveAll).x + 20f);   // "Save all (JSON)" in a build
            _saveAllRect = new Rect(r.xMax - 8 - saveAllW, r.y + 4, saveAllW, r.height - 8);
            Rect revertAll = new Rect(_saveAllRect.x - 92, _saveAllRect.y, 86, _saveAllRect.height);
            GUI.enabled = dirty > 0;
            if (GUI.Button(revertAll, "Revert all", _ghostButtonStyle)) RevertAllDirty();
            if (GUI.Button(_saveAllRect, saveAll, _accentButtonStyle)) SaveAllDirty();
            GUI.enabled = true;
        }

        private static readonly GUIContent CSaveAll = new GUIContent("Save all"), CSaveAllJson = new GUIContent("Save all (JSON)");
        private readonly List<ScriptableObject> _dirtyScratch = new List<ScriptableObject>();
        private string _unsavedLabel;
        private int _unsavedLabelCount = -1;
        private string _assetCountLabel;
        private int _assetCountLabelCount = -1;

        private string UnsavedLabel(int n)
        {
            if (n != _unsavedLabelCount)
            {
                _unsavedLabelCount = n;
                _unsavedLabel = n == 1 ? "1 asset has unsaved changes" : n + " assets have unsaved changes";
            }
            return _unsavedLabel;
        }

        private string AssetCountLabel()
        {
            if (_totalObjectCount != _assetCountLabelCount)
            {
                _assetCountLabelCount = _totalObjectCount;
                _assetCountLabel = _totalObjectCount == 1 ? "1 asset" : _totalObjectCount + " assets";
            }
            return _assetCountLabel;
        }

        /// <summary>Saves an asset in a build. Pro only: without it, the overlay never opens in a build.</summary>
        partial void SaveInBuild(ScriptableObject so, ref bool saved);

        private void SaveAsset(ScriptableObject so)
        {
            if (so == null) return;
            if (Application.isEditor)
            {
                PersistenceEngine.SaveEditor(so);
                NoteFirstSave();
            }
            else
            {
                bool saved = false;
                SaveInBuild(so, ref saved);
                if (!saved) return;
            }
            _tracker.Rebase(so);
        }

        private void SaveAllDirty()
        {
            _tracker.GetDirty(_dirtyScratch);
            foreach (var so in _dirtyScratch) SaveAsset(so);
            _rowsDirty = true;
        }

        private void RevertAllDirty()
        {
            _tracker.GetDirty(_dirtyScratch);
            foreach (var so in _dirtyScratch)
            {
                _tracker.RevertAll(so);
                _tracker.ForgetHistory(so);
            }
            if (_selectedInstance != null) RebuildFields();
            _rowsDirty = true;
        }

        private void DrawResizeHandles(float w, float h)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            Rect grab;
            if (_dock == LiveDataDock.Floating)
            {
                grab = new Rect(w - 16, h - 16, 16, 16);
                DrawIcon(new Rect(w - 12, h - 12, 9, 9), "dock_right", T.Text3);
#if UNITY_EDITOR
                UnityEditor.EditorGUIUtility.AddCursorRect(grab, UnityEditor.MouseCursor.ResizeUpLeft);
#endif
            }
            else
            {
                grab = _dock == LiveDataDock.Left ? new Rect(w - 5, 0, 5, h) : new Rect(0, 0, 5, h);
#if UNITY_EDITOR
                UnityEditor.EditorGUIUtility.AddCursorRect(grab, UnityEditor.MouseCursor.ResizeHorizontal);
#endif
            }

            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (grab.Contains(e.mousePosition) && e.button == 0)
                    {
                        GUIUtility.hotControl = id;
                        _resizeMode = _dock == LiveDataDock.Floating ? 1 : 2;
                        _resizeGrabOffset = new Vector2(w - e.mousePosition.x, h - e.mousePosition.y);
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        if (_resizeMode == 1)
                        {
                            // Absolute position, not accumulated delta: delta drifts under a scaled matrix.
                            _windowRect.width = e.mousePosition.x + _resizeGrabOffset.x;
                            _windowRect.height = e.mousePosition.y + _resizeGrabOffset.y;
                        }
                        else if (_dock == LiveDataDock.Left)
                        {
                            _dockWidth = e.mousePosition.x;
                        }
                        else
                        {
                            _dockWidth = w - e.mousePosition.x; // local x shrinks as the edge moves right
                        }
                        e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        _resizeMode = 0;
                        SaveWindowPrefs();
                        e.Use();
                    }
                    break;
            }
        }

        private void DrawTooltip(float w, float h)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(GUI.tooltip)) return;
            var content = new GUIContent(GUI.tooltip);
            // A few pixels of slack: sized to the exact text width, rounding wrapped the last word onto
            // a second line the box had no room for ("Rescan for" ...).
            float tw = Mathf.Min(260f, _bubbleTextStyle.CalcSize(content).x + 22f);
            float th = _bubbleTextStyle.CalcHeight(content, tw - 16f) + 10f;
            Vector2 m = Event.current.mousePosition;
            Rect r = new Rect(m.x + 14, m.y + 16, tw, th);
            if (r.xMax > w - 4) r.x = w - 4 - r.width;
            if (r.yMax > h - 4) r.y = m.y - th - 6;
            GUI.DrawTexture(r, Tex(T.Line));
            GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Tex(T.Bg0));
            GUI.Label(new Rect(r.x + 8, r.y + 5, r.width - 16, r.height - 10), content, _bubbleTextStyle);
        }

        // --- small drawing helpers ---

        private void DrawIcon(Rect r, string name, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            Texture2D tex = Icon(name);
            if (tex == null) return;
            Color old = GUI.color;
            GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * old.a);
            GUI.DrawTexture(r, tex);
            GUI.color = old;
        }

        private bool IconButton(Rect r, string icon, GUIContent tooltip, GUIStyle style = null, Color? tint = null)
        {
            bool clicked = GUI.Button(r, tooltip, style ?? _iconButtonStyle);
            bool hover = r.Contains(Event.current.mousePosition);
            float s = Mathf.Min(16f, Mathf.Min(r.width, r.height) - 8f);
            DrawIcon(new Rect(r.x + (r.width - s) * 0.5f, r.y + (r.height - s) * 0.5f, s, s), icon,
                     tint ?? (hover ? T.Text : T.Text2));
            return clicked;
        }

        // A themed checkbox. The default skin's runtime toggle barely differs between on and off.
        private bool Checkbox(Rect r, bool on, string label)
        {
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
            if (Event.current.type == EventType.Repaint)
            {
                Rect box = new Rect(r.x + 1, r.y + (r.height - 16f) * 0.5f, 16, 16);
                bool hover = r.Contains(Event.current.mousePosition);
                GUI.DrawTexture(box, Tex(on ? (hover ? T.AccentHover : T.Accent) : (hover ? T.Line : T.Bg3)));
                if (on) DrawIcon(new Rect(box.x + 2, box.y + 2, 12, 12), "check", T.ProText);
            }
            if (!string.IsNullOrEmpty(label))
                GUI.Label(new Rect(r.x + 24, r.y, Mathf.Max(0f, r.width - 24), r.height), label, _fieldLabelStyle);
            return clicked ? !on : on;
        }

        // The views over the inspector (Board, Watch, Session) go back with a labelled button in the
        // header: a bare x in the corner was easy to miss. Returns the button's left edge, so the
        // header text can stop short of it.
        private readonly GUIContent _backContent = new GUIContent();
        private ScriptableObject _backContentFor;
        private bool _backContentReady;

        private float BackButton(Rect head, out bool clicked)
        {
            if (!_backContentReady || _backContentFor != _selectedInstance)
            {
                _backContentReady = true;
                _backContentFor = _selectedInstance;
                string n = _selectedInstance != null ? _selectedInstance.name : null;
                if (n != null && n.Length > 24) n = n.Substring(0, 23) + "…";
                _backContent.text = n != null ? "Back to " + n : "Back";
            }
            float w = _ghostButtonStyle.CalcSize(_backContent).x + 20f;
            Rect b = new Rect(head.xMax - w - 12f, head.y + 10f, w, 26f);
            clicked = GUI.Button(b, GUIContent.none, _ghostButtonStyle);
            if (Event.current.type == EventType.Repaint)
            {
                // No left chevron in the set: the right one, mirrored. (Rotating the GUI matrix put it in
                // the wrong place under the overlay's scale - a stray "<" above the window.)
                Texture2D tex = Icon("chevron_right");
                if (tex != null)
                {
                    Color old = GUI.color;
                    GUI.color = new Color(T.Text2.r, T.Text2.g, T.Text2.b, T.Text2.a * old.a);
                    GUI.DrawTextureWithTexCoords(new Rect(b.x + 9f, b.y + 8f, 10f, 10f), tex, new Rect(1f, 0f, -1f, 1f));
                    GUI.color = old;
                }
            }
            GUI.Label(new Rect(b.x + 16f, b.y, w - 16f, b.height), _backContent, _ghostButtonStyle);
            return b.x;
        }

        private void Line(Rect r)
        {
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, Tex(T.Line));
        }

        // First-run checklist in the Hub reads these (editor only).
        private static void NoteFirstOpen()
        {
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetBool("TuneKitLiveData.Hub.OpenedOverlay", true);
#endif
        }

        private static void NoteFirstSave()
        {
#if UNITY_EDITOR
            UnityEditor.EditorPrefs.SetBool("TuneKitLiveData.Hub.SavedChange", true);
#endif
        }
    }
}
