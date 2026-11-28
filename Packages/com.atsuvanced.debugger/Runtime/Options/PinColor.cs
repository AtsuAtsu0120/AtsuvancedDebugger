using System;
using System.Globalization;

namespace Atsuvanced.Debugger
{
    /// <summary>
    ///     Color of a pin. Each color is its own list over the game, in its own screen corner
    ///     (<see cref="PinnedSettings" />); <see cref="None" /> = not pinned.
    /// </summary>
    public enum PinColor
    {
        None = 0,
        Red = 1,
        Yellow = 2,
        Green = 3,
        Blue = 4
    }

    /// <summary>Helpers for <see cref="PinColor" />.</summary>
    public static class PinColors
    {
        /// <summary>The four pin colors in order (without <see cref="PinColor.None" />).</summary>
        public static readonly PinColor[] All = { PinColor.Red, PinColor.Yellow, PinColor.Green, PinColor.Blue };

        /// <summary>The next color when the pin button is pressed: None → Red → Yellow → Green → Blue → None.</summary>
        public static PinColor Next(PinColor color)
        {
            return color >= PinColor.Blue || color < PinColor.None ? PinColor.None : color + 1;
        }

        /// <summary>True for the four colors (false for None and undefined values).</summary>
        public static bool IsColor(PinColor color)
        {
            return color >= PinColor.Red && color <= PinColor.Blue;
        }

        /// <summary>Lower-case name used in USS classes and ids ("red" ...), empty for None.</summary>
        public static string Key(PinColor color)
        {
            switch (color)
            {
                case PinColor.Red: return "red";
                case PinColor.Yellow: return "yellow";
                case PinColor.Green: return "green";
                case PinColor.Blue: return "blue";
                default: return string.Empty;
            }
        }

        internal static PinColor Parse(string text)
        {
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && Enum.IsDefined(typeof(PinColor), n) ? (PinColor)n : PinColor.None;
        }
    }
}
