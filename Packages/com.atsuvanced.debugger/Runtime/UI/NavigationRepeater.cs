using UnityEngine;
using UnityEngine.UIElements;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     Turns a stick / D-pad vector into discrete navigation steps: one step when a direction is pushed, then repeats
    ///     after <see cref="Delay" /> every <see cref="Interval" /> while it is held (UI independent, unscaled time).
    /// </summary>
    internal sealed class NavigationRepeater
    {
        /// <summary>Tilt needed to start a direction.</summary>
        public const float PressThreshold = 0.5f;

        /// <summary>Tilt below which a held direction is released (hysteresis against stick jitter).</summary>
        public const float ReleaseThreshold = 0.35f;

        private NavigationMoveEvent.Direction _held = NavigationMoveEvent.Direction.None;
        private float _timer;

        public float Delay = 0.4f;
        public float Interval = 0.1f;

        public NavigationMoveEvent.Direction Held => _held;

        /// <summary>The direction to move this frame, or <c>None</c>.</summary>
        public NavigationMoveEvent.Direction Update(Vector2 value, float deltaTime)
        {
            if (_held != NavigationMoveEvent.Direction.None && ToDirection(value, ReleaseThreshold) == _held)
            {
                _timer -= deltaTime;
                if (_timer > 0f)
                {
                    return NavigationMoveEvent.Direction.None;
                }

                _timer = Mathf.Max(_timer + Interval, 0.0001f);
                return _held;
            }

            _held = ToDirection(value, PressThreshold);
            if (_held == NavigationMoveEvent.Direction.None)
            {
                return NavigationMoveEvent.Direction.None;
            }

            _timer = Delay;
            return _held;
        }

        public void Reset()
        {
            _held = NavigationMoveEvent.Direction.None;
        }

        /// <summary>The dominant axis of <paramref name="value" /> (up is +y), or <c>None</c> below the threshold.</summary>
        public static NavigationMoveEvent.Direction ToDirection(Vector2 value, float threshold)
        {
            var ax = Mathf.Abs(value.x);
            var ay = Mathf.Abs(value.y);
            if (ax < threshold && ay < threshold)
            {
                return NavigationMoveEvent.Direction.None;
            }

            if (ax > ay)
            {
                return value.x > 0f ? NavigationMoveEvent.Direction.Right : NavigationMoveEvent.Direction.Left;
            }

            return value.y > 0f ? NavigationMoveEvent.Direction.Up : NavigationMoveEvent.Direction.Down;
        }
    }
}
