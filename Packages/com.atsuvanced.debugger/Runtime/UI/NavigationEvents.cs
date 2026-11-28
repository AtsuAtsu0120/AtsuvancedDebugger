using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     Navigation events the debugger sends itself (from its Navigate / Submit / Back actions, or forwarded to a row's
    ///     control). <see cref="PanelNavigation" /> drops UI Toolkit's own copies of the same gamepad input, but never these.
    /// </summary>
    internal static class NavigationEvents
    {
        private static readonly HashSet<EventBase> Own = new();

        /// <summary>
        ///     Sends <paramref name="evt" /> to <paramref name="target" /> and disposes it. True if a handler consumed it
        ///     (stopped its propagation).
        /// </summary>
        public static bool Send(VisualElement target, EventBase evt)
        {
            if (target == null || evt == null)
            {
                evt?.Dispose();
                return false;
            }

            // Remembered for the frame: an event sent while another is dispatched is queued and arrives later.
            Own.Add(evt);
            try
            {
                target.SendEvent(evt);
                return evt.isPropagationStopped;
            }
            finally
            {
                evt.Dispose();
            }
        }

        public static bool IsOwn(EventBase evt)
        {
            return Own.Contains(evt);
        }

        /// <summary>Forgets the events of the previous frame (called once per debugger frame).</summary>
        public static void BeginFrame()
        {
            Own.Clear();
        }

        /// <summary>The first navigable control in <paramref name="root" /> (itself included), focus not required.</summary>
        public static VisualElement FirstControl(VisualElement root)
        {
            if (root == null || root.resolvedStyle.display == DisplayStyle.None ||
                root.ClassListContains(UssClasses.Hidden))
            {
                return null;
            }

            if (root.focusable && root.tabIndex >= 0 && root.enabledInHierarchy)
            {
                return root;
            }

            var children = root.hierarchy;
            for (var i = 0; i < children.childCount; i++)
            {
                var found = FirstControl(children[i]);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Own.Clear();
        }
    }

    /// <summary>
    ///     Edits a text with the platform's on-screen keyboard (consoles, mobile): the only way to type into a field of a
    ///     virtualized option list with a gamepad, since those fields cannot take the focus.
    /// </summary>
    internal static class OnScreenKeyboard
    {
        public static bool IsSupported => TouchScreenKeyboard.isSupported;

        /// <summary>Opens the keyboard; <paramref name="done" /> receives the text when the user confirms (not on cancel).</summary>
        public static bool Edit(VisualElement owner, string text, Action<string> done)
        {
            if (!IsSupported || owner == null || done == null)
            {
                return false;
            }

            TouchScreenKeyboard keyboard;
            try
            {
                keyboard = TouchScreenKeyboard.Open(text ?? string.Empty, TouchScreenKeyboardType.Default, false,
                    false);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return false;
            }

            if (keyboard == null)
            {
                return false;
            }

            var finished = false;
            owner.schedule.Execute(() =>
            {
                if (keyboard.status == TouchScreenKeyboard.Status.Visible)
                {
                    return;
                }

                finished = true;
                if (keyboard.status == TouchScreenKeyboard.Status.Done)
                {
                    done(keyboard.text);
                }
            }).Every(100).Until(() => finished);
            return true;
        }
    }
}
