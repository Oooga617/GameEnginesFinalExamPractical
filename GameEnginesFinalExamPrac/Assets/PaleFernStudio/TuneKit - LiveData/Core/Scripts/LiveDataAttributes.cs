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
    /// Groups a field under a collapsible heading in the overlay. Fields with the same name share
    /// one group, in the order the first of them appears.
    /// </summary>
    /// <example><code>[LiveDataCategory("Combat")] public float damage;</code></example>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LiveDataCategoryAttribute : Attribute
    {
        public string Name { get; private set; }
        public LiveDataCategoryAttribute(string name) { Name = name; }
    }

    /// <summary>Snaps edits of a number field to multiples of <see cref="Step"/> (dragging, sliders and typing).</summary>
    /// <example><code>[LiveDataStep(0.25f)] public float fireRate;</code></example>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LiveDataStepAttribute : Attribute
    {
        public float Step { get; private set; }
        public LiveDataStepAttribute(float step) { Step = step; }
    }

    /// <summary>Shows a unit after the value, such as "s", "m/s" or "%".</summary>
    /// <example><code>[LiveDataUnit("s")] public float cooldown;</code></example>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LiveDataUnitAttribute : Attribute
    {
        public string Unit { get; private set; }
        public LiveDataUnitAttribute(string unit) { Unit = unit; }
    }

    /// <summary>Shows the field in the overlay but does not allow editing it there.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LiveDataReadOnlyAttribute : Attribute { }

    /// <summary>Hides the field from the overlay. It stays visible in the Inspector.</summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class LiveDataHideAttribute : Attribute { }

    /// <summary>
    /// Lists a field or property of a MonoBehaviour or ScriptableObject in the overlay's Watch view,
    /// with a graph of its value over time (Pro). For live game state such as the current wave or
    /// the player's gold, which is not stored in an asset.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = true)]
    public sealed class LiveDataWatchAttribute : Attribute
    {
        public string Label { get; private set; }
        public LiveDataWatchAttribute(string label = null) { Label = label; }
    }
}
