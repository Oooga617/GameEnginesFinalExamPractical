// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using LiveData.Core.Persistence;
using LiveData.Core.Reflection;
using UnityEngine;

namespace LiveData.Core.Model
{
    /// <summary>
    /// Knows, for every asset touched in this session, what it looked like before: whether it is
    /// unsaved, which fields changed, what each field used to be, and how to put it back.
    /// </summary>
    /// <remarks>
    /// Two baselines are kept per asset. The JSON snapshot is authoritative for "is this asset
    /// unsaved" and for restoring the whole asset, because it covers every serialized field,
    /// including types the overlay cannot draw. The flattened <c>path → value</c> map is what makes
    /// per-field detail possible: change markers, per-field revert, history and comparisons.
    ///
    /// Assets are not cloned to hold the baseline: instantiating a ScriptableObject runs the user's
    /// own OnEnable, which can have side effects in their game.
    ///
    /// Comparisons serialise the asset, so <see cref="Refresh"/> is meant to run when something
    /// changed - an edit, an action, an undo - or on a slow timer, never per frame.
    /// </remarks>
    public sealed class ChangeTracker
    {
        private sealed class Entry
        {
            public string Snapshot;
            public Dictionary<string, string> Baseline = new Dictionary<string, string>();
            public readonly HashSet<string> Changed = new HashSet<string>();
            public readonly HashSet<string> ChangedPrefixes = new HashSet<string>();
            public string LastJson;
            public bool Dirty;
            // What the person changed through LiveData since the baseline - as opposed to what the game
            // changed on its own. Restore On Close puts back only these.
            public readonly HashSet<string> EditedPaths = new HashSet<string>();
            public bool EditedWhole;
        }

        private readonly Dictionary<ScriptableObject, Entry> _entries = new Dictionary<ScriptableObject, Entry>();
        private readonly Dictionary<string, string> _scratch = new Dictionary<string, string>();

        /// <summary>Raised after an asset's changed state was recomputed.</summary>
        public event Action<ScriptableObject> Changed;

        /// <summary>Starts tracking <paramref name="so"/> from its current state, unless already tracked.</summary>
        public void EnsureBaseline(ScriptableObject so)
        {
            if (so != null && !_entries.ContainsKey(so)) Rebase(so);
        }

        public bool IsTracked(ScriptableObject so)
        {
            return so != null && _entries.ContainsKey(so);
        }

        /// <summary>Makes the current state the new baseline: after a save, a load or an import.</summary>
        public void Rebase(ScriptableObject so)
        {
            if (so == null) return;
            Entry e;
            if (!_entries.TryGetValue(so, out e)) { e = new Entry(); _entries[so] = e; }

            e.Snapshot = PersistenceEngine.CreateSnapshot(so);
            e.LastJson = e.Snapshot;
            e.Baseline.Clear();
            ValueWalker.Flatten(so, e.Baseline);
            e.Changed.Clear();
            e.ChangedPrefixes.Clear();
            e.Dirty = false;
            e.EditedPaths.Clear();
            e.EditedWhole = false;
            if (Changed != null) Changed(so);
        }

        /// <summary>Recomputes whether <paramref name="so"/> differs from its baseline, and where.</summary>
        public void Refresh(ScriptableObject so)
        {
            Entry e;
            if (so == null || !_entries.TryGetValue(so, out e)) return;

            string json = PersistenceEngine.CreateSnapshot(so);
            if (json == e.LastJson) return; // nothing moved since the last look
            e.LastJson = json;
            e.Dirty = json != e.Snapshot;

            e.Changed.Clear();
            e.ChangedPrefixes.Clear();
            if (e.Dirty)
            {
                _scratch.Clear();
                ValueWalker.Flatten(so, _scratch);
                foreach (var kv in _scratch)
                {
                    string before;
                    if (!e.Baseline.TryGetValue(kv.Key, out before) || before != kv.Value) MarkChanged(e, kv.Key);
                }
                foreach (var kv in e.Baseline)
                {
                    if (!_scratch.ContainsKey(kv.Key)) MarkChanged(e, kv.Key);
                }
            }

            if (Changed != null) Changed(so);
        }

        public bool IsDirty(ScriptableObject so)
        {
            Entry e;
            return so != null && _entries.TryGetValue(so, out e) && e.Dirty;
        }

        /// <summary>True if the value at <paramref name="path"/> differs from the baseline.</summary>
        public bool IsChanged(ScriptableObject so, string path)
        {
            Entry e;
            return path != null && so != null && _entries.TryGetValue(so, out e) && e.Changed.Contains(path);
        }

