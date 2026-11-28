using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>One display unit in a category (single option or group).</summary>
    internal interface IOptionEntryView
    {
        VisualElement Element { get; }
        void Refresh();
        void UpdatePinState();

        /// <summary>Marks search hits. Visibility is decided by <see cref="OptionListModel" /> (only visible rows are bound).</summary>
        void ApplyHighlight(OptionTreeFilter filter);

        void Dispose();

        // ---- List cursor (keyboard / gamepad) -------------------------------------------

        /// <summary>Number of cursor stops in the entry (1 for an option; a group has one per member, plus Revert).</summary>
        int CursorCount { get; }

        /// <summary>
        ///     The stops are side by side: left / right also move between them when the stop does not use left / right
        ///     itself. Up / down always go through every stop.
        /// </summary>
        bool CursorIsHorizontal { get; }

        /// <summary>Puts the list cursor on stop <paramref name="index" /> (-1 removes it).</summary>
        void SetCursor(int index);

        /// <summary>The element of a cursor stop (to scroll it into view).</summary>
        VisualElement GetCursorElement(int index);

        /// <summary>Left (-1) / right (+1) on a stop. False = not handled.</summary>
        bool NavigateCursor(int index, int direction);

        /// <summary>Submit on a stop. False = not handled.</summary>
        bool SubmitCursor(int index);

        /// <summary>Moves the entry to the next pin color (None → Red → Yellow → Green → Blue → None).</summary>
        void CyclePin();
    }

    /// <summary>USS class of the element under the option list's cursor.</summary>
    internal static class ListCursor
    {
        public const string UssClass = "atsu-list-cursor";
    }

    /// <summary>
    ///     Small round pin button (drawn with USS, no font glyph needed): empty when not pinned, filled with the pin color
    ///     otherwise. Each press moves to the next color.
    /// </summary>
    internal sealed class PinButton : VisualElement
    {
        private PinColor _color;

        public PinButton(Action clicked)
        {
            AddToClassList("atsu-pin");
            var dot = new VisualElement();
            dot.AddToClassList("atsu-pin__dot");
            Add(dot);
            tooltip = DebuggerStrings.Get("options.pin");
            this.AddManipulator(new Clickable(clicked));
            DebugNavigation.MakeFocusStop(this, clicked);
        }

        public void SetColor(PinColor color)
        {
            if (color == _color && ClassListContains("atsu-pin--on") == (color != PinColor.None))
            {
                return;
            }

            if (_color != PinColor.None)
            {
                RemoveFromClassList("atsu-pin--" + PinColors.Key(_color));
            }

            _color = color;
            EnableInClassList("atsu-pin--on", color != PinColor.None);
            if (color != PinColor.None)
            {
                AddToClassList("atsu-pin--" + PinColors.Key(color));
            }
        }
    }

    /// <summary>Row for a single option. Also used (compact) for group members.</summary>
    internal sealed class OptionRow : VisualElement, IOptionEntryView
    {
        private readonly VisualElement _element;
        private readonly PinButton _pin;
        private readonly OptionRegistry _registry;
        private readonly OptionView _view;
        private bool _hasCursor;
        private bool _refreshFailed;

        /// <param name="compact">Group member layout (no pin button / description).</param>
        public OptionRow(OptionDefinition definition, OptionGroup group, OptionRegistry registry,
            OptionViewRegistry views,
            bool compact, OptionPlacement placement = OptionPlacement.Panel)
        {
            _registry = registry;
            Context = new OptionContext(definition, group, placement);
            EnableInClassList("atsu-option--pinned", placement == OptionPlacement.Pinned && !compact);
            AddToClassList("atsu-option");
            EnableInClassList("atsu-option--compact", compact);

            VisualElement element;
            try
            {
                _view = views.Create(definition);
                element = _view.CreateElement(Context) ?? new VisualElement();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                _view = null;
                element = DebugPage.CreateErrorElement(DebuggerStrings.Format("error.option", definition.Name), e);
            }

            var main = new VisualElement();
            main.AddToClassList("atsu-option__main");
            Add(main);

            if (_view == null || _view.ShowLabel)
            {
                var label = new Label(definition.Name);
                label.AddToClassList("atsu-option__label");
                main.Add(label);
                AddToClassList("atsu-option--labeled");
            }

            element.AddToClassList("atsu-option__control");
            main.Add(element);
            _element = element;

            if (!compact && placement == OptionPlacement.Panel)
            {
                _pin = new PinButton(CyclePin);
                main.Add(_pin);
                if (!string.IsNullOrEmpty(definition.Description))
                {
                    var description = new Label(definition.Description);
                    description.AddToClassList("atsu-option__description");
                    Add(description);
                }
            }

            definition.ValueChanged += OnValueChanged;
            UpdatePinState();
            Refresh();
        }

        public OptionContext Context { get; }
        public VisualElement Element => this;

        public int CursorCount => 1;
        public bool CursorIsHorizontal => false;

        public void SetCursor(int index)
        {
            var has = index == 0;
            EnableInClassList(ListCursor.UssClass, has);
            if (has == _hasCursor)
            {
                return;
            }

            _hasCursor = has;
            Guard(() =>
            {
                _view?.OnCursorChanged(Context, _element, has);
                return true;
            });
        }

        public VisualElement GetCursorElement(int index)
        {
            return this;
        }

        public bool NavigateCursor(int index, int direction)
        {
            return _view != null && Guard(() => _view.OnNavigate(Context, _element, direction));
        }

        public bool SubmitCursor(int index)
        {
            return _view != null && Guard(() => _view.OnSubmit(Context, _element));
        }

        /// <summary>A failing custom view must not break navigation (logged, treated as handled).</summary>
        private static bool Guard(Func<bool> action)
        {
            try
            {
                return action();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return true;
            }
        }

        public void Refresh()
        {
            EnableInClassList("atsu-option--pending", Context.IsPending);
            if (_view == null || _refreshFailed)
            {
                return;
            }

            if (Context.Definition.Kind == OptionKind.Property && !Context.Definition.CanRead)
            {
                return;
            }

            try
            {
                _view.Refresh(Context);
            }
            catch (Exception e)
            {
                _refreshFailed = true; // log once, then stop polling this row
                Debug.LogException(e);
            }
        }

        public void UpdatePinState()
        {
            _pin?.SetColor(_registry.GetPinColor(Context.Definition));
        }

        public void ApplyHighlight(OptionTreeFilter filter)
        {
            EnableInClassList("atsu-option--hit",
                filter.IsActive && filter.HighlightHits && filter.IsHit(Context.Definition));
        }

        public void Dispose()
        {
            Context.Definition.ValueChanged -= OnValueChanged;
            try
            {
                _view?.Dispose();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void OnValueChanged(OptionDefinition _)
        {
            // Rows stay cached (and subscribed) while their page is hidden or scrolled away; those are refreshed when
            // they are bound / shown again, so skip them here (games may notify every frame).
            if (IsDisplayed())
            {
                Refresh();
            }
        }

        private bool IsDisplayed()
        {
            if (panel == null)
            {
                return false;
            }

            for (VisualElement e = this; e != null; e = e.hierarchy.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.ClassListContains(UssClasses.Hidden))
                {
                    return false;
                }
            }

            return true;
        }

        public void CyclePin()
        {
            _registry.CyclePin(Context.Definition);
        }
    }

    /// <summary>Row for an <see cref="OptionGroup" />: header (label, pending state, pin) + member controls.</summary>
    internal sealed class OptionGroupRow : VisualElement, IOptionEntryView
    {
        private readonly OptionGroup _group;
        private readonly VisualElement _members;
        private readonly VisualElement _pendingBadge;
        private readonly PinButton _pin;

        private readonly OptionPlacement _placement;
        private readonly OptionRegistry _registry;
        private readonly List<OptionRow> _rows = new();
        private readonly Button _revert;
        private readonly Label _title;
        private readonly OptionViewRegistry _views;

        public OptionGroupRow(OptionGroup group, OptionRegistry registry, OptionViewRegistry views,
            OptionPlacement placement = OptionPlacement.Panel)
        {
            _group = group;
            _registry = registry;
            _views = views;
            _placement = placement;
            AddToClassList("atsu-option-group");
            EnableInClassList("atsu-option-group--pinned", placement == OptionPlacement.Pinned);

            var header = new VisualElement();
            header.AddToClassList("atsu-option-group__header");
            _title = new Label(group.Label);
            _title.AddToClassList("atsu-option-group__title");
            header.Add(_title);

            _pendingBadge = new VisualElement();
            _pendingBadge.AddToClassList("atsu-option-group__pending");
            var pendingLabel = new Label(DebuggerStrings.Get("options.pending"));
            _pendingBadge.Add(pendingLabel);
            _revert = new Button(group.DiscardPending) { text = DebuggerStrings.Get("options.revert") };
            _revert.AddToClassList("atsu-button");
            _revert.AddToClassList("atsu-button--small");
            _pendingBadge.Add(_revert);
            header.Add(_pendingBadge);

            if (placement == OptionPlacement.Panel)
            {
                _pin = new PinButton(CyclePin);
                header.Add(_pin);
            }

            Add(header);

            _members = new VisualElement();
            _members.AddToClassList("atsu-option-group__members");
            Add(_members);

            group.MembersChanged += OnMembersChanged;
            group.PendingChanged += OnPendingChanged;
            BuildMembers();
            UpdatePinState();
            Refresh();
        }

        public VisualElement Element => this;

        /// <summary>Each member, then Revert (while there are pending changes; last, so members keep their index).</summary>
        public int CursorCount => _rows.Count + (_group.HasPendingChanges ? 1 : 0);
        public bool CursorIsHorizontal => _group.Layout != OptionGroupLayout.Vertical;

        public void SetCursor(int index)
        {
            _revert.RemoveFromClassList(ListCursor.UssClass);
            for (var i = 0; i < _rows.Count; i++)
            {
                _rows[i].SetCursor(i == index ? 0 : -1);
            }

            if (index == _rows.Count && _group.HasPendingChanges)
            {
                _revert.AddToClassList(ListCursor.UssClass);
            }
        }

        public VisualElement GetCursorElement(int index)
        {
            if (index >= 0 && index < _rows.Count)
            {
                return _rows[index];
            }

            return index == _rows.Count ? _revert : this;
        }

        public bool NavigateCursor(int index, int direction)
        {
            return index >= 0 && index < _rows.Count && _rows[index].NavigateCursor(0, direction);
        }

        public bool SubmitCursor(int index)
        {
            if (index >= 0 && index < _rows.Count)
            {
                return _rows[index].SubmitCursor(0);
            }

            if (index == _rows.Count && _group.HasPendingChanges)
            {
                _group.DiscardPending();
                return true;
            }

            return false;
        }

        public void Refresh()
        {
            _pendingBadge.EnableInClassList(UssClasses.Hidden, !_group.HasPendingChanges);
            EnableInClassList("atsu-option-group--pending", _group.HasPendingChanges);
            foreach (var r in _rows)
            {
                r.Refresh();
            }
        }

        public void UpdatePinState()
        {
            _pin?.SetColor(_group.Members.Count > 0 ? _registry.GetPinColor(_group.Members[0]) : PinColor.None);
        }

        public void ApplyHighlight(OptionTreeFilter filter)
        {
            foreach (var r in _rows)
            {
                r.ApplyHighlight(filter);
            }
        }

        public void Dispose()
        {
            _group.MembersChanged -= OnMembersChanged;
            _group.PendingChanged -= OnPendingChanged;
            foreach (var r in _rows)
            {
                r.Dispose();
            }

            _rows.Clear();
        }

        public void CyclePin()
        {
            if (_group.Members.Count > 0)
            {
                _registry.CyclePin(_group.Members[0]);
            }
        }

        private void BuildMembers()
        {
            foreach (var r in _rows)
            {
                r.Dispose();
            }

            _rows.Clear();
            _members.Clear();
            _members.EnableInClassList("atsu-option-group__members--vertical",
                _group.Layout == OptionGroupLayout.Vertical);
            _title.text = _group.Label;

            foreach (var m in _group.Members)
            {
                var row = new OptionRow(m, _group, _registry, _views, true, _placement);
                _rows.Add(row);
                _members.Add(row);
            }
        }

        private void OnMembersChanged(OptionGroup _)
        {
            BuildMembers();
        }

        private void OnPendingChanged(OptionGroup _)
        {
            Refresh();
        }
    }
}