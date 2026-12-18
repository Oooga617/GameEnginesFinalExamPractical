TuneKit: LiveData
by Pale Fern Studio
=========================================================================

A live tuning overlay and balance table for ScriptableObject data.

Add the overlay in one click, press F12 at play time, and every
ScriptableObject in your project is discovered by reflection and rendered
with inspector-fidelity controls. No registration step, no attributes, no
per-field setup. The Balance Board shows every asset of a type as one
table, in the game or in an editor window.


-------------------------------------------------------------------------
RENDER PIPELINE SUPPORT  -  please read before importing
-------------------------------------------------------------------------

The TOOL is render-pipeline agnostic. It draws with IMGUI and has no
rendering dependencies whatsoever, so it works identically under Built-in,
URP and HDRP.

The DEMO GAME uses the Universal Render Pipeline. It ships as a separate
package inside this one and is never imported automatically. After import,
the Hub (Window > TuneKit LiveData > Hub) detects your render pipeline and
offers the demo only if it will render correctly there, so a Built-in or
HDRP project never receives magenta materials from it.


-------------------------------------------------------------------------
USER MANUAL
-------------------------------------------------------------------------

A complete illustrated manual is in the Documentation folder of this
package. It covers every control in the overlay, saving and reverting,
action buttons, the demo game and troubleshooting.


-------------------------------------------------------------------------
QUICK START
-------------------------------------------------------------------------

1. Open the first scene your game loads.
2. Choose GameObject > TuneKit LiveData Overlay (or use the Hub's first
   step). The overlay it adds stays available in every scene loaded
   afterwards.
3. Enter play mode and press F12 (or tap with three fingers on a touch
   screen).

You can also add the "LiveDataEditor" component to any GameObject yourself,
or open the overlay from code with LiveDataEditor.Show() / Hide() / Toggle().

Settings - toggle key, what is listed, look, builds - are in
Project Settings > TuneKit LiveData. Both the legacy Input
Manager and the Input System package are supported automatically - you do
not need to configure anything, and the Input System package is not
required.


-------------------------------------------------------------------------
BALANCE BOARD
-------------------------------------------------------------------------

Every asset of one type as a table: sort by any column, filter by name or
with conditions such as

    damage > 20; level < 5

and edit cells in place (+10% and *1.5 work there too). Open it from the
overlay's Board tab, from the table icon beside a type in the list, or from

    Window > TuneKit LiveData > Balance Board

which also works outside Play Mode, with ordinary Undo and Save.

Pro adds Bulk Edit (change many cells in one step), Formula Columns (for
example DPS = damage / cooldown), Outlier Check, and Sheets Sync: export to
CSV, edit in a spreadsheet or a published Google Sheet, and review every
change field by field before it is written.


-------------------------------------------------------------------------
WATCH, AND PLAYTEST SESSIONS
-------------------------------------------------------------------------

Right-click any field or Board cell and choose Watch this value: it is
shown live in the Watch view, and pinned values stay on screen while the
overlay is closed.

A playtest session is one .ldsession file a tester records: what they
changed, a timeline, and notes with screenshots. Open one in

    Window > TuneKit LiveData > Playtest Sessions

The demo has one in Demo/Balance. Recording sessions, merging them into
your project (three-way, conflicts marked), Remote Link to a build on a
device, Profiles and Watch Graphs are Pro.


-------------------------------------------------------------------------
EDITING DATA IN A STANDALONE BUILD  (Pro only)
-------------------------------------------------------------------------

By default the overlay only opens in Development Builds, so a release build
never ships an open data editor by accident. Untick "Only in Development
Builds" in Project Settings > TuneKit LiveData to allow it in release builds.

In a player, only ScriptableObjects already loaded in memory can be found.
An asset that no scene or prefab references is not present in the build at
all, so it cannot be listed.

To make every ScriptableObject available in a build, tick:

    Project Settings > TuneKit LiveData > Include every asset in builds

This generates a catalog immediately before each Development Build and
removes it immediately afterwards, leaving your project untouched. Because
the catalog holds direct references, every listed asset is forced into the
build - this is what makes them editable, and it will increase build size in
proportion to how many ScriptableObjects your project contains. Assets
delivered through Addressables are left out; they appear once loaded.

It is off by default.

Saved JSON is written to:
    <persistentDataPath>/LiveData Exported JSONs/

References to other assets are stored by name and type as well, so a file
saved in a tester's build can be applied in your editor with every
reference intact.


-------------------------------------------------------------------------
LITE AND PRO
-------------------------------------------------------------------------

Lite (free)  -  everything one person needs to tune a game while it runs
                in the editor: the full overlay and every field type,
                search, favourites, compare, history with undo, number
                expressions, action buttons, the Balance Board, Watch, a
                viewer for playtest sessions, saving back to the .asset
                file, and the complete demo game.

Pro          -  everything in Lite, plus tuning at scale: Bulk Edit,
                Formula Columns, Outlier Check and Sheets Sync on the Board,
                the overlay inside standalone builds with the build catalog,
                Playtest Sessions with Review & Merge, Remote Link, Profiles,
                Watch Graphs, a PIN and Tester Layout for builds, JSON export
                and import, and the event API.

Every feature Lite has works exactly as it does in Pro. The demo is included
in both, because the fastest way to understand what this does is to play
it.


-------------------------------------------------------------------------
THIRD-PARTY COMPONENTS
-------------------------------------------------------------------------

The tool itself has no third-party dependencies of any kind.

The demo game uses one third-party asset:

  - Orbitron font family, Matt McInerney, SIL Open Font License 1.1

Full attribution and license terms are in "Third-Party Notices.txt" at the
root of this package, with a local license file stored beside the font.
Everything else in the demo, including its nebula sky, was created by
Pale Fern Studio.


-------------------------------------------------------------------------
SUPPORT
-------------------------------------------------------------------------

paleferndev@gmail.com

Please include your editor version, render pipeline, and whether the issue
occurs in the editor or in a standalone build.
