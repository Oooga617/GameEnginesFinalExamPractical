// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System.Collections.Generic;
using UnityEngine;

namespace LiveData.Core.Model
{
    /// <summary>
    /// A stable name for an asset that survives restarts and means the same thing in the editor and
    /// in a build.
    /// </summary>
    /// <remarks>
    /// In the editor that is the asset's GUID (plus its local id for a sub-asset). A player has no
    /// asset database, so a build catalog records each asset's GUID when it is built (Pro), and the
    /// catalog scan registers them here. Anything else falls back to type and name, which is stable
    /// as long as names are unique per type.
    /// </remarks>
    public static class LiveDataAssetId
    {
        private static readonly Dictionary<ScriptableObject, string> CatalogIds = new Dictionary<ScriptableObject, string>();

        /// <summary>Called by the catalog scan with the id recorded at build time.</summary>
        public static void RegisterCatalogId(ScriptableObject so, string id)
        {
            if (so != null && !string.IsNullOrEmpty(id)) CatalogIds[so] = id;
        }

        public static bool TryGetCatalogId(ScriptableObject so, out string id)
        {
            id = null;
            return so != null && CatalogIds.TryGetValue(so, out id);
        }

        /// <summary>The stable id of <paramref name="so"/>.</summary>
        public static string Of(ScriptableObject so)
        {
            if (so == null) return null;

            string id;
#if UNITY_EDITOR
            id = FromAssetDatabase(so);
            if (id != null) return id;
#endif
            if (CatalogIds.TryGetValue(so, out id)) return id;
            return "name:" + so.GetType().FullName + ":" + so.name;
        }

#if UNITY_EDITOR
        /// <summary>"guid" for a main asset, "guid:localId" for a sub-asset, null if not an asset.</summary>
        public static string FromAssetDatabase(Object obj)
        {
            string guid;
            long localId;
            if (obj == null || !UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj, out guid, out localId)) return null;
            return UnityEditor.AssetDatabase.IsMainAsset(obj) ? guid : guid + ":" + localId;
        }
#endif
    }
}
