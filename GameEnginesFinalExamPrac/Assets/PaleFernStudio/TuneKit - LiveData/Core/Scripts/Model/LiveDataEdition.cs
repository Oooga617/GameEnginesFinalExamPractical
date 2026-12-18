// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

namespace LiveData.Core
{
    /// <summary>Which edition is installed, for the UI.</summary>
    /// <remarks>
    /// The same partial-method seam as the rest of the Lite/Pro split: the Pro edition ships a file
    /// that implements <c>DetectPro</c>; in Lite the call compiles away and this stays false. Shared
    /// UI uses it only to label things - a Pro-only feature's code is never present in Lite.
    /// </remarks>
    public static partial class LiveDataEdition
    {
        public const string ProductName = "TuneKit LiveData";
        public const string Version = "2.0.0";

        static partial void DetectPro(ref bool isPro);

        private static bool _probed;
        private static bool _isPro;

        public static bool IsPro
        {
            get
            {
                if (!_probed)
                {
                    DetectPro(ref _isPro);
                    _probed = true;
                }
                return _isPro;
            }
        }

        public static string Name { get { return IsPro ? "Pro" : "Lite"; } }
    }
}
