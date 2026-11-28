using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Atsuvanced.Debugger
{
    public enum TriggerPosition
    {
        TopLeft,
        TopCenter,
        TopRight,
        BottomLeft,
        BottomCenter,
        BottomRight
    }

    public enum TriggerBehaviour
    {
        TripleTap,
        DoubleTap,
        Tap,
        LongPress
    }

    /// <summary>Screen corner for overlays such as the pinned options.</summary>
    public enum OverlayCorner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    /// <summary>Color theme of the built-in UI.</summary>
    public enum DebuggerTheme
    {
        Dark,
        Light
    }

    /// <summary>
    ///     Project-wide start-up settings of the debugger core (panel, PIN, log buffer, profiler, bug reports, input).
    ///     Normally edited on <see cref="DebuggerSettingsAsset" />
    ///     (loaded via Preloaded Assets, no Resources folder) and changed from code with
    ///     <c>DebuggerBuilder.ConfigureSettings</c>.
    ///     <para>
    ///         Every value is read when the debugger (or the feature using it) initializes; changing it afterwards has no
    ///         effect.
    ///         Features are configured in code instead (their own properties, through
    ///         <c>DebuggerBuilder.Configure&lt;T&gt;</c>), e.g. <c>TriggerFeature.Position</c>, <c>PinnedOverlayFeature.Width</c>.
    ///         State that changes at run time has its own API (e.g. <c>TriggerFeature.IsEnabled</c>,
    ///         <c>DockedConsoleFeature.IsVisible</c>, <see cref="IDebugPanel.SetEntryCode" />).
    ///     </para>
    /// </summary>
    [Serializable]
    public sealed class DebuggerSettings
    {
        public GeneralSettings General = new();
        public EntryCodeSettings EntryCode = new();
        public ConsoleSettings Console = new();
        public ProfilerSettings Profiler = new();
        public BugReportSettings BugReport = new();
        public DebuggerInputSettings Input = new();

        /// <summary>A deep copy (the debugger works on a copy, so the asset is never modified at run time).</summary>
        public DebuggerSettings Clone()
        {
            return new DebuggerSettings
            {
                General = General.Clone(),
                EntryCode = EntryCode.Clone(),
                Console = Console.Clone(),
                Profiler = Profiler.Clone(),
                BugReport = BugReport.Clone(),
                Input = Input.Clone()
            };
        }
    }

    /// <summary>The panel itself.</summary>
    [Serializable]
    public sealed class GeneralSettings
    {
        [Tooltip("Tab shown the first time the panel opens (afterwards the last tab is restored). See DebugTabIds.")]
        public string DefaultTab = DebugTabIds.SystemInformation;

        [Tooltip("Sorting order of the debugger's UI Toolkit panel.")]
        public int SortingOrder = 30000;

        [Tooltip(
            "Language of the built-in UI. Auto = Japanese when the system language is Japanese, otherwise English.")]
        public DebuggerLanguage Language = DebuggerLanguage.Auto;

        [Tooltip("Color theme of the built-in UI (custom style sheets on the settings asset are applied on top).")]
        public DebuggerTheme Theme = DebuggerTheme.Dark;

        [Tooltip("Multiplier applied on top of the DPI-based scaling.")] [Range(0.5f, 3f)]
        public float UiScale = 1f;

        [Tooltip(
            "Remember pinned options, the selected tab / section, open categories and the last search across launches " +
            "(PlayerPrefs by default, replaceable with DebuggerBuilder.UseStorage).")]
        public bool PersistState = true;

        public GeneralSettings Clone()
        {
            return (GeneralSettings)MemberwiseClone();
        }
    }

    /// <summary>The PIN asked before the panel opens.</summary>
    [Serializable]
    public sealed class EntryCodeSettings
    {
        [Tooltip("Ask for a 4-digit PIN before the panel opens.")]
        public bool Required;

        [Tooltip("The 4-digit PIN.")] public string Code = "1234";

        [Tooltip("Ask for the PIN every time the panel opens (otherwise only once per session).")]
        public bool EveryTime;

        public EntryCodeSettings Clone()
        {
            return (EntryCodeSettings)MemberwiseClone();
        }
    }

    /// <summary>The log buffer (shared by the Console tab, the docked console and bug reports).</summary>
    [Serializable]
    public sealed class ConsoleSettings
    {
        [Min(1)] public int MaximumEntries = 2000;

        public ConsoleSettings Clone()
        {
            return (ConsoleSettings)MemberwiseClone();
        }
    }

    /// <summary>Frame timing (<see cref="DebugProfiler" />).</summary>
    [Serializable]
    public sealed class ProfilerSettings
    {
        [Tooltip("Number of frames kept for the frame time graph.")] [Range(30, 1000)]
        public int HistoryFrames = 240;


        public ProfilerSettings Clone()
        {
            return (ProfilerSettings)MemberwiseClone();
        }
    }

    /// <summary>Bug reports (<see cref="BugReportService" />).</summary>
    [Serializable]
    public sealed class BugReportSettings
    {
        [Tooltip("Maximum number of console entries attached to a bug report (newest first).")] [Min(0)]
        public int MaxLogEntries = 500;

        [Tooltip("Folder under Application.persistentDataPath where the default reporter saves reports.")]
        public string Folder = "AtsuvancedDebugger/BugReports";

        public BugReportSettings Clone()
        {
            return (BugReportSettings)MemberwiseClone();
        }
    }

    /// <summary>
    ///     Keyboard / mouse / gamepad bindings of the built-in actions (<see cref="IDebugInput" />, Input System). Edit the
    ///     bindings in Project Settings (composites such as Ctrl+F and interactions such as hold work), or replace an action
    ///     from code, e.g. with a copy of a game action:
    ///     <c>b.ConfigureSettings(s =&gt; s.Input.Toggle = gameActions.FindAction("Debug/Toggle"))</c>.
    ///     The debugger works on copies, so the actions here are never enabled.
    /// </summary>
    [Serializable]
    public sealed class DebuggerInputSettings
    {
        [Tooltip("Listen to the keyboard / mouse / gamepad. Off: only IDebugInput.Perform triggers the actions.")]
        public bool Enabled = true;

        [Tooltip("Opens / closes the panel (always listening).")]
        public InputAction Toggle;

        [Tooltip("Opens the Search tab and focuses the search field (always listening; opens the panel if needed).")]
        public InputAction Search;

        [Tooltip("Selects the previous tab (while the panel is open).")]
        public InputAction PreviousTab;

        [Tooltip("Selects the next tab (while the panel is open).")]
        public InputAction NextTab;

        [Tooltip("Goes back one page, then closes the panel; closes an open dropdown / the PIN pad first.")]
        public InputAction Back;

        [Tooltip("Moves the focus inside the panel (Vector2: D-pad, left stick). Holding repeats.")]
        public InputAction Navigate;

        [Tooltip("Presses the focused element (gamepad South / A).")]
        public InputAction Submit;

        [Tooltip("Selects the previous section of the tab (left list).")]
        public InputAction PreviousSection;

        [Tooltip("Selects the next section of the tab (left list).")]
        public InputAction NextSection;

        [Tooltip("Scrolls the list or text under the focus (Vector2: right stick).")]
        public InputAction Scroll;

        [Tooltip("Moves the option under the cursor to the next pin color: none, red, yellow, green, blue (gamepad North / Y).")]
        public InputAction Pin;

        [Tooltip("Seconds a Navigate direction is held before it repeats.")] [Min(0.05f)]
        public float NavigationRepeatDelay = 0.4f;

        [Tooltip("Seconds between repeats while a Navigate direction is held.")] [Min(0.02f)]
        public float NavigationRepeatInterval = 0.1f;

        [Tooltip("Scroll speed of the Scroll action at full tilt, in UI points per second.")] [Min(1f)]
        public float ScrollSpeed = 1500f;

        /// <summary>
        ///     Fills every built-in action that is missing (null, or never set: an unnamed action the serializer made) with
        ///     <see cref="DebugInputActions.CreateDefault" />. Actions that exist are kept, even with no bindings.
        ///     <para>
        ///         The defaults are not field initializers on purpose: those run while the settings asset is being loaded,
        ///         where building a composite binding (Ctrl+F) initializes the Input System and fails in players.
        ///     </para>
        /// </summary>
        /// <returns>True if an action was added.</returns>
        public bool EnsureDefaults()
        {
            var changed = false;
            Toggle = Fill(Toggle, DebugInputActions.Toggle, ref changed);
            Search = Fill(Search, DebugInputActions.Search, ref changed);
            PreviousTab = Fill(PreviousTab, DebugInputActions.PreviousTab, ref changed);
            NextTab = Fill(NextTab, DebugInputActions.NextTab, ref changed);
            Back = Fill(Back, DebugInputActions.Back, ref changed);
            Navigate = Fill(Navigate, DebugInputActions.Navigate, ref changed);
            Submit = Fill(Submit, DebugInputActions.Submit, ref changed);
            PreviousSection = Fill(PreviousSection, DebugInputActions.PreviousSection, ref changed);
            NextSection = Fill(NextSection, DebugInputActions.NextSection, ref changed);
            Scroll = Fill(Scroll, DebugInputActions.Scroll, ref changed);
            Pin = Fill(Pin, DebugInputActions.Pin, ref changed);
            return changed;
        }

        private static InputAction Fill(InputAction action, string id, ref bool changed)
        {
            if (action != null && !string.IsNullOrEmpty(action.name))
            {
                return action;
            }

            changed = true;
            return DebugInputActions.CreateDefault(id);
        }

        /// <summary>The action of a built-in id (<see cref="DebugInputActions" />), or null.</summary>
        public InputAction Get(string id)
        {
            switch (id)
            {
                case DebugInputActions.Toggle: return Toggle;
                case DebugInputActions.Search: return Search;
                case DebugInputActions.PreviousTab: return PreviousTab;
                case DebugInputActions.NextTab: return NextTab;
                case DebugInputActions.Back: return Back;
                case DebugInputActions.Navigate: return Navigate;
                case DebugInputActions.Submit: return Submit;
                case DebugInputActions.PreviousSection: return PreviousSection;
                case DebugInputActions.NextSection: return NextSection;
                case DebugInputActions.Scroll: return Scroll;
                case DebugInputActions.Pin: return Pin;
                default: return null;
            }
        }

        public DebuggerInputSettings Clone()
        {
            var c = (DebuggerInputSettings)MemberwiseClone();
            c.Toggle = Toggle?.Clone();
            c.Search = Search?.Clone();
            c.PreviousTab = PreviousTab?.Clone();
            c.NextTab = NextTab?.Clone();
            c.Back = Back?.Clone();
            c.Navigate = Navigate?.Clone();
            c.Submit = Submit?.Clone();
            c.PreviousSection = PreviousSection?.Clone();
            c.NextSection = NextSection?.Clone();
            c.Scroll = Scroll?.Clone();
            c.Pin = Pin?.Clone();
            return c;
        }
    }
}