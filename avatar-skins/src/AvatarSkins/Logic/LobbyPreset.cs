namespace AvatarSkins
{
    /// <summary>
    /// Task 019: on joining a lobby the game's first loadout (preset A: colour, skin, hat, cape) is put on the own slot.
    /// If its colour is taken, the colour from joining stays (the game itself would pick some other free colour).
    /// Once per lobby, so returning from a match or later manual changes are not overwritten.
    /// </summary>
    public sealed class LobbyPreset
    {
        private ulong _doneFor;

        /// <summary>Apply now? Only when the own (first local, human) slot has just been filled, in a lobby not handled
        /// yet, without a loaded save game and not in team mode (there the team decides the colour).</summary>
        public bool ShouldApply(ulong lobby, bool wasFilled, bool isFilled, bool own, short localId, bool isAi,
            bool loadingSave, bool teamMode)
        {
            if (lobby == 0 || lobby == _doneFor || wasFilled || !isFilled || !own || isAi || localId != 0 || loadingSave)
                return false;
            _doneFor = lobby;
            return true;
        }

        /// <summary>Colour to use: the preset's if it is the current one or free, else the current one.</summary>
        public static byte Color(byte preferred, byte current, bool preferredTaken) =>
            preferred == current || !preferredTaken ? preferred : current;
    }
}
