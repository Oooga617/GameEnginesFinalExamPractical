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
    /// A set of proposed field changes, read from somewhere else (a sheet, and later a playtest
    /// session), to be reviewed before any of it touches an asset.
    /// </summary>
    /// <remarks>
    /// Data only: nothing here writes to an asset. Whoever applies a set decides how (undo, saving),
    /// so the same set can be shown read-only where applying is not available.
    /// </remarks>
    public sealed class ChangeSet
    {
        public sealed class Change
        {
            public ScriptableObject Asset;
            public string AssetName;
            /// <summary>Serialized path of the field, e.g. <c>stats.damage</c>.</summary>
            public string Path;
            public string Label;
            /// <summary>The value now, as shown to a person.</summary>
            public string Current;
            /// <summary>The proposed value, as shown to a person.</summary>
            public string Incoming;
            /// <summary>The proposed value, ready to write.</summary>
            public object Value;
            public bool Accepted = true;
            /// <summary>For a playtest session: the value in the build the tester played. Null otherwise.</summary>
            public string Base;
            /// <summary>The project changed this field since the build, or several sources disagree.</summary>
            public bool Conflict;
            /// <summary>Who proposed it, e.g. the tester's name.</summary>
            public string SourceName;
        }

        /// <summary>Where the changes came from, e.g. a file name.</summary>
        public string Source;

        public readonly List<Change> Changes = new List<Change>();

        /// <summary>Things that could not become a change: unknown rows or columns, unreadable values.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>How many rows or entries were read and matched, whether or not they changed anything.</summary>
        public int Matched;

        /// <summary>How many proposed values the project already has.</summary>
        public int AlreadyApplied;

        /// <summary>Notes that came with the changes (a tester's notes), shown beside them.</summary>
        public readonly List<string> Notes = new List<string>();

        public int AcceptedCount
        {
            get
            {
                int n = 0;
                foreach (var c in Changes) if (c.Accepted) n++;
                return n;
            }
        }
    }
}
