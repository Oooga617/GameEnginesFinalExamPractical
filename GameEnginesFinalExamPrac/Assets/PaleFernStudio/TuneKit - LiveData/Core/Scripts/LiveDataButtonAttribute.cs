// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;

namespace LiveData.Core
{
    /// <summary>
    /// Marks a parameterless method on a ScriptableObject so it appears as a button in the
    /// overlay, letting you trigger it while the game is running.
    /// </summary>
    /// <remarks>
    /// Tuning data covers half of what a debug menu is for. The other half is actions - give
    /// currency, kill everything on screen, skip to the next wave - and those are methods, not
    /// fields. This is what turns the overlay from a data inspector into a cheat menu.
    ///
    /// Only parameterless methods are supported. Arguments would need a UI for entering them,
    /// and a method that needs arguments is usually better expressed as a tunable field plus a
    /// no-argument trigger.
    ///
    /// <code>
    /// [LiveDataButton("Give 1000 Credits")]
    /// private void GiveCredits() { currentCurrency += 1000; }
    /// </code>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class LiveDataButtonAttribute : Attribute
    {
        /// <summary>Text shown on the button. Falls back to a prettified method name.</summary>
        public string Label { get; private set; }

        /// <summary>Tooltip shown on hover. Optional.</summary>
        public string Tooltip { get; set; }

        /// <summary>
        /// Ordering hint. Lower values are drawn first. Buttons sharing an Order are sorted by
        /// method name, so the layout is deterministic rather than dependent on reflection order.
        /// </summary>
        public int Order { get; set; }

        public LiveDataButtonAttribute() { }

        public LiveDataButtonAttribute(string label)
        {
            Label = label;
        }
    }
}
