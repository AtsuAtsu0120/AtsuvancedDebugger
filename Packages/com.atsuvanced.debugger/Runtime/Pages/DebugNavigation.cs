using System;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger
{
    /// <summary>
    ///     Keyboard / gamepad navigation helpers for pages. Standard controls (Button, Toggle, Slider, fields ...) are
    ///     navigable already; use <see cref="MakeFocusStop" /> for clickable elements that are not controls (list rows,
    ///     headers), so a gamepad can reach and press them.
    /// </summary>
    public static class DebugNavigation
    {
        /// <summary>
        ///     Makes <paramref name="element" /> reachable with navigation (focusable, styled with
        ///     <see cref="UssClasses.FocusStop" /> when focused) and calls <paramref name="onSubmit" /> when it is pressed
        ///     (gamepad South / Enter). Add a <c>Clickable</c> yourself for pointer clicks.
        /// </summary>
        public static void MakeFocusStop(VisualElement element, Action onSubmit)
        {
            if (element == null)
            {
                throw new ArgumentNullException(nameof(element));
            }

            element.focusable = true;
            element.tabIndex = 0;
            element.AddToClassList(UssClasses.FocusStop);
            if (onSubmit == null)
            {
                return;
            }

            element.RegisterCallback<NavigationSubmitEvent>(e =>
            {
                if (e.target != element)
                {
                    return;
                }

                onSubmit();
                e.StopPropagation();
            });
        }

        /// <summary>
        ///     True if navigation can move the focus to <paramref name="element" />: focusable, enabled, displayed and visible.
        /// </summary>
        public static bool IsNavigable(VisualElement element)
        {
            return element != null && element.focusable && element.canGrabFocus && element.tabIndex >= 0 &&
                   element.enabledInHierarchy && IsDisplayed(element);
        }

        /// <summary>True if the element and its ancestors are displayed and visible (layout-wise, not clipping).</summary>
        public static bool IsDisplayed(VisualElement element)
        {
            if (element == null || element.panel == null)
            {
                return false;
            }

            for (var e = element; e != null; e = e.hierarchy.parent)
            {
                if (e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.visibility == Visibility.Hidden ||
                    e.ClassListContains(UssClasses.Hidden))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        ///     Focuses the first navigable element inside <paramref name="container" /> (in tree order) that is on screen,
        ///     i.e. not scrolled out of a scroll view. False when there is none.
        /// </summary>
        public static bool FocusFirst(VisualElement container)
        {
            if (container == null || !IsDisplayed(container))
            {
                return false;
            }

            var target = FindFirst(container);
            if (target == null)
            {
                return false;
            }

            target.Focus();
            return true;
        }

        /// <summary>True if <paramref name="element" /> is inside the visible area of every scroll view around it.</summary>
        public static bool IsInViewport(VisualElement element)
        {
            if (element == null || element.panel == null)
            {
                return false;
            }

            var bounds = element.worldBound;
            for (var e = element.hierarchy.parent; e != null; e = e.hierarchy.parent)
            {
                if (e is ScrollView sv && !sv.contentViewport.worldBound.Overlaps(bounds))
                {
                    return false;
                }
            }

            return true;
        }

        private static VisualElement FindFirst(VisualElement element)
        {
            if (element.resolvedStyle.display == DisplayStyle.None || element.ClassListContains(UssClasses.Hidden) ||
                !element.enabledInHierarchy)
            {
                return null;
            }

            if (element.focusable && element.canGrabFocus && element.tabIndex >= 0 &&
                element.resolvedStyle.visibility != Visibility.Hidden && IsInViewport(element))
            {
                return element;
            }

            var children = element.hierarchy;
            for (var i = 0; i < children.childCount; i++)
            {
                var found = FindFirst(children[i]);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
