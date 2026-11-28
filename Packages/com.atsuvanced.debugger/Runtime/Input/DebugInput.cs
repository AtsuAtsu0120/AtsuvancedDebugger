using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Atsuvanced.Debugger
{
    /// <summary>When an action of <see cref="IDebugInput" /> listens to input.</summary>
    public enum DebugInputScope
    {
        /// <summary>Always (e.g. opening the panel).</summary>
        Always,

        /// <summary>
        ///     Only while the panel or its PIN pad is shown (<see cref="IDebugInput.IsCapturing" />, e.g. switching tabs). The
        ///     game keeps these controls otherwise.
        /// </summary>
        PanelOpen
    }

    /// <summary>Ids of the built-in actions of <see cref="IDebugInput" /> (their bindings are in <see cref="DebuggerInputSettings" />).</summary>
    public static class DebugInputActions
    {
        /// <summary>Opens / closes the panel (F1, gamepad: hold Select for 1 second).</summary>
        public const string Toggle = "Toggle";

        /// <summary>Opens the Search tab and focuses its field (Ctrl+F).</summary>
        public const string Search = "Search";

        /// <summary>Previous tab while the panel is open (PageUp, gamepad: left shoulder).</summary>
        public const string PreviousTab = "PreviousTab";

        /// <summary>Next tab while the panel is open (PageDown, gamepad: right shoulder).</summary>
        public const string NextTab = "NextTab";

        /// <summary>
        ///     Back, then close, while the panel is open (Escape, mouse back button, gamepad: East / B). Closes an open
        ///     dropdown or the PIN pad first.
        /// </summary>
        public const string Back = "Back";

        /// <summary>Moves the focus inside the panel (Vector2; gamepad: D-pad, left stick). Holding repeats.</summary>
        public const string Navigate = "Navigate";

        /// <summary>Presses the focused element (gamepad: South / A).</summary>
        public const string Submit = "Submit";

        /// <summary>Previous section of the tab (the left list) while the panel is open (gamepad: left trigger).</summary>
        public const string PreviousSection = "PreviousSection";

        /// <summary>Next section of the tab while the panel is open (gamepad: right trigger).</summary>
        public const string NextSection = "NextSection";

        /// <summary>Moves the option under the cursor of an option list to the next pin color (gamepad: North / Y).</summary>
        public const string Pin = "Pin";

        /// <summary>
        ///     Scrolls the list or text under the focus (Vector2; gamepad: right stick). Reaches content that cannot take the
        ///     focus, such as System information or a long stack trace.
        /// </summary>
        public const string Scroll = "Scroll";

        /// <summary>A new action with the built-in default bindings of <paramref name="id" /> (null for an unknown id).</summary>
        public static InputAction CreateDefault(string id)
        {
            InputAction action;
            switch (id)
            {
                case Toggle:
                    action = Button(id, "<Keyboard>/f1");
                    action.AddBinding("<Gamepad>/select", "hold(duration=1)");
                    return action;
                case Search:
                    action = Button(id);
                    action.AddCompositeBinding("OneModifier")
                        .With("Modifier", "<Keyboard>/ctrl")
                        .With("Binding", "<Keyboard>/f");
                    return action;
                case PreviousTab:
                    return Button(id, "<Keyboard>/pageUp", "<Gamepad>/leftShoulder");
                case NextTab:
                    return Button(id, "<Keyboard>/pageDown", "<Gamepad>/rightShoulder");
                case Back:
                    return Button(id, "<Keyboard>/escape", "<Gamepad>/buttonEast", "<Mouse>/backButton");
                case Navigate:
                    return Vector2Value(id, "<Gamepad>/dpad", "<Gamepad>/leftStick");
                case Submit:
                    return Button(id, "<Gamepad>/buttonSouth");
                case PreviousSection:
                    return Button(id, "<Gamepad>/leftTrigger");
                case NextSection:
                    return Button(id, "<Gamepad>/rightTrigger");
                case Scroll:
                    return Vector2Value(id, "<Gamepad>/rightStick");
                case Pin:
                    return Button(id, "<Gamepad>/buttonNorth");
                default:
                    return null;
            }
        }

        /// <summary>A Vector2 value action (stick, D-pad) with one binding per path.</summary>
        public static InputAction Vector2Value(string name, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Value, expectedControlType: "Vector2");
            if (bindings != null)
            {
                foreach (var path in bindings)
                {
                    action.AddBinding(path);
                }
            }

            return action;
        }

        /// <summary>A button action with one binding per path (e.g. <c>"&lt;Keyboard&gt;/f2"</c>).</summary>
        public static InputAction Button(string name, params string[] bindings)
        {
            var action = new InputAction(name, InputActionType.Button);
            if (bindings != null)
            {
                foreach (var path in bindings)
                {
                    action.AddBinding(path);
                }
            }

            return action;
        }
    }

    /// <summary>
    ///     The debugger's input (<see cref="IDebugService.Input" />), on top of the Input System. Every action is the
    ///     debugger's own copy, separate from the game's actions; the built-in ones come from
    ///     <see cref="DebuggerInputSettings" />. Results are evaluated once per debugger frame, so they do not depend on
    ///     the Input System's update mode:
    ///     <code>
    /// // in a DebuggerFeature
    /// protected override void OnInstall() =>
    ///     Debugger.Input.AddAction("ReloadScene", DebugInputScope.PanelOpen, "&lt;Keyboard&gt;/f5");
    /// protected override void OnUpdate(float dt)
    /// {
    ///     if (Debugger.Input.WasPerformed("ReloadScene")) Reload();
    /// }
    /// </code>
    ///     <para>
    ///         While a text field of the panel has focus, unmodified typing keys (letters, digits, space, editing keys) do
    ///         not trigger actions.
    ///     </para>
    ///     <para>
    ///         The panel is driven by these actions: gamepad focus moves (<see cref="DebugInputActions.Navigate" />), presses
    ///         (<see cref="DebugInputActions.Submit" />), back / cancel (<see cref="DebugInputActions.Back" />), sections and
    ///         scrolling. It does not depend on the game's "UI" action map for them. Keyboard arrows / Tab / Enter and the
    ///         mouse still come through UI Toolkit (the "UI" map of the project-wide actions, or its default actions).
    ///     </para>
    /// </summary>
    public interface IDebugInput
    {
        /// <summary>
        ///     False when <see cref="DebuggerInputSettings.Enabled" /> is off or the Input System is not active (Active
        ///     Input Handling). <see cref="Perform" /> still works.
        /// </summary>
        bool IsEnabled { get; }

        /// <summary>
        ///     True while the debugger expects to own the input (the panel or its PIN pad is shown). Games can pause their
        ///     own controls meanwhile.
        /// </summary>
        bool IsCapturing { get; }

        /// <summary>The ids of the actions, built-in ones first.</summary>
        IReadOnlyList<string> ActionIds { get; }

        /// <summary>The action (change its bindings, read its display string...), or null.</summary>
        InputAction Find(string id);

        /// <summary>Adds a button action bound to <paramref name="bindings" /> (Input System control paths).</summary>
        /// <exception cref="ArgumentException">An action with the id exists.</exception>
        InputAction AddAction(string id, DebugInputScope scope, params string[] bindings);

        /// <summary>
        ///     Adds <paramref name="action" /> (owned by the debugger from now on: it is enabled / disabled with the scope
        ///     and disposed with the debugger). Pass <c>gameAction.Clone()</c> to reuse a game's bindings.
        /// </summary>
        /// <exception cref="ArgumentException">An action with the id exists.</exception>
        InputAction AddAction(string id, InputAction action, DebugInputScope scope = DebugInputScope.Always);

        /// <summary>Removes and disposes the action. False when absent.</summary>
        bool RemoveAction(string id);

        /// <summary>
        ///     The current value of a value action (e.g. <c>Vector2</c> of <see cref="DebugInputActions.Navigate" />), or
        ///     default when the action does not exist, is out of scope or input is disabled.
        /// </summary>
        T ReadValue<T>(string id) where T : struct;

        /// <summary>True during the debugger frame after the action was performed (or <see cref="Perform" />ed).</summary>
        bool WasPerformed(string id);

        /// <summary>
        ///     Performs the action from code, e.g. from the game's own input layer or a custom controller. It is seen by
        ///     <see cref="WasPerformed" /> in the next debugger frame. Ignored outside the action's scope.
        /// </summary>
        void Perform(string id);
    }

    internal sealed class DebugInput : IDebugInput, IDisposable
    {
        private static readonly string[] BuiltInIds =
        {
            DebugInputActions.Toggle, DebugInputActions.Search, DebugInputActions.PreviousTab,
            DebugInputActions.NextTab, DebugInputActions.Back, DebugInputActions.Navigate, DebugInputActions.Submit,
            DebugInputActions.PreviousSection, DebugInputActions.NextSection, DebugInputActions.Scroll,
            DebugInputActions.Pin
        };

        private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
        private readonly List<string> _ids = new();
        private readonly Func<bool> _isTyping;
        private readonly List<Entry> _list = new();
        private readonly IDebugPanel _panel;
        private bool _disposed;
        private bool _lastCapturing;
        private bool _started;

        public DebugInput(DebuggerInputSettings settings, IDebugPanel panel, Func<bool> isTyping)
        {
            settings ??= new DebuggerInputSettings();
            settings.EnsureDefaults();
            _panel = panel;
            _isTyping = isTyping;
#if ENABLE_INPUT_SYSTEM
            IsEnabled = settings.Enabled;
#else
            IsEnabled = false;
#endif
            foreach (var id in BuiltInIds)
            {
                var source = settings.Get(id);
                // Copies: the settings (and a game action assigned to them) are never enabled by the debugger.
                Add(id, source != null ? source.Clone() : new InputAction(id, InputActionType.Button), ScopeOf(id));
            }
        }

        public bool IsEnabled { get; }
        public bool IsCapturing => _panel.IsVisible || _panel.IsEntryCodeShown;
        public IReadOnlyList<string> ActionIds => _ids;

        public InputAction Find(string id)
        {
            return id != null && _entries.TryGetValue(id, out var e) ? e.Action : null;
        }

        public InputAction AddAction(string id, DebugInputScope scope, params string[] bindings)
        {
            return AddAction(id, DebugInputActions.Button(id, bindings), scope);
        }

        public InputAction AddAction(string id, InputAction action, DebugInputScope scope = DebugInputScope.Always)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("The id is empty.", nameof(id));
            }

            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (_entries.ContainsKey(id))
            {
                throw new ArgumentException($"An input action '{id}' already exists.", nameof(id));
            }

            Add(id, action, scope);
            return action;
        }

        public bool RemoveAction(string id)
        {
            if (id == null || !_entries.TryGetValue(id, out var e))
            {
                return false;
            }

            _entries.Remove(id);
            _list.Remove(e);
            _ids.Remove(id);
            e.Action.performed -= e.Callback;
            e.Action.Disable();
            e.Action.Dispose();
            return true;
        }

        public T ReadValue<T>(string id) where T : struct
        {
            if (id == null || !_entries.TryGetValue(id, out var e) || !e.Action.enabled)
            {
                return default;
            }

            try
            {
                return e.Action.ReadValue<T>();
            }
            catch (InvalidOperationException)
            {
                return default; // bound to controls of another value type
            }
        }

        public bool WasPerformed(string id)
        {
            return id != null && _entries.TryGetValue(id, out var e) && e.Performed;
        }

        public void Perform(string id)
        {
            if (id != null && _entries.TryGetValue(id, out var e) && InScope(e))
            {
                e.Pending = true;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_started)
            {
                _panel.VisibilityChanged -= OnVisibilityChanged;
            }

            foreach (var e in _list)
            {
                e.Action.performed -= e.Callback;
                e.Action.Disable();
                e.Action.Dispose();
            }

            _list.Clear();
            _entries.Clear();
            _ids.Clear();
        }

        /// <summary>Starts listening (play mode, tests). Before that, only <see cref="Perform" /> works.</summary>
        internal void Start()
        {
            if (_started || _disposed)
            {
                return;
            }

            _started = true;
            _lastCapturing = IsCapturing;
            _panel.VisibilityChanged += OnVisibilityChanged;
#if !ENABLE_INPUT_SYSTEM
            if (Application.isPlaying)
            {
                Debug.LogWarning("[AtsuvancedDebugger] The Input System is not active (Player Settings > Active Input " +
                                 "Handling), so keyboard / gamepad shortcuts are disabled. The trigger still works.");
            }
#endif
            UpdateEnabled();
        }

        /// <summary>Makes what was performed since the last frame visible to <see cref="WasPerformed" /> for this frame.</summary>
        internal void BeginFrame()
        {
            // The PIN pad has no event of its own: follow IsCapturing.
            var capturing = IsCapturing;
            if (capturing != _lastCapturing)
            {
                _lastCapturing = capturing;
                UpdateEnabled();
            }

            for (var i = 0; i < _list.Count; i++)
            {
                var e = _list[i];
                e.Performed = e.Pending && InScope(e);
                e.Pending = false;
            }
        }

        private static DebugInputScope ScopeOf(string builtInId)
        {
            return builtInId == DebugInputActions.Toggle || builtInId == DebugInputActions.Search
                ? DebugInputScope.Always
                : DebugInputScope.PanelOpen;
        }

        private void Add(string id, InputAction action, DebugInputScope scope)
        {
            var e = new Entry { Action = action, Scope = scope };
            e.Callback = ctx => OnPerformed(e, ctx);
            action.performed += e.Callback;
            _entries.Add(id, e);
            _list.Add(e);
            _ids.Add(id);
            UpdateEnabled(e);
        }

        private bool InScope(Entry e)
        {
            return e.Scope == DebugInputScope.Always || IsCapturing;
        }

        private void OnVisibilityChanged(bool visible)
        {
            UpdateEnabled();
        }

        private void UpdateEnabled()
        {
            foreach (var e in _list)
            {
                UpdateEnabled(e);
            }
        }

        private void UpdateEnabled(Entry e)
        {
            if (_started && IsEnabled && InScope(e))
            {
                e.Action.Enable();
            }
            else
            {
                e.Action.Disable();
                e.Pending = false;
            }
        }

        private void OnPerformed(Entry e, InputAction.CallbackContext ctx)
        {
            if (IsTypingKey(ctx.control))
            {
                return;
            }

            e.Pending = true;
        }

        /// <summary>An unmodified typing / editing key while a text field of the panel has focus.</summary>
        private bool IsTypingKey(InputControl control)
        {
            if (control is not KeyControl key || _isTyping == null || !_isTyping())
            {
                return false;
            }

            if (key.device is Keyboard kb && (kb.ctrlKey.isPressed || kb.altKey.isPressed ||
                                              kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed))
            {
                return false;
            }

            return IsTextEditingKey(key.keyCode);
        }

        internal static bool IsTextEditingKey(Key key)
        {
            switch (key)
            {
                case Key.Enter:
                case Key.Tab:
                    return false;
                case Key.Backspace:
                case Key.Delete:
                case Key.Home:
                case Key.End:
                case Key.LeftArrow:
                case Key.RightArrow:
                case Key.UpArrow:
                case Key.DownArrow:
                    return true;
            }

            return (key >= Key.Space && key <= Key.Digit0) || (key >= Key.NumpadDivide && key <= Key.Numpad9);
        }

        private sealed class Entry
        {
            public InputAction Action;
            public Action<InputAction.CallbackContext> Callback;
            public bool Pending;
            public bool Performed;
            public DebugInputScope Scope;
        }
    }
}
