using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>Ids of the built-in overlays (<see cref="IDebugService.Overlays" />).</summary>
    public static class DebugOverlayIds
    {
        public const string Trigger = "trigger";
        /// <summary>Prefix of the pinned lists' ids ("pinned:red" ...). Use <see cref="Pinned" /> for one color.</summary>
        public const string PinnedPrefix = "pinned:";
        public const string DockedConsole = "docked-console";
        public const string DockedProfiler = "docked-profiler";

        /// <summary>Id of the list of pins of <paramref name="color" /> over the game.</summary>
        public static string Pinned(PinColor color)
        {
            return PinnedPrefix + PinColors.Key(color);
        }

        internal static OverlayAnchor ToAnchor(OverlayCorner corner)
        {
            return corner switch
            {
                OverlayCorner.TopLeft => OverlayAnchor.TopLeft,
                OverlayCorner.TopRight => OverlayAnchor.TopRight,
                OverlayCorner.BottomLeft => OverlayAnchor.BottomLeft,
                _ => OverlayAnchor.BottomRight
            };
        }
    }

    // ---- Trigger ------------------------------------------------------------------------------

    /// <summary>
    ///     The corner hot spot that opens the panel. Configure it in code:
    ///     <c>b.Configure&lt;TriggerFeature&gt;(f =&gt; f.Position = TriggerPosition.BottomRight)</c>.
    ///     <see cref="Position" />, <see cref="Behaviour" /> and <see cref="Size" /> are read at installation.
    /// </summary>
    public sealed class TriggerFeature : DebuggerFeature
    {
        /// <summary>Whether the trigger is on screen (while the panel is closed). Can be changed at any time.</summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>Corner / edge of the trigger.</summary>
        public TriggerPosition Position { get; set; } = TriggerPosition.TopLeft;

        /// <summary>Gesture that opens the panel.</summary>
        public TriggerBehaviour Behaviour { get; set; } = TriggerBehaviour.TripleTap;

        /// <summary>Size of the trigger area in UI points (at least 16).</summary>
        public float Size { get; set; } = 48f;

        /// <summary>Tint the trigger red when an error is logged while the panel is closed.</summary>
        public bool ErrorNotification { get; set; } = true;

        protected override void OnInstall()
        {
            Debugger.Overlays.Add(new TriggerOverlay(this));
        }

        protected override void OnUninstall()
        {
            Debugger.Overlays.Remove(DebugOverlayIds.Trigger);
        }
    }

    /// <summary>Overlay of <see cref="TriggerFeature" />: always closest to its corner. Turns red when an error is logged.</summary>
    internal sealed class TriggerOverlay : DebugOverlay
    {
        private readonly TriggerFeature _feature;
        private long _seenErrors;

        public TriggerOverlay(TriggerFeature feature)
            : base(DebugOverlayIds.Trigger, (OverlayAnchor)(int)feature.Position, -100)
        {
            _feature = feature;
        }

        public override bool IsActive => _feature.IsEnabled;

        internal TriggerElement Element { get; private set; }

        protected override VisualElement CreateContent()
        {
            Element = new TriggerElement(() => Debugger.Panel.Show());
            Element.Configure(_feature.Behaviour, Mathf.Max(16f, _feature.Size));
            return Element;
        }

        protected override void OnShow()
        {
            // Errors seen while the panel was open do not count.
            _seenErrors = Debugger.Console.GetTotalReceived(LogSeverity.Error);
            Element.SetErrorState(false);
        }

        protected override void OnUpdate(float unscaledDeltaTime)
        {
            if (_feature.ErrorNotification)
            {
                Element.SetErrorState(Debugger.Console.GetTotalReceived(LogSeverity.Error) > _seenErrors);
            }
        }
    }

    // ---- Pinned options -----------------------------------------------------------------------

    /// <summary>
    ///     Pinned options drawn over the game while the panel is closed. Each pin color (<see cref="PinColor" />) is its own
    ///     list in its own screen corner. The layout properties are read when a list is created (set them before
    ///     installation). Whether the pins are on screen (<see cref="IsVisible" />, <see cref="IsColorVisible" />) can be
    ///     changed at any time and is persisted; the Pinned tab has switches for it.
    /// </summary>
    public sealed class PinnedOverlayFeature : DebuggerFeature
    {
        private const string VisibleKey = "pinned/visible";
        private const string VisibleColorKey = "pinned/visible/";

        // Indexed by PinColor (0 = None, unused). Filled in the constructor: an array initializer would compile to a
        // <PrivateImplementationDetails> field, which PublicApiParityTests flags.
        private readonly bool[] _colorVisible = new bool[5];
        private bool _visible = true;

        public PinnedOverlayFeature()
        {
            for (var i = 0; i < _colorVisible.Length; i++)
            {
                _colorVisible[i] = true;
            }
        }

        /// <summary>Raised when <see cref="IsVisible" /> or a color's visibility changes.</summary>
        public event Action VisibilityChanged;

        /// <summary>
        ///     False hides every pinned list over the game (the pins themselves stay). Persisted; a value set before
        ///     installation is the default used until something is persisted.
        /// </summary>
        public bool IsVisible
        {
            get => _visible;
            set
            {
                if (_visible == value)
                {
                    return;
                }

                _visible = value;
                Persist(VisibleKey, value);
                VisibilityChanged?.Invoke();
            }
        }

        /// <summary>Whether the list of <paramref name="color" /> is shown over the game (ignoring <see cref="IsVisible" />).</summary>
        public bool IsColorVisible(PinColor color)
        {
            return PinColors.IsColor(color) && _colorVisible[(int)color];
        }

        /// <summary>Shows / hides the list of one color over the game. Persisted.</summary>
        public void SetColorVisible(PinColor color, bool visible)
        {
            if (!PinColors.IsColor(color) || _colorVisible[(int)color] == visible)
            {
                return;
            }

            _colorVisible[(int)color] = visible;
            Persist(VisibleColorKey + PinColors.Key(color), visible);
            VisibilityChanged?.Invoke();
        }

        /// <summary>True when the list of <paramref name="color" /> may be on screen (both switches on).</summary>
        public bool IsShown(PinColor color)
        {
            return _visible && IsColorVisible(color);
        }

        private void Persist(string key, bool visible)
        {
            if (Debugger == null)
            {
                return;
            }

            Debugger.State.Set(key, visible ? "1" : "0");
            Debugger.State.Save(); // toggled rarely
        }

        private bool ReadVisible(string key, bool fallback)
        {
            var v = Debugger.State.Get(key);
            return v == null ? fallback : v == "1";
        }

        /// <summary>Screen corner of the red pins.</summary>
        public OverlayCorner RedCorner { get; set; } = OverlayCorner.TopLeft;

        /// <summary>Screen corner of the yellow pins.</summary>
        public OverlayCorner YellowCorner { get; set; } = OverlayCorner.TopRight;

        /// <summary>Screen corner of the green pins.</summary>
        public OverlayCorner GreenCorner { get; set; } = OverlayCorner.BottomLeft;

        /// <summary>Screen corner of the blue pins.</summary>
        public OverlayCorner BlueCorner { get; set; } = OverlayCorner.BottomRight;

        /// <summary>Width of the pinned options in UI points.</summary>
        public float Width { get; set; } = 320f;

        /// <summary>Maximum height as a fraction of the screen height (0-1, scrolls beyond this).</summary>
        public float MaxHeight { get; set; } = 0.5f;

        /// <summary>Opacity of the pinned options (0.1-1).</summary>
        public float Opacity { get; set; } = 0.9f;

        /// <summary>The corner of a pin color's list.</summary>
        public OverlayCorner GetCorner(PinColor color)
        {
            switch (color)
            {
                case PinColor.Yellow: return YellowCorner;
                case PinColor.Green: return GreenCorner;
                case PinColor.Blue: return BlueCorner;
                default: return RedCorner;
            }
        }

        protected override void OnInstall()
        {
            _visible = ReadVisible(VisibleKey, _visible);
            foreach (var color in PinColors.All)
            {
                _colorVisible[(int)color] = ReadVisible(VisibleColorKey + PinColors.Key(color), _colorVisible[(int)color]);
            }

            foreach (var color in PinColors.All)
            {
                Debugger.Overlays.Add(new PinnedOptionsOverlay(this, color));
            }
        }

        protected override void OnUninstall()
        {
            foreach (var color in PinColors.All)
            {
                Debugger.Overlays.Remove(DebugOverlayIds.Pinned(color));
            }
        }
    }

    /// <summary>The pins of one color, over the game in that color's corner.</summary>
    internal sealed class PinnedOptionsOverlay : DebugOverlay
    {
        private readonly PinnedOverlayFeature _feature;

        public PinnedOptionsOverlay(PinnedOverlayFeature feature, PinColor color)
            : base(DebugOverlayIds.Pinned(color), DebugOverlayIds.ToAnchor(feature.GetCorner(color)), 20)
        {
            _feature = feature;
            Color = color;
        }

        public PinColor Color { get; }

        internal PinnedOptionsView View { get; private set; }

        public override bool IsActive => _feature.IsShown(Color) && (View?.HasEntries ?? Debugger.Options.HasPinned(Color));

        protected override VisualElement CreateContent()
        {
            View = new PinnedOptionsView(Debugger.Options, Debugger.OptionViews,
                new PinnedLayout(_feature.Width, _feature.MaxHeight, _feature.Opacity), Color,
                Debugger.State);
            return View;
        }

        protected override void OnUpdate(float unscaledDeltaTime)
        {
            View.Tick(unscaledDeltaTime, true);
        }

        protected override void OnDispose()
        {
            View?.Dispose();
        }
    }

    // ---- Docked console -----------------------------------------------------------------------

    /// <summary>
    ///     The console docked to the top / bottom edge of the game screen. Its state (<see cref="IsVisible" />,
    ///     <see cref="IsExpanded" />, <see cref="Alignment" />) is persisted; change it at run time through this feature
    ///     (<c>Debugger.GetFeature&lt;DockedConsoleFeature&gt;()</c>). The <c>*AtStart</c> properties are the values used
    ///     before anything is persisted, and with <see cref="Lines" /> / <see cref="Opacity" /> are read at installation.
    /// </summary>
    public sealed class DockedConsoleFeature : DebuggerFeature, IDockedConsole
    {
        /// <summary>Show the docked console on the first launch (afterwards the last state is restored).</summary>
        public bool VisibleAtStart { get; set; }

        /// <summary>Initial edge of the docked console.</summary>
        public ConsoleAlignment AlignmentAtStart { get; set; } = ConsoleAlignment.Bottom;

        /// <summary>Start expanded (log lines listed) instead of a single bar.</summary>
        public bool ExpandedAtStart { get; set; } = true;

        /// <summary>Number of log lines shown when expanded (1-30; this also decides its height).</summary>
        public int Lines { get; set; } = 6;

        /// <summary>Opacity of the docked console (0.1-1).</summary>
        public float Opacity { get; set; } = 0.9f;

        private DockedConsoleOverlay _overlay;
        private DockedConsoleState _state;

        private DockedConsoleState State =>
            _state ?? throw new InvalidOperationException("DockedConsoleFeature is not installed yet.");

        public bool IsVisible
        {
            get => _state?.IsVisible ?? false;
            set => State.IsVisible = value;
        }

        public bool IsExpanded
        {
            get => _state?.IsExpanded ?? false;
            set => State.IsExpanded = value;
        }

        public ConsoleAlignment Alignment
        {
            get => _state?.Alignment ?? ConsoleAlignment.Bottom;
            set => State.Alignment = value;
        }

        public event Action Changed;

        protected override void OnInstall()
        {
            _state = new DockedConsoleState(Debugger.State, VisibleAtStart, ExpandedAtStart, AlignmentAtStart);
            _state.Changed += OnChanged;
            _overlay = new DockedConsoleOverlay(this);
            Debugger.Overlays.Add(_overlay);
        }

        protected override void OnUninstall()
        {
            Debugger.Overlays.Remove(DebugOverlayIds.DockedConsole);
            if (_state != null)
            {
                _state.Changed -= OnChanged;
            }

            _state = null;
            _overlay = null;
        }

        private void OnChanged()
        {
            _overlay?.UpdateAnchor();
            Changed?.Invoke();
        }
    }

    internal sealed class DockedConsoleOverlay : DebugOverlay
    {
        private readonly DockedConsoleFeature _feature;

        public DockedConsoleOverlay(DockedConsoleFeature feature)
            : base(DebugOverlayIds.DockedConsole, AnchorOf(feature.Alignment))
        {
            _feature = feature;
        }

        internal DockedConsoleView View { get; private set; }

        public override bool IsActive => _feature.IsVisible;

        internal void UpdateAnchor()
        {
            Anchor = AnchorOf(_feature.Alignment);
        }

        private static OverlayAnchor AnchorOf(ConsoleAlignment alignment)
        {
            return alignment == ConsoleAlignment.Top ? OverlayAnchor.TopEdge : OverlayAnchor.BottomEdge;
        }

        protected override VisualElement CreateContent()
        {
            View = new DockedConsoleView(Debugger.Console, _feature, _feature.Lines, _feature.Opacity,
                () => Debugger.Panel.Show(DebugTabIds.Console));
            return View;
        }

        protected override void OnUpdate(float unscaledDeltaTime)
        {
            View.Tick(true);
        }

        protected override void OnDispose()
        {
            View?.Dispose();
        }
    }

    // ---- Docked profiler ----------------------------------------------------------------------

    /// <summary>
    ///     FPS / frame time / memory in a screen corner while the panel is closed. <see cref="IsDocked" /> is persisted;
    ///     <see cref="DockedAtStart" />, <see cref="Corner" /> and <see cref="Opacity" /> are read at installation.
    /// </summary>
    public sealed class DockedProfilerFeature : DebuggerFeature
    {
        internal const string StateKey = "profiler/docked";
        private bool _docked;

        /// <summary>Show the docked profiler on the first launch (afterwards the last state is restored).</summary>
        public bool DockedAtStart { get; set; }

        /// <summary>Screen corner of the docked profiler.</summary>
        public OverlayCorner Corner { get; set; } = OverlayCorner.TopRight;

        /// <summary>Opacity of the docked profiler (0.1-1).</summary>
        public float Opacity { get; set; } = 0.85f;

        /// <summary>Whether the docked profiler is shown (while the panel is closed).</summary>
        public bool IsDocked
        {
            get => _docked;
            set
            {
                if (_docked == value)
                {
                    return;
                }

                _docked = value;
                if (Debugger != null)
                {
                    Debugger.State.Set(StateKey, value ? "1" : "0");
                    Debugger.State.Save();
                }

                Changed?.Invoke();
            }
        }

        public event Action Changed;

        protected override void OnInstall()
        {
            var stored = Debugger.State.Get(StateKey);
            _docked = stored == null ? DockedAtStart : stored == "1";
            Debugger.Overlays.Add(new DockedProfilerOverlay(this));
        }

        protected override void OnUninstall()
        {
            Debugger.Overlays.Remove(DebugOverlayIds.DockedProfiler);
        }
    }

    internal sealed class DockedProfilerOverlay : DebugOverlay
    {
        private readonly DockedProfilerFeature _feature;

        public DockedProfilerOverlay(DockedProfilerFeature feature)
            : base(DebugOverlayIds.DockedProfiler,
                DebugOverlayIds.ToAnchor(feature.Corner), 10)
        {
            _feature = feature;
        }

        internal DockedProfilerView View { get; private set; }

        public override bool IsActive => _feature.IsDocked;

        protected override VisualElement CreateContent()
        {
            View = new DockedProfilerView(Debugger.Profiler, _feature.Opacity,
                () => Debugger.Panel.Show(DebugTabIds.Profiler));
            return View;
        }

        protected override void OnUpdate(float unscaledDeltaTime)
        {
            View.Tick(unscaledDeltaTime, true);
        }

        protected override void OnHide()
        {
            View.Tick(0f, false); // stops recording
        }

        protected override void OnDispose()
        {
            View?.Dispose();
        }
    }
}