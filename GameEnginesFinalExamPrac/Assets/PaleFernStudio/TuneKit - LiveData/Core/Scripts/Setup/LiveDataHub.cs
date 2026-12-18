// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core.Setup
{
    /// <summary>
    /// The package's home: a get-started checklist that ticks itself off, the demo, settings, tips,
    /// what is new, and what each edition includes. Opens once after import; afterwards from
    /// Window &gt; TuneKit LiveData &gt; Hub.
    /// </summary>
    /// <remarks>
    /// The demo is a real URP game, so it ships as a per-pipeline package and is only offered when
    /// it will render on the project's pipeline - a Built-in or HDRP project never gets magenta
    /// materials from it. Variants are found by file name, so adding one needs no code change.
    /// </remarks>
    public class LiveDataHub : EditorWindow
    {
        private const string PackageRoot = "Assets/PaleFernStudio/TuneKit - LiveData";
        private const string DemoFolder = PackageRoot + "/Demo";
        private const string DemoScene = DemoFolder + "/Scenes/LiveData_TowerDefenseDemo.unity";
        private const string SeenKey = "TuneKitLiveData.HubSeen.v2";
        private const string SupportEmail = "paleferndev@gmail.com";

        // Shown where no demo variant fits the pipeline. Compiled into every shipped copy, so the
        // video has to stay live.
        // Each edition shows its own video (the Lite one only shows what Lite has).
        private const string ProVideoUrl = "https://youtu.be/e-KjT2a3r4E";
        private const string LiteVideoUrl = "https://youtu.be/x1PNBBuRJV4";
        private static string DemoVideoUrl { get { return LiveDataEdition.IsPro ? ProVideoUrl : LiteVideoUrl; } }

        private enum Page { Home, Demo, Settings, Learn, WhatsNew, Pro }
        private Page _page = Page.Home;

        private VisualElement _content;
        private readonly List<Button> _navButtons = new List<Button>();
        private LiveDataIconSet _icons;
        private SerializedObject _settings;

        [MenuItem("Window/TuneKit LiveData/Hub", false, 2000)]
        public static void Open()
        {
            var w = GetWindow<LiveDataHub>(false, "TuneKit LiveData", true);
            w.minSize = new Vector2(760, 520);
            w.Show();
        }

        public static void Open(string page)
        {
            Open();
            var w = GetWindow<LiveDataHub>();
            Page p;
            if (Enum.TryParse(page, out p)) w.ShowPage(p);
        }

        [MenuItem("Window/TuneKit LiveData/Project Settings", false, 2012)]
        private static void OpenProjectSettings()
        {
            SettingsService.OpenProjectSettings(LiveDataSettingsProvider.Path);
        }

        [MenuItem("Window/TuneKit LiveData/Documentation", false, 2013)]
        private static void OpenManual()
        {
            string wanted = LiveDataEdition.IsPro ? "LiveData_Docs.pdf" : "LiveData_Lite_Docs.pdf";
            foreach (string guid in AssetDatabase.FindAssets("LiveData", new[] { PackageRoot + "/Documentation" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(wanted, StringComparison.OrdinalIgnoreCase))
                {
                    EditorUtility.OpenWithDefaultApp(path);
                    return;
                }
            }
            EditorUtility.DisplayDialog("Manual not found", "The manual is in the package's Documentation folder.", "OK");
        }

        [InitializeOnLoadMethod]
        private static void OpenOnFirstImport()
        {
            if (EditorPrefs.GetBool(SeenKey, false) || Application.isBatchMode) return;
            // Deferred: opening a window from InitializeOnLoad races the editor's own startup.
            EditorApplication.delayCall += () =>
            {
                if (EditorPrefs.GetBool(SeenKey, false) || !Directory.Exists(PackageRoot)) return;
                EditorPrefs.SetBool(SeenKey, true);
                Open();
            };
        }

        /// <summary>
        /// Adds a dedicated, persistent overlay object to the open scene - the whole setup in one click.
        /// </summary>
        [MenuItem("GameObject/TuneKit LiveData Overlay", false, 10)]
        public static void AddOverlayToScene()
        {
            var existing = UnityEngine.Object.FindFirstObjectByType<LiveDataEditor>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Selection.activeObject = existing.gameObject;
                EditorGUIUtility.PingObject(existing.gameObject);
                Debug.Log("[LiveData] This scene already has an overlay, on '" + existing.gameObject.name + "'.");
                return;
            }

            var go = new GameObject("TuneKit LiveData");
            var overlay = go.AddComponent<LiveDataEditor>();

            // A dedicated root object, so it can safely outlive scene loads and cover the whole game.
            var serialized = new SerializedObject(overlay);
            var persist = serialized.FindProperty("persistAcrossScenes");
            if (persist != null) persist.boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(go, "Add TuneKit LiveData Overlay");
            Selection.activeObject = go;
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
            Debug.Log("[LiveData] Overlay added. Enter Play Mode and press F12 to open it.");
        }

        // -------------------------------------------------------------------------------------

        private void OnEnable()
        {
            _icons = new LiveDataIconSet();
            EditorApplication.hierarchyChanged += RefreshIfHome;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= RefreshIfHome;
            if (_icons != null) _icons.Dispose();
        }

        private void OnFocus()
        {
            if (_content != null && (_page == Page.Home || _page == Page.Demo)) ShowPage(_page);
        }

        private void RefreshIfHome()
        {
            if (_content != null && _page == Page.Home) ShowPage(Page.Home);
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.flexDirection = FlexDirection.Row;
            root.style.backgroundColor = T.Bg1;

            // --- navigation ---
            var nav = new VisualElement();
            nav.style.width = 196;
            nav.style.backgroundColor = T.Bg0;
            nav.style.paddingTop = 16;
            nav.style.paddingLeft = 12;
            nav.style.paddingRight = 12;
            nav.style.borderRightWidth = 1;
            nav.style.borderRightColor = T.Line;
            root.Add(nav);

            var brand = Row();
            brand.style.marginBottom = 4;
            brand.Add(IconImage("logo", T.Accent, 22));
            var name = Label("TuneKit LiveData", 14, T.Text, true);
            name.style.marginLeft = 8;
            brand.Add(name);
            nav.Add(brand);

            var edition = Pill(LiveDataEdition.IsPro ? "PRO" : "LITE", LiveDataEdition.IsPro);
            edition.style.alignSelf = Align.FlexStart;
            edition.style.marginLeft = 30;
            edition.style.marginBottom = 18;
            nav.Add(edition);

            AddNav(nav, Page.Home, "Home", "logo");
            AddNav(nav, Page.Demo, "Demo game", "play");
            AddNav(nav, Page.Settings, "Settings", "gear");
            AddNav(nav, Page.Learn, "Tips & manual", "book");
            AddNav(nav, Page.WhatsNew, "What's new", "sparkle");
            AddNav(nav, Page.Pro, LiveDataEdition.IsPro ? "Pro features" : "Lite and Pro", "crown");

            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            nav.Add(spacer);
            var version = Label("Version " + LiveDataEdition.Version, 10, T.Text3);
            version.style.marginBottom = 12;
            nav.Add(version);

            // --- content ---
            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            root.Add(scroll);
            _content = new VisualElement();
            _content.style.paddingLeft = 28;
            _content.style.paddingRight = 28;
            _content.style.paddingTop = 24;
            _content.style.paddingBottom = 24;
            _content.style.maxWidth = 820;
            scroll.Add(_content);

            ShowPage(_page);
        }

        private void AddNav(VisualElement nav, Page page, string text, string icon)
        {
            var b = new Button(() => ShowPage(page));
            b.userData = page;
            b.style.flexDirection = FlexDirection.Row;
            b.style.alignItems = Align.Center;
            b.style.height = 32;
            b.style.marginBottom = 2;
            b.style.paddingLeft = 8;
            b.style.backgroundColor = Color.clear;
            b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = 0;
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            b.Add(IconImage(icon, T.Text2, 14));
            var l = Label(text, 12, T.Text);
            l.style.marginLeft = 10;
            b.Add(l);
            _navButtons.Add(b);
            nav.Add(b);
        }

        private void ShowPage(Page page)
        {
            _page = page;
            if (_content == null) return;
            foreach (var b in _navButtons)
            {
                bool on = (Page)b.userData == page;
                b.style.backgroundColor = on ? T.AccentSoft : Color.clear;
            }
            _content.Clear();
            switch (page)
            {
                case Page.Home: BuildHome(); break;
                case Page.Demo: BuildDemo(); break;
                case Page.Settings: BuildSettings(); break;
                case Page.Learn: BuildLearn(); break;
                case Page.WhatsNew: BuildWhatsNew(); break;
                case Page.Pro: BuildPro(); break;
            }
        }

        // -------------------------------------------------------------------------------------
        // Pages
        // -------------------------------------------------------------------------------------

        private void BuildHome()
        {
            _content.Add(Label("Tune your game while it runs", 22, T.Text, true));
            var sub = Label("Every ScriptableObject in your project, found automatically, editable live in one overlay. " +
                            "No setup in your code, nothing to register.", 13, T.Text2);
            sub.style.marginTop = 6;
            sub.style.marginBottom = 22;
            sub.style.whiteSpace = WhiteSpace.Normal;
            _content.Add(sub);

            _content.Add(Section("GET STARTED"));
            bool overlay = UnityEngine.Object.FindFirstObjectByType<LiveDataEditor>(FindObjectsInactive.Include) != null;
            bool demo = AssetDatabase.IsValidFolder(DemoFolder);
            bool opened = EditorPrefs.GetBool("TuneKitLiveData.Hub.OpenedOverlay", false);
            bool saved = EditorPrefs.GetBool("TuneKitLiveData.Hub.SavedChange", false);

            _content.Add(Step(1, "Add the overlay to your first scene",
                "One object, kept alive across scene loads, so it covers your whole game.",
                overlay, overlay ? null : "Add to open scene", () => { AddOverlayToScene(); ShowPage(Page.Home); }));
            _content.Add(Step(2, "Try it on the demo game (optional)",
                "A small tower defense where every number is a ScriptableObject.",
                demo, demo ? "Open demo" : "Install demo", () => { if (demo) OpenDemoScene(); else ShowPage(Page.Demo); }));
            _content.Add(Step(3, "Press Play, then F12",
                "The overlay opens over your game. On a phone or tablet, tap with three fingers.",
                opened, null, null));
            _content.Add(Step(4, "Change a value, then Save",
                "Anything you do not save is put back when Play Mode ends.",
                saved, null, null));

            if (demo) BuildChallenge();

            _content.Add(Section("SHORTCUTS"));
            var cards = Row();
            cards.style.flexWrap = Wrap.Wrap;
            cards.Add(Card("table", "Balance Board", "Every asset of a type as a table.", () => LiveDataBoardWindow.Open()));
            cards.Add(Card("record", "Playtest Sessions", "Open what a tester recorded.", () => LiveDataSessionWindow.Open()));
            cards.Add(Card("gear", "Project settings", "Toggle key, what is listed, builds.", () => OpenProjectSettings()));
            cards.Add(Card("book", "Manual", "Every control, with pictures.", OpenManual));
            cards.Add(Card("info", "Support", SupportEmail, () => Application.OpenURL("mailto:" + SupportEmail)));
            _content.Add(cards);
        }

        // The demo ships with one broken enemy: Swift Disk's move speed is 75 where 7.5 was meant.
        private const string ChallengeAsset = DemoFolder + "/Scripts/SO Assets/Enemies/SwiftDiskStats.asset";
        private const string ChallengeSheet = DemoFolder + "/Balance/Enemy balance - designer pass.csv";

        private void BuildChallenge()
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(ChallengeAsset) as ScriptableObject;
            if (asset == null) return;
            var speed = new SerializedObject(asset).FindProperty("moveSpeed");
            bool fixedIt = speed != null && speed.floatValue < 20f;

            _content.Add(Section("CHALLENGE"));
            _content.Add(Step(0, "One enemy in the demo is broken",
                fixedIt
                    ? "Found and fixed. The Swift Disk was ten times too fast - a slipped decimal point. Next, bring in the designer's " +
                      "sheet from Demo/Balance (Pro: Sheets > Import a CSV file) and review what it changes before it is written."
                    : "Wave 2 falls apart and nobody knows why. Open the Balance Board for EnemyStatsSO and sort a column or two - " +
                      "or, with Pro, press Outliers and it is marked for you. Fix the number, and this ticks itself off.",
                fixedIt, fixedIt ? null : "Open the Board", () => LiveDataBoardWindow.Open(asset.GetType())));
        }

        private void BuildDemo()
        {
            _content.Add(Label("Demo game", 22, T.Text, true));
            Pipeline pipeline = DetectPipeline();
            string variant = FindVariantFor(pipeline);
            bool installed = AssetDatabase.IsValidFolder(DemoFolder);

            var detected = Label("Your project uses the " + DisplayName(pipeline) + ".", 12, T.Text2);
            detected.style.marginTop = 6;
            detected.style.marginBottom = 18;
            _content.Add(detected);

            if (installed)
            {
                if (variant == null && pipeline != Pipeline.Unknown)
                {
                    _content.Add(Note("The demo is installed, but it was made for a different render pipeline. Its materials " +
                                      "will render magenta. The tool itself is not affected.", T.Changed));
                    _content.Add(ActionButton("Remove demo", false, RemoveDemo));
                }
                else
                {
                    _content.Add(Note("The demo is installed. Open the scene, press Play, then F12.", T.Accent));
                    _content.Add(ActionButton("Open demo scene", true, OpenDemoScene));
                }
                return;
            }

            if (variant != null)
            {
                _content.Add(Note("A small tower defense game, fully data-driven: turret stats, enemies, waves and economy are " +
                                  "all ScriptableObjects you can retune while it plays.", T.Accent));
                _content.Add(ActionButton("Install demo", true, () => InstallDemo(variant)));
                return;
            }

            _content.Add(Note("The tool works fully on your pipeline. The demo game is made for URP, so nothing was imported " +
                              "- you will not get magenta materials from it.", T.Text2));
            _content.Add(ActionButton("Watch the demo video", true, () => Application.OpenURL(DemoVideoUrl)));
        }

        private void BuildSettings()
        {
            _content.Add(Label("Settings", 22, T.Text, true));
            var sub = Label("These live in Project Settings > TuneKit LiveData and are shared by everyone on the project.", 12, T.Text2);
            sub.style.marginTop = 6;
            sub.style.marginBottom = 14;
            sub.style.whiteSpace = WhiteSpace.Normal;
            _content.Add(sub);

            _content.Add(new IMGUIContainer(() =>
            {
                if (_settings == null || _settings.targetObject == null) _settings = new SerializedObject(LiveDataSettings.GetOrCreate());
                EditorGUIUtility.labelWidth = 250;
                LiveDataSettingsProvider.DrawSettings(_settings);
            }));
        }

        private void BuildLearn()
        {
            _content.Add(Label("Tips", 22, T.Text, true));
            var gap = new VisualElement(); gap.style.height = 12; _content.Add(gap);

            Tip("Type maths into numbers", "+10%, -5%, *1.5, /2 or =100/3 change the value you have. Press Enter to apply.");
            Tip("Drag a number's label", "Hold Shift for big steps, Alt for fine ones.");
            Tip("Search finds fields too", "Type “damage” to find every asset with a damage value.");
            Tip("Star what you tune often", "Favourites and recently opened assets stay at the top of the list.");
            Tip("Undo anything", "The History tab lists every change, and each one can be undone on its own.");
            Tip("Compare two assets", "See two enemies side by side and copy a value across in one click.");
            Tip("Filter the Balance Board", "Type a name, or conditions such as damage > 20; level < 5. Click a header to sort.");
            Tip("Shift + F12", "Opens the overlay straight on the Balance Board.");
            Tip("Watch a value", "Right-click a field or a cell and choose Watch. It stays on screen while the overlay is closed.");
            Tip("Right-click a field", "Copy, paste, revert just that field, or copy its path.");

            _content.Add(Section("IN YOUR CODE"));
            _content.Add(Code(
                "using LiveData.Core;\n\n" +
                "public class EnemyStats : ScriptableObject\n{\n" +
                "    [LiveDataCategory(\"Combat\"), LiveDataUnit(\"hp\")]\n" +
                "    public float health = 100;\n\n" +
                "    [LiveDataStep(0.25f), LiveDataUnit(\"s\")]\n" +
                "    public float attackCooldown = 1.5f;\n\n" +
                "    [LiveDataReadOnly]\n" +
                "    public int version = 3;\n\n" +
                "    [LiveDataButton(\"Spawn N\")]\n" +
                "    void Spawn(int count) { /* shows a number box next to the button */ }\n}\n\n" +
                "LiveDataEditor.Show();   // open the overlay from your own button"));

            var gap2 = new VisualElement(); gap2.style.height = 10; _content.Add(gap2);
            _content.Add(ActionButton("Open the manual", true, OpenManual));
        }

        private void BuildWhatsNew()
        {
            _content.Add(Label("What's new in 2.0", 22, T.Text, true));
            var gap = new VisualElement(); gap.style.height = 12; _content.Add(gap);
            string[] items =
            {
                "Balance Board: every asset of a type as one table - sort, filter (damage > 20), edit cells, in the game or in an editor window",
                "Watch: pin any value and see it live, also on screen while the overlay is closed",
                "Playtest Sessions viewer: open what a tester recorded - changes, notes and screenshots",
                "Pro: Bulk Edit, Formula Columns, Outlier Check and Sheets Sync (CSV or a Google Sheet, reviewed before it is written)",
                "Pro: Playtest Sessions and Review & Merge - testers record, you merge field by field, three ways, conflicts marked",
                "Pro: Remote Link - tune a development build on a phone, console or second computer from the editor",
                "Pro: Profiles (named balance variants, applied live or at startup for A/B tests) and Watch Graphs with [LiveDataWatch]",
                "Pro: build safety - a PIN for tester builds, Tester Layout, and a define that switches everything off",
                "A redesigned overlay: search across assets and fields, favourites, recent, dock left or right, touch mode",
                "Changed fields are marked, and each can be reverted on its own",
                "History of every change, each one undoable on its own",
                "Number expressions: +10%, *1.5, /2, =100/3",
                "Compare two assets side by side and take values across",
                "Action buttons with parameters",
                "Categories, steps, units and read-only fields through attributes",
                "Quaternion, Rect, Bounds, LayerMask, AnimationCurve and [SerializeReference] fields",
                "One-click setup, this Hub, and a Project Settings page",
                "Much faster with thousands of assets, and safe on computers that write decimals with a comma"
            };
            foreach (var s in items) _content.Add(Bullet(s));
        }

        private void BuildPro()
        {
            bool pro = LiveDataEdition.IsPro;
            _content.Add(Label(pro ? "Everything in Pro is active" : "Lite and Pro", 22, T.Text, true));
            var sub = Label(pro
                ? "Thank you for supporting the tool. Here is what Pro adds to this project."
                : "Lite is the complete tool for tuning in the editor - it is not a trial. Pro is for tuning at scale: many " +
                  "assets at once, spreadsheets, builds, testers and teams.", 12, T.Text2);
            sub.style.marginTop = 6;
            sub.style.marginBottom = 18;
            sub.style.whiteSpace = WhiteSpace.Normal;
            _content.Add(sub);

            _content.Add(ProCard("Let testers tune your build",
                "The overlay runs inside standalone builds (Development Builds by default). Testers find the numbers that feel right " +
                "and press Save; you import the file into your project in one click - every reference to prefabs and other " +
                "assets matched up, and the import undoable from History."));
            _content.Add(ProCard("Balance a whole column at once",
                "Bulk Edit changes every selected cell in one step (+10%, *1.5, =20, or an even spread). Formula Columns show the " +
                "numbers that decide balance - DPS, time-to-kill, cost per damage - live for every row. Outlier Check marks the " +
                "value that is out of line before your players find it."));
            _content.Add(ProCard("Balance in a spreadsheet, bring it back safely",
                "Sheets Sync exports the Board to CSV and reads it back - from a file or a published Google Sheet - showing every " +
                "change field by field for you to review before anything is written."));
            _content.Add(ProCard("Playtests that come back as one file",
                "Testers record a session in the build: every value they change and every note they write, each with a " +
                "screenshot. You open it here and merge it field by field - the build's value, yours and theirs side by side, " +
                "conflicts marked, several sessions at once, one Undo, and a summary for your commit message."));
            _content.Add(ProCard("Tune the build on the device, from the editor",
                "Remote Link connects to a development build on a phone, a console or another computer: browse its assets, " +
                "change values, run actions, watch values and pull the tester's session, without touching the device."));
            _content.Add(ProCard("Variants, graphs and a safe build",
                "Profiles save named balance variants you switch live or apply at startup for an A/B test. Watch Graphs draw " +
                "values over time, including [LiveDataWatch] on your own code. A PIN and a Tester Layout keep tester builds tidy."));
            _content.Add(ProCard("Every asset reachable, even unloaded ones",
                "A build only holds what your scenes reference. Pro adds the rest at build time, so balance data nothing has " +
                "loaded yet is still there to tune."));
            _content.Add(ProCard("React to changes in code",
                "Events for every edit, save and load, so your game can respond without polling."));

            _content.Add(Section("COMPARED"));
            var table = new VisualElement();
            table.style.borderTopWidth = 1;
            table.style.borderTopColor = T.Line;
            string[] both =
            {
                "Live overlay, every field type, nested data, lists",
                "Balance Board: a type as a table - sort, filter, edit",
                "Search, favourites, compare, history with undo",
                "Watch values live, on screen",
                "Open and read playtest sessions",
                "Number expressions, per-field revert, attributes",
                "Action buttons with parameters",
                "Save to asset, restore on exit",
                "Complete demo game"
            };
            string[] proOnly =
            {
                "Bulk Edit: many cells in one step",
                "Formula Columns",
                "Outlier Check",
                "Sheets Sync: CSV and Google Sheets, reviewed",
                "Playtest Sessions: record in builds",
                "Review & Merge sessions, three-way",
                "Remote Link to a build on a device",
                "Profiles and Watch Graphs",
                "PIN and Tester Layout for builds",
                "Overlay inside standalone builds",
                "Build catalog for unloaded assets",
                "Save / load JSON in builds",
                "Import a tester's changes into your assets",
                "Event API"
            };
            var head = Row();
            head.Add(Cell("", true, 1)); head.Add(Cell("LITE", true, 0)); head.Add(Cell("PRO", true, 0));
            table.Add(head);
            foreach (string f in both) table.Add(CompareRow(f, true));
            foreach (string f in proOnly) table.Add(CompareRow(f, false));
            _content.Add(table);

            if (!pro)
            {
                var gap = new VisualElement(); gap.style.height = 16; _content.Add(gap);
                // Opens only on click (store rules: no redirects without the user's action).
                _content.Add(ActionButton("See Pro in the store", true, () => Application.OpenURL(LiveDataEditor.ProStoreUrl), T.Pro));
            }
        }

        // -------------------------------------------------------------------------------------
        // Demo install (unchanged from 1.x: pipeline detection, variants found by file name)
        // -------------------------------------------------------------------------------------

        private enum Pipeline { BuiltIn, URP, HDRP, Unknown }

        private static Pipeline DetectPipeline()
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return Pipeline.BuiltIn;
            string n = rp.GetType().Name;
            if (n.Contains("Universal")) return Pipeline.URP;
            if (n.Contains("HDRenderPipeline")) return Pipeline.HDRP;
            return Pipeline.Unknown;
        }

        private static string FindVariantFor(Pipeline p)
        {
            string suffix = p == Pipeline.URP ? "URP" : p == Pipeline.HDRP ? "HDRP" : p == Pipeline.BuiltIn ? "BuiltIn" : null;
            if (suffix == null || !Directory.Exists(PackageRoot)) return null;
            string expected = "TuneKit_Demo_" + suffix + ".unitypackage";
            foreach (string f in Directory.GetFiles(PackageRoot, "*.unitypackage", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(f).Equals(expected, StringComparison.OrdinalIgnoreCase)) return f.Replace('\\', '/');
            }
            return null;
        }

        private static string DisplayName(Pipeline p)
        {
            if (p == Pipeline.URP) return "Universal Render Pipeline";
            if (p == Pipeline.HDRP) return "High Definition Render Pipeline";
            if (p == Pipeline.BuiltIn) return "Built-in Render Pipeline";
            return "an unrecognised render pipeline";
        }

        private void InstallDemo(string variant)
        {
            AssetDatabase.importPackageCompleted -= OnDemoImported;
            AssetDatabase.importPackageCompleted += OnDemoImported;
            AssetDatabase.ImportPackage(variant, true); // interactive: the user sees what lands in the project
        }

        private void OnDemoImported(string packageName)
        {
            AssetDatabase.importPackageCompleted -= OnDemoImported;
            ShowPage(Page.Demo);
        }

        private static void OpenDemoScene()
        {
            if (!File.Exists(DemoScene)) return;
            if (UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(DemoScene);
            }
        }

        private void RemoveDemo()
        {
            if (!EditorUtility.DisplayDialog("Remove demo", "Delete the demo folder? The tool itself is not affected.", "Remove", "Cancel")) return;
            AssetDatabase.DeleteAsset(DemoFolder);
            ShowPage(Page.Demo);
        }

        // -------------------------------------------------------------------------------------
        // Small UI kit
        // -------------------------------------------------------------------------------------

        private static VisualElement Row()
        {
            var v = new VisualElement();
            v.style.flexDirection = FlexDirection.Row;
            v.style.alignItems = Align.Center;
            return v;
        }

        private static Label Label(string text, int size, Color color, bool bold = false)
        {
            var l = new Label(text);
            l.style.fontSize = size;
            l.style.color = color;
            if (bold) l.style.unityFontStyleAndWeight = FontStyle.Bold;
            return l;
        }

        private VisualElement IconImage(string icon, Color tint, int size)
        {
            var img = new Image { image = _icons.Get(icon), tintColor = tint };
            img.style.width = size;
            img.style.height = size;
            img.style.flexShrink = 0;
            return img;
        }

        private static Label Pill(string text, bool pro)
        {
            var l = Label(text, 9, pro ? T.ProText : T.Accent, true);
            l.style.backgroundColor = pro ? T.Pro : T.AccentSoft;
            l.style.paddingLeft = 6; l.style.paddingRight = 6; l.style.paddingTop = 1; l.style.paddingBottom = 1;
            l.style.borderTopLeftRadius = l.style.borderTopRightRadius = l.style.borderBottomLeftRadius = l.style.borderBottomRightRadius = 3;
            return l;
        }

        private static Label Section(string text)
        {
            var l = Label(text, 10, T.Text3, true);
            l.style.marginTop = 22;
            l.style.marginBottom = 8;
            return l;
        }

        private VisualElement Step(int number, string title, string body, bool done, string action, Action onAction)
        {
            var row = Row();
            row.style.backgroundColor = T.Bg2;
            row.style.marginBottom = 6;
            row.style.paddingLeft = 12; row.style.paddingRight = 12; row.style.paddingTop = 10; row.style.paddingBottom = 10;
            Round(row, 4);

            var badge = new VisualElement();
            badge.style.width = 24; badge.style.height = 24;
            badge.style.alignItems = Align.Center;
            badge.style.justifyContent = Justify.Center;
            badge.style.backgroundColor = done ? T.Accent : T.Bg3;
            badge.style.flexShrink = 0;
            Round(badge, 12);
            if (done) badge.Add(IconImage("check", T.ProText, 14));
            else if (number <= 0) badge.Add(IconImage("warning", T.Changed, 14));   // not a numbered step: a challenge
            else badge.Add(Label(number.ToString(), 12, T.Text2, true));
            row.Add(badge);

            var text = new VisualElement();
            text.style.marginLeft = 12;
            text.style.flexGrow = 1;
            text.style.flexShrink = 1;
            var t = Label(title, 13, done ? T.Text2 : T.Text, true);
            var b = Label(body, 11, T.Text3);
            b.style.whiteSpace = WhiteSpace.Normal;
            text.Add(t);
            text.Add(b);
            row.Add(text);

            if (action != null && onAction != null) row.Add(ActionButton(action, !done, onAction));
            return row;
        }

        private VisualElement Card(string icon, string title, string body, Action onClick)
        {
            var card = new Button(onClick);
            card.style.width = 220;
            card.style.marginRight = 10;
            card.style.marginBottom = 10;
            card.style.paddingLeft = 12; card.style.paddingTop = 12; card.style.paddingBottom = 12;
            card.style.backgroundColor = T.Bg2;
            card.style.borderTopWidth = card.style.borderBottomWidth = card.style.borderLeftWidth = card.style.borderRightWidth = 1;
            card.style.borderTopColor = card.style.borderBottomColor = card.style.borderLeftColor = card.style.borderRightColor = T.Line;
            card.style.alignItems = Align.FlexStart;
            Round(card, 4);
            card.Add(IconImage(icon, T.Accent, 18));
            var t = Label(title, 13, T.Text, true);
            t.style.marginTop = 8;
            card.Add(t);
            var b = Label(body, 11, T.Text3);
            b.style.whiteSpace = WhiteSpace.Normal;
            card.Add(b);
            return card;
        }

        private VisualElement ProCard(string title, string body)
        {
            var card = new VisualElement();
            card.style.backgroundColor = T.Bg2;
            card.style.marginBottom = 8;
            card.style.paddingLeft = 14; card.style.paddingRight = 14; card.style.paddingTop = 12; card.style.paddingBottom = 12;
            card.style.borderLeftWidth = 3;
            card.style.borderLeftColor = T.Pro;
            Round(card, 4);
            var head = Row();
            head.Add(IconImage("crown", T.Pro, 14));
            var t = Label(title, 13, T.Text, true);
            t.style.marginLeft = 8;
            head.Add(t);
            card.Add(head);
            var b = Label(body, 12, T.Text2);
            b.style.whiteSpace = WhiteSpace.Normal;
            b.style.marginTop = 6;
            card.Add(b);
            return card;
        }

        private static Button ActionButton(string text, bool primary, Action onClick, Color? color = null)
        {
            var b = new Button(onClick) { text = text };
            Color bg = color ?? (primary ? T.Accent : T.Bg3);
            b.style.backgroundColor = bg;
            b.style.color = primary || color != null ? T.ProText : T.Text;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.height = 28;
            b.style.paddingLeft = 14; b.style.paddingRight = 14;
            b.style.alignSelf = Align.FlexStart;
            b.style.flexShrink = 0;
            b.style.borderTopWidth = b.style.borderBottomWidth = b.style.borderLeftWidth = b.style.borderRightWidth = 0;
            Round(b, 4);
            return b;
        }

        private static VisualElement Note(string text, Color accent)
        {
            var v = new VisualElement();
            v.style.backgroundColor = T.Bg2;
            v.style.borderLeftWidth = 3;
            v.style.borderLeftColor = accent;
            v.style.paddingLeft = 12; v.style.paddingRight = 12; v.style.paddingTop = 10; v.style.paddingBottom = 10;
            v.style.marginBottom = 12;
            var l = Label(text, 12, T.Text2);
            l.style.whiteSpace = WhiteSpace.Normal;
            v.Add(l);
            return v;
        }

        private void Tip(string title, string body)
        {
            var row = Row();
            row.style.alignItems = Align.FlexStart;
            row.style.marginBottom = 10;
            var dot = IconImage("sparkle", T.Accent, 12);
            dot.style.marginTop = 3;
            row.Add(dot);
            var text = new VisualElement();
            text.style.marginLeft = 10;
            text.style.flexShrink = 1;
            text.Add(Label(title, 13, T.Text, true));
            var b = Label(body, 12, T.Text2);
            b.style.whiteSpace = WhiteSpace.Normal;
            text.Add(b);
            row.Add(text);
            _content.Add(row);
        }

        private VisualElement Bullet(string text)
        {
            var row = Row();
            row.style.alignItems = Align.FlexStart;
            row.style.marginBottom = 8;
            var dot = IconImage("check", T.Accent, 12);
            dot.style.marginTop = 3;
            row.Add(dot);
            var l = Label(text, 12, T.Text);
            l.style.marginLeft = 10;
            l.style.whiteSpace = WhiteSpace.Normal;
            l.style.flexShrink = 1;
            row.Add(l);
            return row;
        }

        private static VisualElement Code(string text)
        {
            var box = new VisualElement();
            box.style.backgroundColor = T.Bg0;
            box.style.paddingLeft = 14; box.style.paddingRight = 14; box.style.paddingTop = 12; box.style.paddingBottom = 12;
            Round(box, 4);
            var l = new TextField { value = text, multiline = true, isReadOnly = true };
            l.style.fontSize = 11;
            box.Add(l);
            return box;
        }

        private static Label Cell(string text, bool header, int grow)
        {
            var l = Label(text, header ? 10 : 12, header ? T.Text3 : T.Text, header);
            l.style.flexGrow = grow;
            l.style.flexShrink = grow;
            l.style.width = grow == 0 ? 60 : StyleKeyword.Auto;
            l.style.unityTextAlign = grow == 0 ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            l.style.paddingTop = 6; l.style.paddingBottom = 6; l.style.paddingLeft = grow == 0 ? 0 : 4;
            l.style.whiteSpace = WhiteSpace.Normal;
            return l;
        }

        private VisualElement CompareRow(string feature, bool inLite)
        {
            var r = Row();
            r.style.borderBottomWidth = 1;
            r.style.borderBottomColor = T.Line;
            r.Add(Cell(feature, false, 1));
            r.Add(CheckCell(inLite, T.Accent));
            r.Add(CheckCell(true, T.Pro));
            return r;
        }

        private VisualElement CheckCell(bool on, Color tint)
        {
            var c = new VisualElement();
            c.style.width = 60;
            c.style.flexShrink = 0;
            c.style.alignItems = Align.Center;
            if (on) c.Add(IconImage("check", tint, 14));
            return c;
        }

        private static void Round(VisualElement v, float r)
        {
            v.style.borderTopLeftRadius = v.style.borderTopRightRadius = v.style.borderBottomLeftRadius = v.style.borderBottomRightRadius = r;
        }
    }
}
#endif
