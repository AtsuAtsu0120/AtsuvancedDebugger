using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     The option list used by the built-in pages: the options of one category in tree shape (level 3+ as collapsible
    ///     headers,
    ///     one open branch at a time), virtualized so thousands of options stay cheap. Row views are created the first time
    ///     they
    ///     scroll into view and cached; only rows on screen are polled for value changes.
    ///     <para>
    ///         Use it to show options inside a custom page. Drive it from the page lifecycle: <see cref="Attach" /> in
    ///         <c>OnShow</c>,
    ///         <see cref="Detach" /> in <c>OnHide</c>, <see cref="Tick" /> in <c>OnUpdate</c> and <see cref="Dispose" /> in
    ///         <c>OnDispose</c>.
    ///     </para>
    /// </summary>
    public sealed class OptionListView : VisualElement
    {
        private const float PollInterval = 0.3f;
        private const string SlotClass = "atsu-options__slot";
        private const float IndentPerDepth = 14f;
        private readonly HashSet<IOptionEntryView> _bound = new();
        private readonly Label _empty;
        private readonly Dictionary<object, IOptionEntryView> _entryViews = new();
        private readonly Dictionary<CategoryNode, CategoryHeader> _headers = new();
        private readonly ListView _list;

        private readonly OptionRegistry _registry;
        private readonly Dictionary<VisualElement, int> _slotIndex = new();
        private readonly OptionViewRegistry _views;
        private CategoryHeader _cursorHeader;
        private int _cursorItem;
        private object _cursorKey;
        private int _cursorRow = -1;
        private IOptionEntryView _cursorView;
        private bool _dirty = true;
        private bool _hasFocus;
        private bool _showCursor;
        private int _filterVersion = -1;
        private float _pollTimer;

        /// <param name="debugger">The debugger whose options (and option views) are shown (usually <c>Debugger</c> of the page).</param>
        /// <param name="categoryPath">Category at the root of the list (e.g. "Player/Status"); "" = every category.</param>
        /// <param name="directOptionsOnly">Only the options placed directly in the category (no sub-categories).</param>
        /// <param name="emptyText">Text shown when nothing is listed (null = the built-in text).</param>
        public OptionListView(IDebugService debugger, string categoryPath = "", bool directOptionsOnly = false,
            string emptyText = null)
            : this((debugger ?? throw new ArgumentNullException(nameof(debugger))).Options, debugger.OptionViews,
                new OptionListModel(debugger.Options, categoryPath, directOptionsOnly),
                emptyText ?? DebuggerStrings.Get("options.emptySection"))
        {
        }

        internal OptionListView(OptionRegistry registry, OptionViewRegistry views, OptionListModel model,
            string emptyText)
        {
            _registry = registry;
            _views = views;
            Model = model;
            AddToClassList("atsu-option-list");

            _list = new ListView
            {
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                selectionType = SelectionType.None,
                itemsSource = model.Rows,
                makeItem = MakeSlot,
                bindItem = BindSlot,
                unbindItem = UnbindSlot
            };
            _list.AddToClassList("atsu-option-list__list");
            Add(_list);

            // The list is a single focus stop (a ListView keeps the focus for itself): a row cursor moves inside it.
            RegisterCallback<NavigationMoveEvent>(OnNavigationMove, TrickleDown.TrickleDown);
            RegisterCallback<NavigationSubmitEvent>(OnNavigationSubmit, TrickleDown.TrickleDown);
            _list.RegisterCallback<FocusInEvent>(OnListFocusIn);
            _list.RegisterCallback<FocusOutEvent>(OnListFocusOut);
            RegisterCallback<PointerDownEvent>(_ =>
            {
                _showCursor = false;
                ApplyCursor();
            }, TrickleDown.TrickleDown);

            _empty = new Label(emptyText);
            _empty.AddToClassList("atsu-empty");
            Add(_empty);
        }

        internal OptionListModel Model { get; }

        /// <summary>Number of entry rows currently in the visual tree (diagnostics / tests).</summary>
        internal int BoundRowCount => _bound.Count;

        /// <summary>Category at the root of the list ("" = every category).</summary>
        public string CategoryPath => Model.RootPath;

        /// <summary>True if only the options placed directly in <see cref="CategoryPath" /> are listed.</summary>
        public bool DirectOptionsOnly => Model.EntriesOnly;

        /// <summary>The active filter (<see cref="OptionTreeFilter.None" /> when nothing is filtered).</summary>
        public OptionTreeFilter Filter => Model.Filter;

        /// <summary>
        ///     Path of the open category branch (its ancestors are open too), or null when every branch is closed.
        ///     Save it with <see cref="OpenCategoryChanged" /> and restore it after creating the list to keep the branch across
        ///     launches.
        /// </summary>
        public string OpenCategoryPath
        {
            get => Model.OpenPath;
            set
            {
                Model.SetOpenPath(value);
                _dirty = true;
            }
        }

        /// <summary>Raised when the user opens or closes a category branch.</summary>
        public event Action OpenCategoryChanged
        {
            add => Model.OpenPathChanged += value;
            remove => Model.OpenPathChanged -= value;
        }

        /// <summary>Starts following registry changes (options / categories added or removed). Call when the list becomes visible.</summary>
        public void Attach()
        {
            _registry.OptionAdded += OnOptionAdded;
            _registry.OptionRemoved += OnOptionRemoved;
            _registry.CategoryAdded += OnCategoryAdded;
            _registry.CategoryRemoved += OnCategoryRemoved;
            _registry.GroupRemoved += OnGroupRemoved;
            _registry.PinChanged += OnPinChanged;
            _registry.CategoriesReordered += OnCategoriesReordered;
            PruneStaleViews();
            Rebuild();
        }

        /// <summary>Stops following registry changes. Call when the list is hidden.</summary>
        public void Detach()
        {
            _registry.OptionAdded -= OnOptionAdded;
            _registry.OptionRemoved -= OnOptionRemoved;
            _registry.CategoryAdded -= OnCategoryAdded;
            _registry.CategoryRemoved -= OnCategoryRemoved;
            _registry.GroupRemoved -= OnGroupRemoved;
            _registry.PinChanged -= OnPinChanged;
            _registry.CategoriesReordered -= OnCategoriesReordered;
        }

        /// <summary>Applies pending changes and refreshes the values of the rows on screen. Call every frame while visible.</summary>
        public void Tick(float unscaledDeltaTime)
        {
            if (_dirty)
            {
                Rebuild();
            }

            _pollTimer -= unscaledDeltaTime;
            if (_pollTimer > 0f)
            {
                return;
            }

            _pollTimer = PollInterval;
            foreach (var v in _bound)
            {
                v.Refresh();
            }
        }

        /// <summary>
        ///     Shows only the options matching <paramref name="filter" /> (e.g. <see cref="OptionRegistry.CreateFilter" /> for a
        ///     search,
        ///     <see cref="OptionTreeFilter.ForOptions" /> for a fixed set); matching branches are expanded. Null clears the
        ///     filter.
        /// </summary>
        public void SetFilter(OptionTreeFilter filter, bool scrollToTop = true)
        {
            Model.SetFilter(filter);
            _filterVersion = _registry.Version;
            Rebuild();
            if (scrollToTop)
            {
                _list.ScrollToItem(0);
            }
        }

        /// <summary>
        ///     Detaches and disposes every row view (custom <see cref="OptionView" />s receive Dispose). Call from
        ///     <c>OnDispose</c>.
        /// </summary>
        public void Dispose()
        {
            Detach();
            foreach (var v in _entryViews.Values)
            {
                v.Dispose();
            }

            _entryViews.Clear();
            _headers.Clear();
            _bound.Clear();
        }

        private void Rebuild()
        {
            _dirty = false;
            if (Model.Filter.IsActive && _filterVersion != _registry.Version)
            {
                Model.SetFilter(Model.Filter.Recreate(_registry));
                _filterVersion = _registry.Version;
            }
            else
            {
                Model.Refresh();
            }

            _list.RefreshItems();
            RestoreCursor();
            var none = Model.Rows.Count == 0;
            _empty.EnableInClassList(UssClasses.Hidden, !none);
            _list.EnableInClassList(UssClasses.Hidden, none);
        }

        // ---- Slots ------------------------------------------------------------------------

        private static VisualElement MakeSlot()
        {
            var slot = new VisualElement();
            slot.AddToClassList(SlotClass);
            return slot;
        }

        private void BindSlot(VisualElement slot, int index)
        {
            var row = Model.Rows[index];
            slot.style.paddingLeft = row.Depth * IndentPerDepth;

            VisualElement element;
            if (row.Kind == OptionListModel.RowKind.Category)
            {
                var header = GetHeader(row.Node);
                header.Update(row.Node, Model.IsExpanded(row.Node));
                element = header;
            }
            else
            {
                var view = GetEntryView(row);
                view.ApplyHighlight(Model.Filter);
                // Pins may have changed while the list was detached (panel closed).
                view.UpdatePinState();
                view.Refresh();
                _bound.Add(view);
                element = view.Element;
            }

            slot.userData = element;
            slot.Add(element);
            _slotIndex[slot] = index;
            if (index == _cursorRow)
            {
                ApplyCursor();
            }
        }

        private void UnbindSlot(VisualElement slot, int index)
        {
            if (slot.userData is VisualElement element && element.parent == slot)
            {
                element.RemoveFromHierarchy();
                if (element is IOptionEntryView view)
                {
                    _bound.Remove(view);
                }
            }

            slot.userData = null;
            _slotIndex.Remove(slot);
        }

        private CategoryHeader GetHeader(CategoryNode node)
        {
            if (_headers.TryGetValue(node, out var header))
            {
                return header;
            }

            header = new CategoryHeader(() => ToggleCategory(node));
            _headers.Add(node, header);
            return header;
        }

        private IOptionEntryView GetEntryView(OptionListModel.Row row)
        {
            var key = row.Key;
            if (_entryViews.TryGetValue(key, out var view))
            {
                return view;
            }

            view = row.Entry.IsGroup
                ? new OptionGroupRow(row.Entry.Group, _registry, _views)
                : new OptionRow(row.Entry.Option, null, _registry, _views, false);
            _entryViews.Add(key, view);
            return view;
        }

        private void ToggleCategory(CategoryNode node)
        {
            Model.Toggle(node);
            _list.RefreshItems();
            RestoreCursor();
        }

        // ---- Row cursor (keyboard / gamepad) ------------------------------------------------

        /// <summary>Moves the option under the cursor to the next pin color (gamepad North). False when there is none.</summary>
        internal bool CyclePinAtCursor()
        {
            if (!_hasFocus || !IsValidRow(_cursorRow) || Model.Rows[_cursorRow].Kind == OptionListModel.RowKind.Category)
            {
                return false;
            }

            GetEntryView(Model.Rows[_cursorRow]).CyclePin();
            return true;
        }

        /// <summary>
        ///     True for the list's own focus target: the ListView reports itself as focused, but the events target an inner
        ///     element of it. Events aimed at a row's control (inside a slot) are not.
        /// </summary>
        private bool IsListFocusTarget(IEventHandler target)
        {
            for (var e = target as VisualElement; e != null; e = e.hierarchy.parent)
            {
                if (e == _list)
                {
                    return true;
                }

                if (e.ClassListContains(SlotClass))
                {
                    return false;
                }
            }

            return false;
        }

        private bool IsValidRow(int index)
        {
            return index >= 0 && index < Model.Rows.Count;
        }

        private void OnListFocusIn(FocusInEvent evt)
        {
            // Any element of the list: a row control the focus returns to (e.g. after a dropdown menu) is held by the list.
            if (evt.target is not VisualElement target || (target != _list && !_list.Contains(target)))
            {
                return;
            }

            _hasFocus = true;
            // Reached by navigation: show the cursor right away. Clicked or focused from code: on the first key press.
            if (evt.direction != FocusChangeDirection.unspecified && evt.direction != FocusChangeDirection.none)
            {
                _showCursor = true;
            }

            if (!IsValidRow(_cursorRow) || !IsRowOnScreen(_cursorRow))
            {
                SetCursor(FirstRowOnScreen(), 0, false);
            }

            ApplyCursor();
        }

        private void OnListFocusOut(FocusOutEvent evt)
        {
            // Moving between the list's own elements keeps the focus in the list.
            if (evt.relatedTarget is VisualElement next && (next == _list || _list.Contains(next)))
            {
                return;
            }

            _hasFocus = false;
            ApplyCursor();
        }

        private void OnNavigationMove(NavigationMoveEvent evt)
        {
            if (!IsListFocusTarget(evt.target) || Model.Rows.Count == 0)
            {
                return;
            }

            if (!_showCursor)
            {
                _showCursor = true;
                if (!IsValidRow(_cursorRow) || !IsRowOnScreen(_cursorRow))
                {
                    SetCursor(FirstRowOnScreen(), 0, false);
                }

                ApplyCursor();
                Consume(evt);
                return;
            }

            // Scrolled away with the right stick: continue from what is on screen.
            if (evt.direction != NavigationMoveEvent.Direction.Next &&
                evt.direction != NavigationMoveEvent.Direction.Previous && IsValidRow(_cursorRow) &&
                !IsRowOnScreen(_cursorRow))
            {
                SetCursor(FirstRowOnScreen(), 0, false);
                Consume(evt);
                return;
            }

            var handled = evt.direction switch
            {
                NavigationMoveEvent.Direction.Up => MoveCursor(-1),
                NavigationMoveEvent.Direction.Down => MoveCursor(1),
                NavigationMoveEvent.Direction.Left => NavigateCursor(-1),
                NavigationMoveEvent.Direction.Right => NavigateCursor(1),
                _ => false
            };

            // Not handled (first / last row, nothing to adjust): the focus leaves the list the normal way.
            if (handled)
            {
                Consume(evt);
            }
        }

        private void OnNavigationSubmit(NavigationSubmitEvent evt)
        {
            if (!IsListFocusTarget(evt.target) || !IsValidRow(_cursorRow))
            {
                return;
            }

            if (!_showCursor || !IsRowOnScreen(_cursorRow))
            {
                _showCursor = true;
                if (!IsRowOnScreen(_cursorRow))
                {
                    SetCursor(FirstRowOnScreen(), 0, false);
                }

                ApplyCursor();
                Consume(evt);
                return;
            }

            var row = Model.Rows[_cursorRow];
            if (row.Kind == OptionListModel.RowKind.Category)
            {
                ToggleCategory(row.Node);
            }
            else
            {
                GetEntryView(row).SubmitCursor(_cursorItem);
            }

            Consume(evt);
        }

        private void Consume(EventBase evt)
        {
            evt.StopPropagation();
            focusController?.IgnoreEvent(evt);
        }

        /// <summary>Up / down: through the stops of the current entry first, then to the next row.</summary>
        private bool MoveCursor(int direction)
        {
            if (!IsValidRow(_cursorRow))
            {
                SetCursor(FirstRowOnScreen(), 0, true);
                return true;
            }

            var row = Model.Rows[_cursorRow];
            if (row.Kind == OptionListModel.RowKind.Entry)
            {
                var count = GetEntryView(row).CursorCount;
                var item = _cursorItem + direction;
                if (item >= 0 && item < count)
                {
                    SetCursor(_cursorRow, item, true);
                    return true;
                }
            }

            var next = _cursorRow + direction;
            if (!IsValidRow(next))
            {
                return false;
            }

            var nextRow = Model.Rows[next];
            var nextItem = direction < 0 && nextRow.Kind == OptionListModel.RowKind.Entry
                ? Math.Max(0, GetEntryView(nextRow).CursorCount - 1)
                : 0;
            SetCursor(next, nextItem, true);
            return true;
        }

        /// <summary>Left / right: open / close a category, or hand it to the row's view.</summary>
        private bool NavigateCursor(int direction)
        {
            if (!IsValidRow(_cursorRow))
            {
                return false;
            }

            var row = Model.Rows[_cursorRow];
            if (row.Kind == OptionListModel.RowKind.Category)
            {
                var expanded = Model.IsExpanded(row.Node);
                if (expanded == direction > 0)
                {
                    return false;
                }

                ToggleCategory(row.Node);
                return true;
            }

            var view = GetEntryView(row);
            if (view.NavigateCursor(_cursorItem, direction))
            {
                return true;
            }

            // Side-by-side stops (a horizontal group): move to the neighbour.
            var item = _cursorItem + direction;
            if (!view.CursorIsHorizontal || item < 0 || item >= view.CursorCount)
            {
                return false;
            }

            SetCursor(_cursorRow, item, false);
            return true;
        }

        private void SetCursor(int rowIndex, int item, bool scroll)
        {
            _cursorRow = IsValidRow(rowIndex) ? rowIndex : -1;
            _cursorItem = Math.Max(0, item);
            _cursorKey = _cursorRow >= 0 ? KeyOf(Model.Rows[_cursorRow]) : null;
            ApplyCursor();
            if (scroll && _cursorRow >= 0)
            {
                _list.ScrollToItem(_cursorRow);
            }
        }

        private static object KeyOf(OptionListModel.Row row)
        {
            return row.Kind == OptionListModel.RowKind.Category ? row.Node : row.Key;
        }

        /// <summary>After the rows changed: keep the cursor on the same option / category if it is still listed.</summary>
        private void RestoreCursor()
        {
            if (_cursorKey == null)
            {
                return;
            }

            var rows = Model.Rows;
            if (!IsValidRow(_cursorRow) || !Equals(KeyOf(rows[_cursorRow]), _cursorKey))
            {
                var found = -1;
                for (var i = 0; i < rows.Count; i++)
                {
                    if (Equals(KeyOf(rows[i]), _cursorKey))
                    {
                        found = i;
                        break;
                    }
                }

                _cursorRow = found >= 0 ? found : Math.Min(_cursorRow, rows.Count - 1);
                if (_cursorRow >= 0 && found < 0)
                {
                    _cursorKey = KeyOf(rows[_cursorRow]);
                    _cursorItem = 0;
                }
            }

            ApplyCursor();
        }

        /// <summary>Highlights the stop under the cursor (only while the list has the focus and the cursor is shown).</summary>
        private void ApplyCursor()
        {
            _cursorView?.SetCursor(-1);
            _cursorView = null;
            _cursorHeader?.RemoveFromClassList(ListCursor.UssClass);
            _cursorHeader = null;
            if (!_hasFocus || !_showCursor || !IsValidRow(_cursorRow))
            {
                return;
            }

            var row = Model.Rows[_cursorRow];
            if (row.Kind == OptionListModel.RowKind.Category)
            {
                _cursorHeader = GetHeader(row.Node);
                _cursorHeader.AddToClassList(ListCursor.UssClass);
                return;
            }

            _cursorView = GetEntryView(row);
            _cursorItem = Math.Min(_cursorItem, Math.Max(0, _cursorView.CursorCount - 1));
            _cursorView.SetCursor(_cursorItem);
        }

        private bool IsRowOnScreen(int index)
        {
            var viewport = _list.Q<ScrollView>().contentViewport.worldBound;
            foreach (var pair in _slotIndex)
            {
                if (pair.Value == index)
                {
                    var bounds = pair.Key.worldBound;
                    return bounds.yMax > viewport.yMin + 1f && bounds.yMin < viewport.yMax - 1f;
                }
            }

            return false;
        }

        /// <summary>The first row whose slot is (at least partly) inside the viewport, or 0.</summary>
        private int FirstRowOnScreen()
        {
            var viewport = _list.Q<ScrollView>().contentViewport.worldBound;
            var best = int.MaxValue;
            foreach (var pair in _slotIndex)
            {
                var bounds = pair.Key.worldBound;
                if (pair.Value < best && bounds.yMax > viewport.yMin + 1f && bounds.yMin < viewport.yMax - 1f)
                {
                    best = pair.Value;
                }
            }

            return best == int.MaxValue ? (Model.Rows.Count > 0 ? 0 : -1) : best;
        }

        // ---- Registry events --------------------------------------------------------------

        private void OnOptionAdded(OptionDefinition _)
        {
            _dirty = true;
        }

        private void OnCategoryAdded(CategoryNode _)
        {
            _dirty = true;
        }

        private void OnCategoriesReordered(CategoryNode _)
        {
            _dirty = true;
        }

        private void OnOptionRemoved(OptionDefinition o)
        {
            DisposeView(o);
            _dirty = true;
        }

        private void OnGroupRemoved(OptionGroup g)
        {
            DisposeView(g);
            _dirty = true;
        }

        private void OnCategoryRemoved(CategoryNode n)
        {
            _headers.Remove(n);
            _dirty = true;
        }

        private void OnPinChanged(OptionDefinition o, PinColor color)
        {
            var group = _registry.GetGroup(o);
            if (_entryViews.TryGetValue(group != null ? group : o, out var view))
            {
                view.UpdatePinState();
            }
        }

        private void DisposeView(object key)
        {
            if (!_entryViews.TryGetValue(key, out var view))
            {
                return;
            }

            _bound.Remove(view);
            view.Element.RemoveFromHierarchy();
            view.Dispose();
            _entryViews.Remove(key);
        }

        private void PruneStaleViews()
        {
            var stale = new List<object>();
            foreach (var key in _entryViews.Keys)
            {
                var alive = key is OptionDefinition o
                    ? _registry.GetCategory(o) != null && _registry.GetGroup(o) == null
                    : key is OptionGroup g && g.Members.Count > 0 && g.Category.FindGroup(g.Key) == g;
                if (!alive)
                {
                    stale.Add(key);
                }
            }

            foreach (var key in stale)
            {
                DisposeView(key);
            }

            var staleNodes = new List<CategoryNode>();
            foreach (var node in _headers.Keys)
            {
                if (_registry.FindCategory(node.Path) != node)
                {
                    staleNodes.Add(node);
                }
            }

            foreach (var node in staleNodes)
            {
                _headers.Remove(node);
            }
        }

        /// <summary>Clickable category row (arrow, name, option count).</summary>
        private sealed class CategoryHeader : VisualElement
        {
            private readonly Label _arrow;
            private readonly Label _count;
            private readonly Label _name;

            public CategoryHeader(Action toggle)
            {
                AddToClassList("atsu-category-header");
                _arrow = new Label();
                _arrow.AddToClassList("atsu-category-header__arrow");
                _name = new Label();
                _name.AddToClassList("atsu-category-header__name");
                _count = new Label();
                _count.AddToClassList("atsu-category-header__count");
                Add(_arrow);
                Add(_name);
                Add(_count);
                this.AddManipulator(new Clickable(toggle));
                DebugNavigation.MakeFocusStop(this, toggle);
            }

            public void Update(CategoryNode node, bool expanded)
            {
                _arrow.text = expanded ? "▾" : "▸";
                _name.text = node.Name;
                _count.text = node.TotalOptionCount.ToString();
                EnableInClassList("atsu-category-header--expanded", expanded);
            }
        }
    }
}