        /// <summary>True if anything inside the collection or object at <paramref name="path"/> changed.</summary>
        public bool HasChangesUnder(ScriptableObject so, string path)
        {
            Entry e;
            return path != null && so != null && _entries.TryGetValue(so, out e) &&
                   (e.ChangedPrefixes.Contains(path) || e.Changed.Contains(path));
        }

        public int ChangedCount(ScriptableObject so)
        {
            Entry e;
            return so != null && _entries.TryGetValue(so, out e) ? e.Changed.Count : 0;
        }

        /// <summary>The value text at <paramref name="path"/> when tracking started (or at the last save).</summary>
        public bool TryGetBaseline(ScriptableObject so, string path, out string text)
        {
            text = null;
            Entry e;
            return so != null && path != null && _entries.TryGetValue(so, out e) && e.Baseline.TryGetValue(path, out text);
        }

        /// <summary>Puts one field back to its baseline value.</summary>
        public bool RevertField(ScriptableObject so, string path)
        {
            string text;
            object current;
            Type type;
            if (!TryGetBaseline(so, path, out text)) return false;
            if (!ValueWalker.TryGet(so, path, out current, out type)) return false;

            object value;
            if (!ValueCodec.TryParse(text, type, out value)) return false;
            if (!ReflectionEngine.TrySetByPath(so, path, ValueCodec.Copy(value))) return false;

            MarkAssetDirtyInEditor(so);
            Refresh(so);
            return true;
        }

        /// <summary>Restores the whole asset to its baseline.</summary>
        public void RevertAll(ScriptableObject so)
        {
            Entry e;
            if (so == null || !_entries.TryGetValue(so, out e)) return;
            PersistenceEngine.RestoreSnapshot(so, e.Snapshot);
            Refresh(so);
        }

        /// <summary>
        /// Puts back what was changed through LiveData, when play mode ends with Restore On Close on.
        /// An asset that was only looked at is left as the game left it and is not marked dirty: its
        /// baseline was taken mid-play, so restoring it wrote the game's runtime state into the asset
        /// on the next save. An asset with whole-asset changes (paste, actions, list edits, JSON) goes
        /// back to its baseline; otherwise only the fields that were edited do.
        /// </summary>
        public void RestoreAll(Action<ScriptableObject> onRestored)
        {
            foreach (var kv in _entries)
            {
                var so = kv.Key;
                var e = kv.Value;
                if (so == null || string.IsNullOrEmpty(e.Snapshot)) continue;
                if (!e.EditedWhole && e.EditedPaths.Count == 0) continue;
                if (e.EditedWhole)
                {
                    PersistenceEngine.RestoreSnapshot(so, e.Snapshot, false);
                }
                else
                {
                    foreach (string path in e.EditedPaths)
                    {
                        string text;
                        object current, value;
                        Type type;
                        if (!e.Baseline.TryGetValue(path, out text)) continue;
                        if (!ValueWalker.TryGet(so, path, out current, out type)) continue;
                        if (!ValueCodec.TryParse(text, type, out value)) continue;
                        ReflectionEngine.TrySetByPath(so, path, ValueCodec.Copy(value));
                    }
                }
                if (onRestored != null) onRestored(so);
            }
        }

        /// <summary>Every tracked asset that currently has unsaved changes.</summary>
        public void GetDirty(List<ScriptableObject> into)
        {
            into.Clear();
            foreach (var kv in _entries)
            {
                if (kv.Key != null && kv.Value.Dirty) into.Add(kv.Key);
            }
        }

        public int DirtyCount
        {
            get
            {
                int n = 0;
                foreach (var kv in _entries) if (kv.Key != null && kv.Value.Dirty) n++;
                return n;
            }
        }

        /// <summary>Every asset being tracked.</summary>
        public void GetTracked(List<ScriptableObject> into)
        {
            into.Clear();
            foreach (var kv in _entries) if (kv.Key != null) into.Add(kv.Key);
        }

        /// <summary>Copies the flattened baseline of <paramref name="so"/> into <paramref name="into"/>.</summary>
        public bool CopyBaseline(ScriptableObject so, Dictionary<string, string> into)
        {
            Entry e;
            if (so == null || !_entries.TryGetValue(so, out e)) return false;
            into.Clear();
            foreach (var kv in e.Baseline) into[kv.Key] = kv.Value;
            return true;
        }

        /// <summary>The asset's serialized state at the last <see cref="Refresh"/>, or null.</summary>
        public string LastJsonOf(ScriptableObject so)
        {
            Entry e;
            return so != null && _entries.TryGetValue(so, out e) ? e.LastJson : null;
        }

        /// <summary>The JSON snapshot for <paramref name="so"/>, or null if it is not tracked.</summary>
        public string SnapshotOf(ScriptableObject so)
        {
            Entry e;
            return so != null && _entries.TryGetValue(so, out e) ? e.Snapshot : null;
        }

