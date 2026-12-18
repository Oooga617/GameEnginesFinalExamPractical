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
using LiveData.Core.Model;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace LiveData.Core
{
    /// <summary>
    /// In-Game editor for inspecting and modifying ScriptableObject data at runtime.
    /// Provides a searchable list of all ScriptableObjects in the project and an inspector for editing their fields.
    /// Changes made through this editor can trigger events for reactive programming without polling.
    /// </summary>

    /// <remarks>
    /// This class is designed to be attached to a GameObject in your scene.
    /// It will automatically find all ScriptableObjects in the project and allow you to edit them at runtime.
    /// </remarks>

    public partial class LiveDataEditor : MonoBehaviour
    {
        // --- SKU seams ---
        // These are implemented in LiveDataEditor.Pro.cs. That file ships only in Pro, and an
        // unimplemented partial method compiles away to nothing at every call site, so Lite
        // carries no dead code - the capability is simply absent. (Also: AddProAssetMenuItems in
        // Overlay/Inspector, SaveInBuild in Overlay/Window.)

        /// <summary>Raises the public field-changed event. Pro only.</summary>
        partial void RaiseFieldChanged(Reflection.FieldData field, object newValue);

        /// <summary>Sets <see cref="_runtimeEditingEnabled"/>. Pro only, so Lite stays editor-bound.</summary>
        partial void EnableRuntimeEditing();

        // Stays false in Lite, because nothing implements EnableRuntimeEditing there.
        private bool _runtimeEditingEnabled;

        // --- Configuration ---
        [Header("Configuration")]
        // Read only by the legacy Input Manager branch of CheckToggleInput(). Under the new
        // Input System that read is compiled out, so the compiler reports CS0414 even though
        // the field is required. It must stay serialized in both configurations so the value
        // survives a project switching input backend.
#pragma warning disable 0414
        [SerializeField] private KeyCode toggleKeyLegacy = KeyCode.F12;
        [SerializeField] private string toggleKeyNew = "F12";   // the mirror case: unread under the legacy Input Manager
#pragma warning restore 0414
        [SerializeField] private bool autoRefreshOnOpen = true;

        [Tooltip("If true, changes made during Play Mode will be undone when you stop playing (unless you clicked Save).")]
        [SerializeField] private bool restoreOnClose = true;

        [Tooltip("Open and close the overlay with a three-finger tap, for phones and tablets that have no F12 key.")]
        [SerializeField] private bool threeFingerTap = true;

        [Tooltip("Keep this overlay alive across scene loads, so one instance in your first scene covers the whole " +
                 "game. Only applies when this component sits on a root GameObject. GameObject > TuneKit LiveData " +
                 "Overlay creates one set up this way.")]
        [SerializeField] private bool persistAcrossScenes = false;

        [Tooltip("ScriptableObjects whose namespace starts with any of these are left out of the list. Use it for " +
                 "third-party plugin settings that are not your game data. Matches whole segments, so \"DG.Tweening\" " +
                 "hides DG.Tweening.Core but not DG.TweeningExtras.")]
        [SerializeField] private string[] hiddenNamespaces =
        {
            "DG.Tweening", "FMODUnity", "Sirenix", "Cinemachine", "Rewired", "I2.Loc", "Photon", "PlayFab", "MoreMountains.Tools"
        };

        [Header("UI Scaling")]
        [Tooltip("Base scale multiplier for high-DPI (4K) screens.")]
        [SerializeField, Range(0.5f, 2f)] private float uiScale = 1.0f;
        [HideInInspector]
        [SerializeField] private float _lastUiScale = 1.0f;

        // --- State ---
        public static LiveDataEditor Instance { get; private set; }
        private bool _isVisible = false;
        private Rect _windowRect = new Rect(20, 20, 700, 500);

        // --- UI Styles & Layout ---
        private float _sidebarWidth = 250f;
        private bool _isInteracting = false;

        // Cursor-to-corner distance captured when a resize drag starts.
        private Vector2 _resizeGrabOffset;

        private class ColorState
        {
            public float H, S, V;
            public Texture2D SVTexture;
            public bool IsInit;
        }
        private Dictionary<string, ColorState> _colorStates = new Dictionary<string, ColorState>();

        // Every Texture2D this component allocates, so they can all be destroyed on disable.
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();

        // Reused by UpdateSVTexture so dragging the hue bar does not allocate a 64x64 Color[]
        // on every frame of the drag.
        private Color[] _svPixelBuffer;

        private Dictionary<Type, bool> _categoryFoldouts = new Dictionary<Type, bool>();
        private Dictionary<string, int> _colorFieldModes = new Dictionary<string, int>();
        private object _currentPickerTarget;
        private int _currentPickerIndex = -1;
        // --- GUI Styles ---
        private GUIStyle _titleButtonStyle;
        private GUIStyle _textAreaStyle;
        private GUIStyle _headerAttributeStyle;
        private GUIStyle _windowStyle;
        private GUIStyle _titleBarStyle;
        private GUIStyle _titleLabelStyle;
        private GUIStyle _closeButtonStyle;
        private GUIStyle _searchClearButtonStyle;
        private GUIStyle _boltButtonStyle;
        private GUIStyle _resizeHandleStyle;

        // List/Browser Styles
        private GUIStyle _headerStyle;
        private GUIStyle _itemStyle;
        private GUIStyle _selectedItemStyle;
        private GUIStyle _zebraStyleEven;
        private GUIStyle _zebraStyleOdd;
        // Inspector/Toolbar Styles
        private GUIStyle _inspectorHeaderStyle;
        private GUIStyle _flatButtonStyle;
        private GUIStyle _saveButtonStyle;
        private GUIStyle _revertButtonStyle;
        private GUIStyle _searchFieldStyle;

        // Mini styles
        private GUIStyle _miniLabelStyle;
        private GUIStyle _miniButtonStyle;

        private GUIStyle _placeholderStyle;
        private GUIStyle _foldoutStyle;

        // Hoisted out of the per-field draw path. These were allocated fresh on every field on
        // every repaint, which is the same class of per-frame garbage the reflection cache exists
        // to avoid - just in the UI layer instead of the reflection layer.
        private GUIStyle _richLabelStyle;
        private GUIStyle _richLabelWhiteStyle;
        private GUIStyle _richLabelGrayStyle;
        private GUIStyle _scaleLabelStyle;
        private GUIStyle _dirtyItemStyle;
        private GUIStyle _assetTitleStyle;
        private GUIStyle _dirtyLabelStyle;
        private GUIStyle _inspectorPaddingStyle;
        private GUIStyle _flatTabActiveStyle;
        private GUIStyle _flatTabInactiveStyle;

        // Textures
        private Texture2D _bgDark;         // Main background #282828
        private Texture2D _bgDarker;       // Sidebar/Inset #1E1E1E
        private Texture2D _bgTitle;        // Title Bar #333333
        private Texture2D _bgAccent;       // Selection Blue #3A7CA5
        private Texture2D _bgGreen;        // Save Action #2E7D32
        private Texture2D _bgRed;          // Destructive Action #C62828
        private Texture2D _bgHover;        // Subtle hover white alpha
        private Texture2D _hueTexture;     // Shared texture for the hue bar

        private bool _stylesInitialized = false;

        // Layout State
        private Vector2 _leftPanelScroll;
        private Vector2 _rightPanelScroll;
        private ScriptableObject _selectedInstance;
        private List<FieldData> _currentFields;
        private bool _isMinimized = false;
        private Rect _currentDrawRect;

        // Persistence State
        private Dictionary<string, bool> _expandedStates = new Dictionary<string, bool>();
        private string _searchFilter = "";
        private int _searchFieldInstanceID = 0;
        // Data
        private Dictionary<Type, List<ScriptableObject>> _groupedObjects;
        private int _totalObjectCount = 0;

        private float _windowAlpha = 1f;
        private float _dragAccumulator = 0f;

        // The sidebar's row model lives in Overlay/LiveDataEditor.Browser.cs.

        // --- Unsaved-change tracking ---
        // Which assets are unsaved, which fields changed and what they used to be. Comparisons
        // serialise the asset, so they run when something changes - an edit, an action, an undo -
        // and on a slow timer for the selected asset (to catch the game itself writing to it), never
        // per row per frame. The per-frame version cost 1.3 MB of garbage a frame with one large
        // asset selected.
        private readonly ChangeTracker _tracker = new ChangeTracker();
        private float _nextDirtyCheck;

        // Settings: the project-wide asset once it exists, otherwise this component's own 1.x fields.
        private LiveDataSettings _fallbackSettings;

        /// <summary>Copies the Pro-only component fields into fallback settings. Pro only.</summary>
        partial void CopyProSettings(LiveDataSettings settings);

        private LiveDataSettings Cfg
        {
            get
            {
                var active = LiveDataSettings.Active;
                if (active != null) return active;
                if (_fallbackSettings == null)
                {
                    _fallbackSettings = ScriptableObject.CreateInstance<LiveDataSettings>();
                    _fallbackSettings.hideFlags = HideFlags.HideAndDontSave;
                    _fallbackSettings.toggleKeyLegacy = toggleKeyLegacy;
                    _fallbackSettings.toggleKeyNew = toggleKeyNew;
                    _fallbackSettings.threeFingerTap = threeFingerTap;
                    _fallbackSettings.autoRefreshOnOpen = autoRefreshOnOpen;
                    _fallbackSettings.restoreOnClose = restoreOnClose;
                    _fallbackSettings.uiScale = uiScale;
                    _fallbackSettings.hiddenNamespaces = hiddenNamespaces;
                    CopyProSettings(_fallbackSettings);
                }
                return _fallbackSettings;
            }
        }

        private readonly Dictionary<System.Reflection.MethodInfo, GUIContent> _actionLabels =
            new Dictionary<System.Reflection.MethodInfo, GUIContent>();

        // Long collections are drawn a page at a time. Laying out 1,000 rows every event took the
        // frame to 67 ms.
        private const int ListPageSize = 50;

        private bool _touchToggleHeld;

        private void Awake()
        {
            if (!Application.isPlaying) return;
#if LIVEDATA_DISABLE
            // Switched off for this build (Scripting Define Symbols). Nothing of the overlay runs.
            enabled = false;
            return;
#endif

            // A persistent overlay from an earlier scene already covers this one. Two live overlays
            // would share one window ID and both answer the toggle key.
            if (Instance != null && Instance != this && Instance.persistAcrossScenes)
            {
                enabled = false;
                Destroy(this);
                return;
            }

            if (!persistAcrossScenes) return;

            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            else Debug.LogWarning("[LiveData] Persist Across Scenes only works on a root GameObject. " +
                                  "'" + name + "' has a parent, so the overlay will stay in this scene only.");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_fallbackSettings != null) DestroyImmediate(_fallbackSettings);
        }

        // --- Public API ---

        /// <summary>Opens the overlay. Call this from your own debug button, or on platforms with no keyboard.</summary>
        public static void Show() { if (Instance != null) Instance.SetVisible(true); }

        /// <summary>Closes the overlay.</summary>
        public static void Hide() { if (Instance != null) Instance.SetVisible(false); }

        /// <summary>Opens the overlay if it is closed, and closes it if it is open.</summary>
        public static void Toggle() { if (Instance != null) Instance.SetVisible(!Instance._isVisible); }

        /// <summary>True while the overlay is open.</summary>
        public static bool IsVisible { get { return Instance != null && Instance._isVisible; } }

        private void SetVisible(bool visible)
        {
            if (visible && !Application.isEditor && !_runtimeEditingEnabled) return; // Lite, or a gated build
            if (visible == _isVisible) return;

            _isVisible = visible;
            if (!_isVisible) { CloseAllPopups(); return; }

            // Scanning is deferred to the first open. Doing it in Start meant a Pro build loaded
            // every catalogued asset - and every texture and prefab they reference - on the first
            // frame, even if nobody ever opened the overlay.
            if (Cfg.autoRefreshOnOpen || _groupedObjects == null) RefreshData();
            NoteFirstOpen();
            MaybeStartCoach();
        }

        private void OnValidate()
        {
            if (Application.isPlaying && !Mathf.Approximately(uiScale, _lastUiScale))
            {
                float newScale = Mathf.Clamp(uiScale, 0.5f, 2.0f);
                float ratio = _lastUiScale / newScale;

                _windowRect.width *= ratio;
                _windowRect.height *= ratio;
                _sidebarWidth *= ratio;

                _windowRect.width = Mathf.Max(_windowRect.width, 450f / newScale);
                _windowRect.height = Mathf.Max(_windowRect.height, 300f / newScale);
                _sidebarWidth = Mathf.Clamp(_sidebarWidth, 150f / newScale, _windowRect.width - (200f / newScale));

                _lastUiScale = newScale;
                uiScale = newScale;
            }
            else if (!Application.isPlaying)
            {
                _lastUiScale = uiScale;
            }
        }

        /// <summary>Remote Link (Pro): answer the editor from a development build.</summary>
        partial void StartRemote();
        partial void StopRemote();

        private void OnEnable()
        {
            Instance = this;
            EnableRuntimeEditing();
            if (_runtimeEditingEnabled) StartRemote();
#if UNITY_EDITOR
            UnityEditor.Undo.undoRedoPerformed += OnUndoRedo;
#endif
            _stylesInitialized = false;
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.Undo.undoRedoPerformed -= OnUndoRedo;
#endif
            StopRemote();
            SessionShutdown();   // a recording session is saved before anything is restored
            if (_prefsLoaded) { SaveWindowPrefs(); PlayerPrefs.Save(); }
            if (Cfg.restoreOnClose && Application.isEditor)
            {
                _tracker.RestoreAll(so => Debug.Log("[LiveData] Auto-Restored " + so.name + " on close."));
            }

            ReleaseOwnedTextures();
        }

        private void OnUndoRedo()
        {
            if (_selectedInstance != null) RebuildFields();
        }

        private void Update()
        {
            // The paywall. Lite has no implementation of EnableRuntimeEditing, so the flag stays
            // false and the overlay never opens in a standalone player. In the editor both SKUs
            // behave identically.
            if (!Application.isEditor && !_runtimeEditingEnabled) return;

            if (CheckToggleInput())
            {
                // Shift + the toggle key goes straight to the Balance Board.
                if (ShiftHeld()) { SetVisible(true); if (_isVisible) OpenBoard(null); }
                else SetVisible(!_isVisible);
            }
            SessionTick();
            SampleWatches();
        }

        private static bool ShiftHeld()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
#else
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
        }

        // Checks for the toggle key input, supporting both the new Input System and the legacy Input Manager.
        private bool CheckToggleInput()
        {
            bool pressed = false;
            int touches = 0;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                var keyControl = Keyboard.current.FindKeyOnCurrentKeyboardLayout(Cfg.toggleKeyNew);
                if (keyControl != null && keyControl.wasPressedThisFrame) pressed = true;
            }
            if (Cfg.threeFingerTap && Touchscreen.current != null)
            {
                var all = Touchscreen.current.touches;
                for (int i = 0; i < all.Count; i++) if (all[i].press.isPressed) touches++;
            }
