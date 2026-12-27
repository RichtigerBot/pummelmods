namespace AvatarSkins
{
    /// <summary>
    /// Task 019: on joining a lobby the game's first loadout (preset A: colour, skin, hat, cape) is put on the own slot.
    /// If its colour is taken, the colour from joining stays (the game itself would pick some other free colour).
    /// Once per lobby, so later manual changes are not overwritten.
    /// </summary>
    public sealed class LobbyPreset
    {
        private int? _doneFor;

        /// <summary>Apply now? Asked every frame while a lobby is open. <paramref name="lobby"/> identifies the lobby
        /// object, not the Steam lobby: a local lobby has no Steam ID, and an online host gets it only after the own
        /// slot is filled. <paramref name="slot"/> is the slot of the first local player, -1 while there is none.</summary>
        public bool ShouldApply(int lobby, int slot, bool slotVisible, bool loadingSave)
        {
            if (lobby == _doneFor || slot < 0 || !slotVisible || loadingSave)
                return false;
            _doneFor = lobby;
            return true;
        }

        /// <summary>Colour to use: the preset's if it is the current one or free, else the current one.</summary>
        public static byte Color(byte preferred, byte current, bool preferredTaken) =>
            preferred == current || !preferredTaken ? preferred : current;
    }
}
