using System;
using HarmonyLib;

namespace AvatarSkins
{
    /// <summary>Task 019: first loadout on joining a lobby (logic: Logic/LobbyPreset.cs).</summary>
    [HarmonyPatch(typeof(MultiplayerLobbyController), nameof(MultiplayerLobbyController.Update))]
    internal static class LobbyPresetPatch
    {
        private static readonly LobbyPreset State = new LobbyPreset();
        private static readonly AccessTools.FieldRef<UIMultiplayerLobbySlot, int> UiLoadoutIndex =
            AccessTools.FieldRefAccess<UIMultiplayerLobbySlot, int>("m_currentUILoadoutIndex");

        private static void Postfix(MultiplayerLobbyController __instance)
        {
            if (!Plugin.AutoLoadout.Value)
                return;
            try
            {
                int slot = __instance.GetLocalPlayerSlot(0);
                if (slot < 0 || __instance.UIController == null)
                    return;
                UIMultiplayerLobbySlot ui = __instance.UIController.lobby_slots[slot];
                // The slot's Awake resets the loadout text, so wait until the lobby window is shown.
                if (!State.ShouldApply(__instance.GetInstanceID(), slot, ui.gameObject.activeInHierarchy,
                        GameManager.TurnSaveToLoad != null))
                    return;
                CosmeticLoadout l = Settings.LoadoutManager.GetLoadout(0);
                byte current = (byte)__instance.SlotColorId(slot);
                // In team mode the team decides the colour.
                byte color = GameManager.PlayingTeamMode
                    ? current
                    : LobbyPreset.Color(l.PreferredColorId, current, __instance.ColorStatus(l.PreferredColorId));
                if (color != current)
                    __instance.SetSlotColor((short)slot, color);
                __instance.SetSlotSkin((short)slot, l.SkinId);
                __instance.SetSlotHat((short)slot, l.HatId);
                __instance.SetSlotCape((short)slot, l.CapeId);
                try
                {
                    UiLoadoutIndex(ui) = 0;
                    AccessTools.Method(typeof(UIMultiplayerLobbySlot), "SetSelectedLoadoutText")?.Invoke(ui, null);
                }
                catch (Exception) { }
                Plugin.Log.LogInfo($"lobby: preset {l.Name} applied" + (color != l.PreferredColorId ? " (its colour is not available, kept the current one)" : ""));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("lobby preset: " + e.Message);
            }
        }
    }
}
