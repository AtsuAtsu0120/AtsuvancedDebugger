using System.Collections.Generic;

namespace Atsuvanced.Debugger.UI
{
    /// <summary>
    ///     Pinned entries of one color in display (tree) order, UI independent. A group is one entry when any member is
    ///     pinned (pinning a member pins the whole group anyway).
    /// </summary>
    internal sealed class PinnedOptionsModel
    {
        private readonly PinColor _color;
        private readonly OptionRegistry _registry;

        /// <param name="color">The list's color (<see cref="PinColor.None" /> = every pin).</param>
        public PinnedOptionsModel(OptionRegistry registry, PinColor color = PinColor.None)
        {
            _registry = registry;
            _color = color;
        }

        private bool Matches(OptionDefinition option)
        {
            var c = _registry.GetPinColor(option);
            return c != PinColor.None && (_color == PinColor.None || c == _color);
        }

        public List<OptionEntry> Entries { get; } = new();

        public void Refresh()
        {
            Entries.Clear();
            if (_registry.PinnedOptions.Count == 0)
            {
                return;
            }

            Collect(_registry.Root);
        }

        private void Collect(CategoryNode node)
        {
            foreach (var entry in node.Entries)
            {
                if (entry.IsGroup)
                {
                    foreach (var m in entry.Group.Members)
                    {
                        if (!Matches(m))
                        {
                            continue;
                        }

                        Entries.Add(entry);
                        break;
                    }
                }
                else if (Matches(entry.Option))
                {
                    Entries.Add(entry);
                }
            }

            foreach (var child in node.Children)
            {
                Collect(child);
            }
        }
    }
}