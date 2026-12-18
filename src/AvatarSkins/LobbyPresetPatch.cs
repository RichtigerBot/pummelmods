using System;
using HarmonyLib;

namespace AvatarSkins
{
    /// <summary>Task 019: first loadout on joining a lobby (logic: Logic/LobbyPreset.cs).</summary>
    [HarmonyPatch(typeof(UIMultiplayerLobbySlot), nameof(UIMultiplayerLobbySlot.UpdateSlot))]
    internal static class LobbyPresetPatch
    {
        private static readonly LobbyPreset State = new LobbyPreset();
        private static readonly AccessTools.FieldRef<UIMultiplayerLobbySlot, int> UiLoadoutIndex =
            AccessTools.FieldRefAccess<UIMultiplayerLobbySlot, int>("m_currentUILoadoutIndex");

        private static void Prefix(UIMultiplayerLobbySlot __instance, out bool __state) => __state = __instance.IsFilled;

        private static void Postfix(UIMultiplayerLobbySlot __instance, bool __state, bool is_filled, ushort owner_id, byte colorId,
            byte skinId, byte hatId, byte capeId, short localID, bool is_ai)
        {
            if (!Plugin.AutoLoadout.Value)
                return;
            try
            {
                bool own = ZP.Net.NetSystem.MyPlayer != null && ZP.Net.NetSystem.MyPlayer.UserID == owner_id;
                if (!State.ShouldApply(GameManager.CurrentLobby, __state, is_filled, own, localID, is_ai,
                        GameManager.TurnSaveToLoad != null, GameManager.PlayingTeamMode))
                    return;
                var lobby = GameManager.LobbyController;
                if (lobby == null)
                    return;
                CosmeticLoadout l = Settings.LoadoutManager.GetLoadout(0);
                short slot = (short)__instance.slot_index;
                byte color = GameManager.PlayingTeamMode
                    ? colorId
                    : LobbyPreset.Color(l.PreferredColorId, colorId, lobby.ColorStatus(l.PreferredColorId));
                if (color != colorId)
                    lobby.SetSlotColor(slot, color);
                if (l.SkinId != skinId)
                    lobby.SetSlotSkin(slot, l.SkinId);
                if (l.HatId != hatId)
                    lobby.SetSlotHat(slot, l.HatId);
                if (l.CapeId != capeId)
                    lobby.SetSlotCape(slot, l.CapeId);
                try
                {
                    UiLoadoutIndex(__instance) = 0;
                    AccessTools.Method(typeof(UIMultiplayerLobbySlot), "SetSelectedLoadoutText")?.Invoke(__instance, null);
                }
                catch (Exception) { }
                Plugin.Log.LogInfo($"lobby: preset {l.Name} applied" + (color != l.PreferredColorId ? " (its colour is taken, kept the current one)" : ""));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("lobby preset: " + e.Message);
            }
        }
    }
}
