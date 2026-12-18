// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package. 
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.IO;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LiveData.Core.Persistence
{
    /// <summary>
    /// Handles saving and loading of ScriptableObject states. In the editor, it uses Unity's serialization system to write changes back to .asset files.
    /// At runtime, it provides a JSON-based persistence mechanism that saves to and loads from the device's persistent data path, allowing changes made through the LiveData editor to persist across sessions. 
    /// It also includes utility methods for creating snapshots of ScriptableObject states and restoring them, which can be useful for features like undo/redo or temporary state management.
    /// </summary>

    public static partial class PersistenceEngine
    {
        // Creates a JSON snapshot of the current state of a ScriptableObject, which can be used for undo/redo or temporary state management.
        public static string CreateSnapshot(ScriptableObject so)
        {
            if (so == null) return "";
#if UNITY_EDITOR
            return EditorJsonUtility.ToJson(so);
#else
            return JsonUtility.ToJson(so);
#endif
        }

        // Restores a ScriptableObject's state from a JSON snapshot, allowing for undo/redo or temporary state management.
        public static void RestoreSnapshot(ScriptableObject so, string json, bool markDirty = true)
        {
            if (so == null || string.IsNullOrEmpty(json)) return;
#if UNITY_EDITOR
            EditorJsonUtility.FromJsonOverwrite(json, so);
            if (markDirty) EditorUtility.SetDirty(so);
#else
            JsonUtility.FromJsonOverwrite(json, so);
#endif
        }

        // Saves the ScriptableObject's state to its .asset file in the editor, 
        // ensuring that changes made through the LiveData editor are persisted to disk and visible in the Unity Editor.
        public static void SaveEditor(ScriptableObject so)
        {
#if UNITY_EDITOR
            if (so == null) return;
            
            // Writes just this asset. SaveAssets() + Refresh() also flushed every other dirty asset in
            // the project and re-scanned the whole Assets folder on each click - 0.3 s with 2,400
            // assets, and it only grows.
            EditorUtility.SetDirty(so);
            AssetDatabase.SaveAssetIfDirty(so);
            
            Debug.Log($"[LiveData] Saved {so.name} to disk.");
#endif
        }

        // Runtime JSON persistence - SaveRuntime, LoadRuntime, DeleteRuntimeSave and
        // GetRuntimeSavePath - lives in PersistenceEngine.Pro.cs, which ships only in Pro.
    }
}