        // --- History ---------------------------------------------------------------------------
        //
        // Every edit made through the overlay, newest last, so any single change can be undone -
        // also in a build, where the editor's own Undo does not exist. A field edit remembers the
        // value before and after; a structural edit (list add/remove/reorder, an action, a paste)
        // remembers the whole asset as it was. Repeated edits of one field in quick succession, such
        // as a drag, collapse into one entry.

        public sealed class HistoryEntry
        {
            public ScriptableObject Asset;
            public string AssetName;
            public string Label;
            public string Path;      // null for whole-asset entries
            public string Before;
            public string After;
            public string Snapshot;  // whole-asset entries: the asset before the change
            public float Time;
            public int Count = 1;
        }

        public const int MaxHistory = 200;
        private const float CoalesceSeconds = 1.5f;
        private readonly List<HistoryEntry> _history = new List<HistoryEntry>();

        public IList<HistoryEntry> History { get { return _history; } }

        public event Action HistoryChanged;

        public void RecordField(ScriptableObject so, string path, string label, string before, string after)
        {
            if (so == null || path == null || before == after) return;
            Entry tracked;
            if (_entries.TryGetValue(so, out tracked)) tracked.EditedPaths.Add(path);
            float now = UnityEngine.Time.realtimeSinceStartup;

            var last = _history.Count > 0 ? _history[_history.Count - 1] : null;
            if (last != null && last.Asset == so && last.Path == path && now - last.Time < CoalesceSeconds)
            {
                last.After = after;
                last.Time = now;
                last.Count++;
                if (last.After == last.Before) _history.RemoveAt(_history.Count - 1); // dragged back to where it was
            }
            else
            {
                Add(new HistoryEntry { Asset = so, AssetName = so.name, Label = label, Path = path, Before = before, After = after, Time = now });
            }
            if (HistoryChanged != null) HistoryChanged();
        }

        public void RecordWhole(ScriptableObject so, string label, string snapshotBefore)
        {
            if (so == null || string.IsNullOrEmpty(snapshotBefore)) return;
            Entry tracked;
            if (_entries.TryGetValue(so, out tracked)) tracked.EditedWhole = true;
            Add(new HistoryEntry { Asset = so, AssetName = so.name, Label = label, Snapshot = snapshotBefore, Time = UnityEngine.Time.realtimeSinceStartup });
            if (HistoryChanged != null) HistoryChanged();
        }

        /// <summary>
        /// Undoes one entry. A field entry puts back that field's earlier value; a whole-asset entry
        /// restores the asset as it was before that change, which also undoes every later entry for
        /// the same asset - those are removed.
        /// </summary>
        public bool Undo(HistoryEntry entry)
        {
            int index = _history.IndexOf(entry);
            if (index < 0 || entry.Asset == null) return false;

            if (entry.Path != null)
            {
                object current;
                Type type;
                object value;
                if (!ValueWalker.TryGet(entry.Asset, entry.Path, out current, out type)) return false;
                if (!ValueCodec.TryParse(entry.Before, type, out value)) return false;
                if (!ReflectionEngine.TrySetByPath(entry.Asset, entry.Path, ValueCodec.Copy(value))) return false;
                _history.RemoveAt(index);
            }
            else
            {
                PersistenceEngine.RestoreSnapshot(entry.Asset, entry.Snapshot);
                for (int i = _history.Count - 1; i >= index; i--)
                {
                    if (_history[i].Asset == entry.Asset) _history.RemoveAt(i);
                }
            }

            MarkAssetDirtyInEditor(entry.Asset);
            Refresh(entry.Asset);
            if (HistoryChanged != null) HistoryChanged();
            return true;
        }

        /// <summary>Drops history for one asset, e.g. after it was saved or reverted as a whole.</summary>
        public void ForgetHistory(ScriptableObject so)
        {
            if (_history.RemoveAll(h => h.Asset == so) > 0 && HistoryChanged != null) HistoryChanged();
        }

        private void Add(HistoryEntry entry)
        {
            _history.Add(entry);
            if (_history.Count > MaxHistory) _history.RemoveAt(0);
        }

        private static void MarkChanged(Entry e, string path)
        {
            e.Changed.Add(path);
            // Every ancestor, so a collapsed list or object can show that something inside changed.
            for (int i = path.IndexOf('.'); i >= 0; i = path.IndexOf('.', i + 1))
            {
                e.ChangedPrefixes.Add(path.Substring(0, i));
            }
        }

        private static void MarkAssetDirtyInEditor(ScriptableObject so)
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(so);
#endif
        }
    }
}
