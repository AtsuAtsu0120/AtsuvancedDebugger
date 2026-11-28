using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     Drives the panel from the debugger's own actions (<see cref="IDebugService.Input" />), so a gamepad works whatever
    ///     the game does with its "UI" action map:
    ///     <list type="bullet">
    ///         <item>Navigate: sends <see cref="NavigationMoveEvent" />s (with repeat) and scrolls the new focus into view.</item>
    ///         <item>Submit: sends <see cref="NavigationSubmitEvent" /> to the focused element.</item>
    ///         <item>Back: cancels a dropdown / the PIN pad when it has focus, otherwise goes back or closes the panel.</item>
    ///         <item>Scroll: scrolls the scroll view under the focus (reaches text that cannot take the focus).</item>
    ///         <item>Keeps the focus on something visible after tabs, sections or virtualized rows change under it.</item>
    ///     </list>
    ///     UI Toolkit's own navigation events from the gamepad (the "UI" map) would duplicate these, so they are dropped
    ///     while the matching action is held; cancel is always routed through the Back action. Keyboard arrows / Tab / Enter
    ///     are left to UI Toolkit.
    /// </summary>
    internal sealed class PanelNavigation
    {
        private const float NavigateActiveSqr = 0.3f * 0.3f;
        private const float ScrollDeadZoneSqr = 0.2f * 0.2f;

        private readonly EventCallback<NavigationCancelEvent> _onCancel;
        private readonly EventCallback<NavigationMoveEvent> _onMove;
        private readonly EventCallback<PointerDownEvent> _onPointerDown;
        private readonly EventCallback<NavigationSubmitEvent> _onSubmit;
        private readonly NavigationRepeater _repeater = new();
        private readonly float _scrollSpeed;
        private readonly DebugService _service;
        private readonly PanelView _view;
        private int _invalidTicks;
        private ScrollView _lastScrollView;
        private bool _revealAfterKeyboard;
        private VisualElement _tree;

        public PanelNavigation(DebugService service, PanelView view)
        {
            _service = service;
            _view = view;
            var settings = service.Settings.Input;
            _repeater.Delay = Mathf.Max(0.05f, settings.NavigationRepeatDelay);
            _repeater.Interval = Mathf.Max(0.02f, settings.NavigationRepeatInterval);
            _scrollSpeed = Mathf.Max(1f, settings.ScrollSpeed);
            _onMove = OnMove;
            _onSubmit = OnSubmit;
            _onCancel = OnCancel;
            _onPointerDown = _ => IsNavigating = false;
        }

        /// <summary>True after a navigation action until the pointer is used in the panel (focus is kept valid meanwhile).</summary>
        public bool IsNavigating { get; private set; }

        private IDebugInput Input => _service.Input;

        private VisualElement Focused => _tree?.focusController?.focusedElement as VisualElement;

        /// <summary>Starts filtering UI Toolkit's navigation events of the panel <paramref name="documentRoot" /> belongs to.</summary>
        public void Attach(VisualElement documentRoot)
        {
            Detach();
            _tree = documentRoot?.panel?.visualTree;
            if (_tree == null)
            {
                return;
            }

            _tree.RegisterCallback(_onMove, TrickleDown.TrickleDown);
            _tree.RegisterCallback(_onSubmit, TrickleDown.TrickleDown);
            _tree.RegisterCallback(_onCancel, TrickleDown.TrickleDown);
            _tree.RegisterCallback(_onPointerDown, TrickleDown.TrickleDown);
        }

        public void Detach()
        {
            if (_tree == null)
            {
                return;
            }

            _tree.UnregisterCallback(_onMove, TrickleDown.TrickleDown);
            _tree.UnregisterCallback(_onSubmit, TrickleDown.TrickleDown);
            _tree.UnregisterCallback(_onCancel, TrickleDown.TrickleDown);
            _tree.UnregisterCallback(_onPointerDown, TrickleDown.TrickleDown);
            _tree = null;
            _lastScrollView = null;
        }

        public void Tick(float unscaledDeltaTime)
        {
            NavigationEvents.BeginFrame();
            var input = Input;
            if (_tree == null || !input.IsCapturing)
            {
                _repeater.Reset();
                IsNavigating = false;
                return;
            }

            if (input.WasPerformed(DebugInputActions.PreviousTab) || input.WasPerformed(DebugInputActions.NextTab) ||
                input.WasPerformed(DebugInputActions.PreviousSection) ||
                input.WasPerformed(DebugInputActions.NextSection))
            {
                IsNavigating = true;
            }

            if (input.WasPerformed(DebugInputActions.Back))
            {
                Back();
            }

            var direction = _repeater.Update(input.ReadValue<Vector2>(DebugInputActions.Navigate), unscaledDeltaTime);
            if (direction != NavigationMoveEvent.Direction.None)
            {
                Move(direction);
            }

            if (input.WasPerformed(DebugInputActions.Submit))
            {
                Submit();
            }

            if (input.WasPerformed(DebugInputActions.Pin))
            {
                IsNavigating = true;
                Focused?.GetFirstAncestorOfType<OptionListView>()?.CyclePinAtCursor();
            }

            var scroll = input.ReadValue<Vector2>(DebugInputActions.Scroll);
            if (scroll.sqrMagnitude > ScrollDeadZoneSqr)
            {
                ScrollBy(scroll, unscaledDeltaTime);
            }

            if (_revealAfterKeyboard)
            {
                // A keyboard arrow / Tab moved the focus through UI Toolkit last frame.
                _revealAfterKeyboard = false;
                ScrollIntoView(Focused);
            }

            KeepFocusValid();
        }

        // ---- Actions ----------------------------------------------------------------------

        private void Move(NavigationMoveEvent.Direction direction)
        {
            IsNavigating = true;
            var focused = Focused;
            if (!IsUsable(focused))
            {
                FocusDefault();
                return;
            }

            // Scrolled away (right stick): start again from what is on screen in that scroll view.
            var scrollView = focused.GetFirstAncestorOfType<ScrollView>();
            if (scrollView != null && !DebugNavigation.IsInViewport(focused) &&
                DebugNavigation.FocusFirst(scrollView.contentContainer))
            {
                ScrollIntoView(Focused);
                return;
            }

            // A dropdown menu (GenericDropdownMenu) moves its highlight on arrow keys only.
            if (IsInDropdownMenu(focused))
            {
                var key = direction switch
                {
                    NavigationMoveEvent.Direction.Up => KeyCode.UpArrow,
                    NavigationMoveEvent.Direction.Down => KeyCode.DownArrow,
                    NavigationMoveEvent.Direction.Left => KeyCode.LeftArrow,
                    _ => KeyCode.RightArrow
                };
                Send(KeyDownEvent.GetPooled('\0', key, EventModifiers.None), focused);
                return;
            }

            // A text field keeps arrow moves for its caret; the gamepad leaves it instead (typing is the keyboard's job).
            if (IsInTextField(focused))
            {
                var next = FindNeighbour(focused, direction);
                if (next != null)
                {
                    next.Focus();
                    ScrollIntoView(Focused);
                }

                return;
            }

            var before = focused.worldBound;
            var consumed = Send(NavigationMoveEvent.GetPooled(direction, EventModifiers.None), focused);

            var now = Focused;
            if (now != null && now != focused && IsWrapAround(direction, before, now.worldBound))
            {
                // UI Toolkit wraps to the other side of the panel at the end; stay (and scroll) instead.
                focused.Focus();
                now = focused;
            }

            if (now == focused && !consumed)
            {
                // UI Toolkit's spatial search misses some targets (e.g. a list right below a row of buttons): look for
                // the nearest navigable element in that direction ourselves.
                var neighbour = FindNeighbour(focused, direction);
                if (neighbour != null)
                {
                    neighbour.Focus();
                    now = Focused;
                }
            }

            if (now != null && now != focused)
            {
                ScrollIntoView(now);
            }
            else if (!consumed && direction is NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Down)
            {
                // Nothing further in that direction among the rows built so far: scroll so a virtualized list builds
                // the next rows (the next press then reaches them).
                StepScroll(focused, direction == NavigationMoveEvent.Direction.Down ? 1f : -1f);
            }
        }

        /// <summary>
        ///     The navigable element nearest to <paramref name="from" /> in <paramref name="direction" /> within the same
        ///     root (the panel frame, or a menu / the PIN pad), on screen. Distance along the direction counts, and the
        ///     sideways offset counts double.
        /// </summary>
        private VisualElement FindNeighbour(VisualElement from, NavigationMoveEvent.Direction direction)
        {
            var shell = _view.Shell;
            VisualElement root = shell != null && shell.Root.Contains(from) ? shell.Root : _tree;
            if (root == null)
            {
                return null;
            }

            _best = null;
            _bestScore = float.MaxValue;
            Search(root, from, from.worldBound, direction);
            var best = _best;
            _best = null;
            return best;
        }

        private VisualElement _best;
        private float _bestScore;

        private void Search(VisualElement element, VisualElement from, Rect origin,
            NavigationMoveEvent.Direction direction)
        {
            if (element.resolvedStyle.display == DisplayStyle.None || element.ClassListContains(UssClasses.Hidden))
            {
                return;
            }

            if (element != from && !element.Contains(from) && !from.Contains(element) &&
                DebugNavigation.IsNavigable(element) && DebugNavigation.IsInViewport(element))
            {
                var score = Score(origin, element.worldBound, direction);
                if (score < _bestScore)
                {
                    _bestScore = score;
                    _best = element;
                }
            }

            var children = element.hierarchy;
            for (var i = 0; i < children.childCount; i++)
            {
                Search(children[i], from, origin, direction);
            }
        }

        /// <summary>Lower is nearer; <see cref="float.MaxValue" /> when <paramref name="to" /> is not in that direction.</summary>
        internal static float Score(Rect from, Rect to, NavigationMoveEvent.Direction direction)
        {
            const float tolerance = 1f;
            float along, side;
            switch (direction)
            {
                case NavigationMoveEvent.Direction.Down:
                    if (to.center.y <= from.center.y + tolerance) return float.MaxValue;
                    along = Mathf.Max(0f, to.yMin - from.yMax);
                    side = Gap(from.xMin, from.xMax, to.xMin, to.xMax);
                    break;
                case NavigationMoveEvent.Direction.Up:
                    if (to.center.y >= from.center.y - tolerance) return float.MaxValue;
                    along = Mathf.Max(0f, from.yMin - to.yMax);
                    side = Gap(from.xMin, from.xMax, to.xMin, to.xMax);
                    break;
                case NavigationMoveEvent.Direction.Right:
                    if (to.center.x <= from.center.x + tolerance) return float.MaxValue;
                    along = Mathf.Max(0f, to.xMin - from.xMax);
                    side = Gap(from.yMin, from.yMax, to.yMin, to.yMax);
                    break;
                case NavigationMoveEvent.Direction.Left:
                    if (to.center.x >= from.center.x - tolerance) return float.MaxValue;
                    along = Mathf.Max(0f, from.xMin - to.xMax);
                    side = Gap(from.yMin, from.yMax, to.yMin, to.yMax);
                    break;
                default:
                    return float.MaxValue;
            }

            return along + side * 2f;
        }

        /// <summary>Distance between two ranges (0 when they overlap).</summary>
        private static float Gap(float aMin, float aMax, float bMin, float bMax)
        {
            if (bMax < aMin)
            {
                return aMin - bMax;
            }

            return bMin > aMax ? bMin - aMax : 0f;
        }

        // TextInputBaseField<T>.ussClassName (TextField, IntegerField, FloatField ...).
        private const string TextFieldClass = "unity-base-text-field";

        private static bool IsInTextField(VisualElement element)
        {
            for (var e = element; e != null; e = e.hierarchy.parent)
            {
                if (e.ClassListContains(TextFieldClass))
                {
                    return true;
                }
            }

            return false;
        }

        private const string DropdownMenuClass = "unity-base-dropdown";

        private static bool IsInDropdownMenu(VisualElement element)
        {
            for (var e = element; e != null; e = e.hierarchy.parent)
            {
                if (e.ClassListContains(DropdownMenuClass))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True if the focus moved against <paramref name="direction" /> (UI Toolkit's wrap-around).</summary>
        internal static bool IsWrapAround(NavigationMoveEvent.Direction direction, Rect from, Rect to)
        {
            const float tolerance = 1f;
            switch (direction)
            {
                case NavigationMoveEvent.Direction.Down: return to.center.y < from.center.y - tolerance;
                case NavigationMoveEvent.Direction.Up: return to.center.y > from.center.y + tolerance;
                case NavigationMoveEvent.Direction.Right: return to.center.x < from.center.x - tolerance;
                case NavigationMoveEvent.Direction.Left: return to.center.x > from.center.x + tolerance;
                default: return false;
            }
        }

        private void Submit()
        {
            IsNavigating = true;
            var focused = Focused;
            if (!IsUsable(focused))
            {
                FocusDefault();
                return;
            }

            Send(NavigationSubmitEvent.GetPooled(EventModifiers.None), focused);
        }

        private void Back()
        {
            IsNavigating = true;
            var focused = Focused;
            var shell = _view.Shell;
            // An open dropdown menu or the PIN pad (outside the panel frame) closes itself on cancel.
            if (focused != null && shell != null && focused != shell.Root && !shell.Root.Contains(focused) &&
                IsUsable(focused))
            {
                Send(NavigationCancelEvent.GetPooled(EventModifiers.None), focused);
                return;
            }

            if (shell != null && shell.IsVisible)
            {
                shell.GoBackOrClose();
            }
        }

        private void ScrollBy(Vector2 value, float deltaTime)
        {
            IsNavigating = true;
            var scrollView = ScrollTarget();
            if (scrollView == null)
            {
                return;
            }

            var offset = scrollView.scrollOffset;
            offset.y -= value.y * _scrollSpeed * deltaTime;
            scrollView.scrollOffset = offset;
        }

        // ---- Focus ------------------------------------------------------------------------

        /// <summary>Moves the focus back onto something visible once it has been lost for a frame (layout settled).</summary>
        private void KeepFocusValid()
        {
            if (!IsNavigating)
            {
                return;
            }

            var focused = Focused;
            if (IsUsable(focused))
            {
                _invalidTicks = 0;
                var sv = focused.GetFirstAncestorOfType<ScrollView>();
                if (sv != null)
                {
                    _lastScrollView = sv;
                }

                return;
            }

            if (++_invalidTicks < 2)
            {
                return;
            }

            _invalidTicks = 0;
            // A virtualized row went away under the focus: stay in the same list.
            if (_lastScrollView != null && DebugNavigation.IsDisplayed(_lastScrollView) &&
                DebugNavigation.FocusFirst(_lastScrollView.contentContainer))
            {
                return;
            }

            FocusDefault();
        }

        private void FocusDefault()
        {
            if (_service.PanelState.IsEntryCodeShown)
            {
                _view.EntryCodeView?.Focus();
                return;
            }

            var shell = _view.Shell;
            if (shell == null || !shell.IsVisible)
            {
                return;
            }

            if (!shell.FocusContent())
            {
                shell.FocusCurrentTab();
            }

            ScrollIntoView(Focused);
        }

        private bool IsUsable(VisualElement element)
        {
            return element != null && _tree != null && element.panel == _tree.panel &&
                   element != _view.Shell?.Root && element.enabledInHierarchy && DebugNavigation.IsDisplayed(element);
        }

        // ---- Scrolling --------------------------------------------------------------------

        /// <summary>Scrolls every scroll view around <paramref name="element" /> so it is visible with a row of margin.</summary>
        private static void ScrollIntoView(VisualElement element)
        {
            if (element == null)
            {
                return;
            }

            var bounds = element.worldBound;
            for (var e = element.hierarchy.parent; e != null; e = e.hierarchy.parent)
            {
                if (e is not ScrollView sv)
                {
                    continue;
                }

                var viewport = sv.contentViewport.worldBound;
                var delta = Vector2.zero;
                if (sv.mode != ScrollViewMode.Horizontal)
                {
                    delta.y = Reveal(bounds.yMin, bounds.yMax, viewport.yMin, viewport.yMax);
                }

                if (sv.mode != ScrollViewMode.Vertical)
                {
                    delta.x = Reveal(bounds.xMin, bounds.xMax, viewport.xMin, viewport.xMax);
                }

                if (delta != Vector2.zero)
                {
                    sv.scrollOffset += delta;
                }
            }
        }

        /// <summary>Offset that brings [min, max] into [viewMin, viewMax], keeping a margin of one element when it fits.</summary>
        internal static float Reveal(float min, float max, float viewMin, float viewMax)
        {
            var size = max - min;
            var view = viewMax - viewMin;
            if (float.IsNaN(size) || float.IsNaN(view) || view <= 0f)
            {
                return 0f;
            }

            var margin = Mathf.Min(Mathf.Max(size, 24f), view * 0.3f);
            if (size + margin * 2f > view)
            {
                margin = Mathf.Max(0f, (view - size) * 0.5f);
            }

            if (min - margin < viewMin)
            {
                return min - margin - viewMin;
            }

            if (max + margin > viewMax)
            {
                return max + margin - viewMax;
            }

            return 0f;
        }

        private void StepScroll(VisualElement focused, float direction)
        {
            var shell = _view.Shell;
            if (shell == null || !shell.Root.Contains(focused) || focused is BaseVerticalCollectionView)
            {
                return; // a list with its own selection (Console) already moved
            }

            var sv = focused.GetFirstAncestorOfType<ScrollView>();
            if (sv == null || sv.mode == ScrollViewMode.Horizontal)
            {
                return;
            }

            var offset = sv.scrollOffset;
            offset.y += direction * Mathf.Max(24f, focused.worldBound.height);
            sv.scrollOffset = offset;
        }

        /// <summary>The vertical scroll view around the focus, or the first scrollable one in the page.</summary>
        private ScrollView ScrollTarget()
        {
            for (var e = Focused; e != null; e = e.hierarchy.parent)
            {
                if (e is ScrollView sv && sv.mode != ScrollViewMode.Horizontal && CanScroll(sv))
                {
                    return sv;
                }
            }

            var shell = _view.Shell;
            if (shell == null || !shell.IsVisible)
            {
                return null;
            }

            return FindScrollable(_service.Navigator.ActivePage?.Content) ??
                   FindScrollable(_service.Navigator.CurrentPage?.Content);
        }

        private static bool CanScroll(ScrollView sv)
        {
            return sv.verticalScroller.highValue > sv.verticalScroller.lowValue && DebugNavigation.IsDisplayed(sv);
        }

        private static ScrollView FindScrollable(VisualElement element)
        {
            if (element == null || element.resolvedStyle.display == DisplayStyle.None ||
                element.ClassListContains(UssClasses.Hidden))
            {
                return null;
            }

            if (element is ScrollView sv && sv.mode != ScrollViewMode.Horizontal && CanScroll(sv))
            {
                return sv;
            }

            var children = element.hierarchy;
            for (var i = 0; i < children.childCount; i++)
            {
                var found = FindScrollable(children[i]);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        // ---- Events -----------------------------------------------------------------------

        private static bool Send(EventBase evt, VisualElement target)
        {
            return NavigationEvents.Send(target, evt);
        }

        private static bool IsOwn(EventBase evt)
        {
            return NavigationEvents.IsOwn(evt);
        }

        private void OnMove(NavigationMoveEvent evt)
        {
            if (IsOwn(evt) || !Input.IsEnabled || evt.direction is NavigationMoveEvent.Direction.None or NavigationMoveEvent.Direction.Next
                    or NavigationMoveEvent.Direction.Previous)
            {
                return;
            }

            // The same gamepad push, seen through the game's "UI" map.
            if (Input.ReadValue<Vector2>(DebugInputActions.Navigate).sqrMagnitude > NavigateActiveSqr)
            {
                Drop(evt);
                return;
            }

            IsNavigating = true;
            _revealAfterKeyboard = true;
        }

        private void OnSubmit(NavigationSubmitEvent evt)
        {
            if (IsOwn(evt) || !Input.IsEnabled)
            {
                return;
            }

            var submit = Input.Find(DebugInputActions.Submit);
            if (submit != null && submit.enabled && submit.IsPressed())
            {
                Drop(evt);
            }
        }

        private void OnCancel(NavigationCancelEvent evt)
        {
            if (IsOwn(evt) || !Input.IsEnabled)
            {
                return;
            }

            // Cancel goes through the Back action only (otherwise Escape / B would go back twice).
            var back = Input.Find(DebugInputActions.Back);
            if (back != null && back.enabled)
            {
                Drop(evt);
            }
        }

        private void Drop(EventBase evt)
        {
            evt.StopImmediatePropagation();
            _tree?.focusController?.IgnoreEvent(evt);
        }
    }
}
