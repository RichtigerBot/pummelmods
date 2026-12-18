using System;
using System.Collections.Generic;

namespace AvatarSkins
{
    /// <summary>Task 027: what the reset button below the radial does. A reset can be taken back until something else is changed
    /// on that avatar (kept per avatar file until the game ends).</summary>
    public sealed class ResetUndo
    {
        public enum Action { Nothing, Reset, Undo }

        private readonly Dictionary<string, Dictionary<string, int>> _before =
            new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>state = values of this avatar that differ from its defaults.</summary>
        public Action For(string avatar, IDictionary<string, int> state) =>
            avatar == null ? Action.Nothing
            : state != null && state.Count > 0 ? Action.Reset
            : _before.ContainsKey(avatar) ? Action.Undo : Action.Nothing;

        /// <summary>Does it: the state to save now, or null if there is nothing to do.</summary>
        public Dictionary<string, int> Run(string avatar, IDictionary<string, int> state)
        {
            switch (For(avatar, state))
            {
                case Action.Reset:
                    _before[avatar] = new Dictionary<string, int>(state);
                    return new Dictionary<string, int>();
                case Action.Undo:
                    var old = _before[avatar];
                    _before.Remove(avatar);
                    return old;
                default:
                    return null;
            }
        }
    }
}