#else
            if (Input.GetKeyDown(Cfg.toggleKeyLegacy)) pressed = true;
            if (Cfg.threeFingerTap) touches = Input.touchCount;
#endif
            // Fires once as the third finger lands, not every frame the fingers stay down.
            bool held = touches >= 3;
            if (held && !_touchToggleHeld) pressed = true;
            _touchToggleHeld = held;

            return pressed;
        }

        // Refreshes the list of ScriptableObjects and their fields. Called on first open, on every
        // open when Auto Refresh On Open is ticked, and from the refresh button.
        private void RefreshData()
        {
            var allObjects = LiveDataScanner.WithoutNamespaces(LiveDataScanner.FindUserScriptableObjects(), Cfg.hiddenNamespaces);
            FilterForTesters(allObjects);
            _groupedObjects = LiveDataScanner.GroupByType(allObjects);
            _totalObjectCount = allObjects.Count;
            IndexAssets(allObjects);
            RefreshBoardAssets();
            RestoreWatches();
            RefreshDiscoveredWatches();

            if (_selectedInstance != null) RebuildFields();
        }

        // Recomputes whether one object differs from the snapshot taken when it was first selected.
        private void UpdateDirtyState(ScriptableObject so)
        {
            _tracker.Refresh(so);
        }

    }
}