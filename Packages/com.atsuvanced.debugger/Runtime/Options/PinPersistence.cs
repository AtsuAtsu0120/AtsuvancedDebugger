using System;
using System.Collections.Generic;
using System.Text;

namespace Atsuvanced.Debugger
{
    /// <summary>
    ///     Persists the pins (id and color) by <see cref="OptionDefinition.Id" />. Options registered later (e.g. on the next
    ///     launch, or when an enemy spawns again) are pinned as soon as they appear. Unregistering an option keeps
    ///     its pin; only an explicit unpin or <see cref="OptionRegistry.ClearPinned" /> forgets it.
    ///     <para>Stored as one "id\tcolor" line per pin (a line without a color is a red pin).</para>
    /// </summary>
    internal sealed class PinPersistence : IDisposable
    {
        internal const string StateKey = "pins";
        private const char Separator = '\n';
        private const char ColorSeparator = '\t';
        private readonly Dictionary<string, PinColor> _pins = new(StringComparer.Ordinal);

        private readonly OptionRegistry _registry;
        private readonly DebuggerState _state;
        private bool _restoring;

        public PinPersistence(OptionRegistry registry, DebuggerState state)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _state = state ?? throw new ArgumentNullException(nameof(state));

            var stored = state.Get(StateKey);
            if (!string.IsNullOrEmpty(stored))
            {
                foreach (var line in stored.Split(Separator))
                {
                    if (line.Length == 0)
                    {
                        continue;
                    }

                    var tab = line.LastIndexOf(ColorSeparator);
                    var id = tab < 0 ? line : line.Substring(0, tab);
                    var color = tab < 0 ? PinColor.Red : PinColors.Parse(line.Substring(tab + 1));
                    if (id.Length > 0 && PinColors.IsColor(color))
                    {
                        _pins[id] = color;
                    }
                }
            }

            registry.OptionAdded += OnOptionAdded;
            registry.PinChanged += OnPinChanged;
            registry.PinsCleared += OnPinsCleared;

            foreach (var o in registry.Options.ToArrayCopy())
            {
                OnOptionAdded(o);
            }

            // Options pinned before persistence was attached are remembered too.
            foreach (var o in registry.PinnedOptions)
            {
                _pins[o.Id] = registry.GetPinColor(o);
            }

            Write(false);
        }

        /// <summary>Ids that will be pinned when registered (for tests / diagnostics).</summary>
        public IReadOnlyCollection<string> PinnedIds => _pins.Keys;

        /// <summary>The stored color of an id (None when not stored).</summary>
        public PinColor GetStoredColor(string id)
        {
            return id != null && _pins.TryGetValue(id, out var c) ? c : PinColor.None;
        }

        public void Dispose()
        {
            _registry.OptionAdded -= OnOptionAdded;
            _registry.PinChanged -= OnPinChanged;
            _registry.PinsCleared -= OnPinsCleared;
        }

        private void OnOptionAdded(OptionDefinition option)
        {
            if (!_pins.TryGetValue(option.Id, out var color) || _registry.GetPinColor(option) == color)
            {
                return;
            }

            _restoring = true;
            try
            {
                _registry.Pin(option, color);
            }
            finally
            {
                _restoring = false;
            }
        }

        private void OnPinChanged(OptionDefinition option, PinColor color)
        {
            if (color != PinColor.None)
            {
                // Group members pulled in by a restored pin are remembered too (saved with the next change).
                if (!_pins.TryGetValue(option.Id, out var stored) || stored != color)
                {
                    _pins[option.Id] = color;
                    Write(!_restoring);
                }

                return;
            }

            // Unpinned because it was unregistered: keep it for when it comes back.
            if (!_registry.Contains(option))
            {
                return;
            }

            if (_pins.Remove(option.Id))
            {
                Write(true);
            }
        }

        private void OnPinsCleared()
        {
            if (_pins.Count == 0)
            {
                return;
            }

            _pins.Clear();
            Write(true);
        }

        private void Write(bool save)
        {
            string text = null;
            if (_pins.Count > 0)
            {
                var sb = new StringBuilder();
                foreach (var pair in _pins)
                {
                    if (sb.Length > 0)
                    {
                        sb.Append(Separator);
                    }

                    sb.Append(pair.Key).Append(ColorSeparator).Append((int)pair.Value);
                }

                text = sb.ToString();
            }

            _state.Set(StateKey, text);
            if (save)
            {
                _state.Save();
            }
        }
    }

    internal static class ListCopyExtensions
    {
        public static T[] ToArrayCopy<T>(this IReadOnlyList<T> list)
        {
            var a = new T[list.Count];
            for (var i = 0; i < a.Length; i++)
            {
                a[i] = list[i];
            }

            return a;
        }
    }
}
