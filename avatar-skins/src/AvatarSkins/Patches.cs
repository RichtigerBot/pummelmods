using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace AvatarSkins
{
    /// <summary>Attaches avatars to game figures as soon as the game assigns a player to a figure.</summary>
    internal static class Patches
    {
        private static readonly System.Collections.Generic.HashSet<string> Seen = new System.Collections.Generic.HashSet<string>();
        private static readonly AccessTools.FieldRef<PlayerAnimation, GamePlayer> AnimPlayer =
            AccessTools.FieldRefAccess<PlayerAnimation, GamePlayer>("player");
        private static readonly AccessTools.FieldRef<PlayerAnimation, GameObject> AnimHat =
            AccessTools.FieldRefAccess<PlayerAnimation, GameObject>("hatObject");
        private static readonly AccessTools.FieldRef<PlayerAnimation, CapeController> AnimCape =
            AccessTools.FieldRefAccess<PlayerAnimation, CapeController>("capeController");
        private static readonly AccessTools.FieldRef<PlayerAnimation, GameObject> AnimExtra =
            AccessTools.FieldRefAccess<PlayerAnimation, GameObject>("bodyExtraObject");
        private static readonly AccessTools.FieldRef<PlayerCosmetics, GamePlayer> CosPlayer =
            AccessTools.FieldRefAccess<PlayerCosmetics, GamePlayer>("player");
        private static readonly AccessTools.FieldRef<PlayerCosmetics, GameObject> CosHat =
            AccessTools.FieldRefAccess<PlayerCosmetics, GameObject>("hatObject");
        private static readonly AccessTools.FieldRef<PlayerCosmetics, CapeController> CosCape =
            AccessTools.FieldRefAccess<PlayerCosmetics, CapeController>("capeController");

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerAnimation), nameof(PlayerAnimation.SetPlayer), typeof(GamePlayer))]
        private static void AnimSetPlayer(PlayerAnimation __instance, GamePlayer player)
        {
            EmotePlayer.Register(__instance, NetUid(player), IsOwn(player)); // task 030: also without avatar
            Attach(__instance, player?.Name, IsOwn(player), NetUid(player), __instance.skinnedRenderer, () => AnimHat(__instance), () => AnimCape(__instance), () => AnimExtra(__instance));
        }

        /// <summary>Net user ID of the human owner (for shared avatars), -1 for bots.</summary>
        private static int NetUid(GamePlayer p) => p != null && !p.IsAI && p.NetOwner != null ? p.NetOwner.UserID : -1;

        private static bool IsOwn(GamePlayer p) =>
            p != null && AvatarAssignment.IsOwn(p.IsLocalPlayer, p.IsAI, p.IsLocalPlayer && !p.IsAI ? p.LocalIDNoAI : -1);

        private static readonly AccessTools.FieldRef<UIMultiplayerLobbySlot, ScoreScreenPlayer> SlotPlayer =
            AccessTools.FieldRefAccess<UIMultiplayerLobbySlot, ScoreScreenPlayer>("player");
        /// <summary>Lobby previews with the last known player (for F8).</summary>
        private static readonly System.Collections.Generic.Dictionary<PlayerAnimation, (string Name, bool Local, int Uid)> LobbyPreviews =
            new System.Collections.Generic.Dictionary<PlayerAnimation, (string, bool, int)>();

        /// <summary>Lobby card: the preview figure has no GamePlayer, so name and owner come from the slot.</summary>
        [HarmonyPostfix, HarmonyPatch(typeof(UIMultiplayerLobbySlot), nameof(UIMultiplayerLobbySlot.UpdateSlot))]
        private static void LobbyUpdateSlot(UIMultiplayerLobbySlot __instance, bool is_filled, string player_name, ushort owner_id, short localID, bool is_ai)
        {
            try
            {
                var preview = SlotPlayer(__instance);
                var anim = preview != null ? preview.GetComponentInChildren<PlayerAnimation>(true) : null;
                if (anim == null)
                    return;
                if (!is_filled)
                {
                    LobbyPreviews.Remove(anim);
                    EmotePlayer.Unregister(anim);
                    Detach(anim);
                    return;
                }
                bool local = AvatarAssignment.IsOwn(ZP.Net.NetSystem.MyPlayer != null && ZP.Net.NetSystem.MyPlayer.UserID == owner_id, is_ai, localID);
                string name = player_name;
                if (string.IsNullOrEmpty(name) && local)
                    name = ZP.Net.NetSystem.MyPlayer.Name;
                int uid = is_ai ? -1 : owner_id;
                LobbyPreviews[anim] = (name, local, uid);
                EmotePlayer.Register(anim, uid, local);
                Attach(anim, name, local, uid, anim.skinnedRenderer, () => AnimHat(anim), () => AnimCape(anim), () => AnimExtra(anim));
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Lobby-Vorschau: " + e);
            }
        }

        private static void Detach(Component owner)
        {
            foreach (var d in AvatarDriver.All.ToArray())
                if (d != null && d.Owner == owner)
                    { d.Release(); UnityEngine.Object.Destroy(d.gameObject); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerCosmetics), nameof(PlayerCosmetics.SetPlayer), typeof(GamePlayer))]
        private static void CosSetPlayer(PlayerCosmetics __instance, GamePlayer player)
        {
            EmotePlayer.Register(__instance, NetUid(player), IsOwn(player));
            Attach(__instance, player?.Name, IsOwn(player), NetUid(player), __instance.skinnedRenderer, () => CosHat(__instance), () => CosCape(__instance));
        }

        /// <summary>After switching on via key: check all existing figures again.</summary>
        public static void RefreshAll()
        {
            foreach (var a in UnityEngine.Object.FindObjectsOfType<PlayerAnimation>())
                if (AnimPlayer(a) != null)
                    AnimSetPlayer(a, AnimPlayer(a));
            foreach (var c in UnityEngine.Object.FindObjectsOfType<PlayerCosmetics>())
                if (CosPlayer(c) != null)
                    CosSetPlayer(c, CosPlayer(c));
            foreach (var kv in LobbyPreviews.ToArray())
            {
                if (kv.Key == null)
                    LobbyPreviews.Remove(kv.Key);
                else
                    Attach(kv.Key, kv.Value.Name, kv.Value.Local, kv.Value.Uid, kv.Key.skinnedRenderer, () => AnimHat(kv.Key), () => AnimCape(kv.Key), () => AnimExtra(kv.Key));
            }
        }

        /// <summary>Per-avatar settings: from the other player (shared), your own from the sync, otherwise &lt;Name&gt;.json next to the file.</summary>
        private static AvatarSettings SettingsFor(string shared, string path, bool isLocal, int netUid)
        {
            try
            {
                if (shared != null)
                    return AvatarSettings.Decode(AvatarSync.RemoteSettings(netUid));
                if (path == null)
                    return AvatarSettings.Empty;
                string sidecar = AvatarSettings.SidecarPath(path);
                return File.Exists(sidecar) ? AvatarSettings.FromJson(File.ReadAllText(sidecar)) : AvatarSettings.Empty;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("reading settings: " + e.Message);
                return AvatarSettings.Empty;
            }
        }

        /// <summary>Your own game figure (last one an avatar was attached to), for debug clones.</summary>
        internal static Component LocalOwner;
        internal static SkinnedMeshRenderer LocalRenderer;

        /// <summary>Debug (F9): another avatar instance that follows your figure's pose at an offset.</summary>
        internal static AvatarDriver SpawnClone(string path, Vector3 offset)
        {
            if (LocalOwner == null || LocalRenderer == null || path == null)
                return null;
            var template = AvatarLibrary.Get(path, LocalRenderer.sharedMaterial);
            if (template == null)
                return null;
            var inst = UnityEngine.Object.Instantiate(template.Root);
            inst.name = "Avatar clone " + Path.GetFileNameWithoutExtension(path);
            var driver = inst.AddComponent<AvatarDriver>();
            driver.CloneOffset = offset;
            driver.Own = true;
            inst.SetActive(true);
            if (!driver.Init(LocalOwner, LocalOwner.transform, LocalRenderer, template, AvatarSettings.Empty, null, null, null, clone: true))
            {
                UnityEngine.Object.Destroy(inst);
                return null;
            }
            return driver;
        }

        private static void Attach(Component owner, string playerName, bool isLocal, int netUid, SkinnedMeshRenderer renderer,
            Func<GameObject> hat, Func<Component> cape, Func<GameObject> extra = null)
        {
            try
            {
                if (!Plugin.Active || owner == null || renderer == null || (string.IsNullOrEmpty(playerName) && !isLocal))
                    return;
                string dir = Plugin.AvatarDir;
                if (!Directory.Exists(dir))
                    return;
                // A shared avatar of another player takes priority over the local assignment
                string shared = !isLocal ? AvatarSync.RemotePath(netUid) : null;
                var files = Directory.GetFiles(dir).Select(Path.GetFileName);
                string file = shared != null ? Path.GetFileName(shared) : AvatarAssignment.Resolve(playerName ?? "", isLocal, Plugin.OwnFile.Value,
                    AvatarAssignment.Parse(Plugin.Assignment.Value), files);
                if (file == null && Seen.Add(playerName ?? ""))
                    Plugin.Log.LogInfo($"no avatar for \"{AvatarAssignment.CleanName(playerName)}\"" +
                        (isLocal ? " (you; set the file with [Avatars] OwnAvatar)" : $" (expected: {AvatarAssignment.CleanName(playerName)}.vrm)"));

                if (isLocal)
                {
                    LocalOwner = owner;
                    LocalRenderer = renderer;
                }
                var existing = AvatarDriver.All.FirstOrDefault(d => d != null && d.Owner == owner);
                string path = shared ?? (file != null ? Path.Combine(dir, file) : null);
                var settings = SettingsFor(shared, path, isLocal, netUid);
                if (existing != null)
                {
                    if (path != null && string.Equals(existing.File, path, StringComparison.OrdinalIgnoreCase) && existing.SettingsKey == settings.Encode()
                        && existing.ConfigVersion == Plugin.ConfigVersion)
                        return;
                    existing.Release();
                    UnityEngine.Object.Destroy(existing.gameObject);
                }
                if (path == null)
                    return;

                var template = AvatarLibrary.Get(path, renderer.sharedMaterial);
                if (template == null)
                    return;
                if (shared != null && template.Triangles > AvatarSync.MaxTriangles.Value)
                {
                    if (Seen.Add("tri:" + path))
                    Plugin.Log.LogWarning($"shared avatar of {AvatarAssignment.CleanName(playerName)} has {template.Triangles} triangles (limit {AvatarSync.MaxTriangles.Value}), not shown.");
                    return;
                }
                var inst = UnityEngine.Object.Instantiate(template.Root);
                inst.name = "Avatar " + (shared != null ? "geteilt " + AvatarAssignment.CleanName(playerName) : Path.GetFileNameWithoutExtension(file));
                var driver = inst.AddComponent<AvatarDriver>();
                driver.Own = isLocal;
                inst.SetActive(true);
                if (!driver.Init(owner, owner.transform, renderer, template, settings, hat, cape, extra))
                {
                    UnityEngine.Object.Destroy(inst);
                    return;
                }
                Plugin.Log.LogInfo($"avatar {(shared != null ? "(shared) " + AvatarAssignment.Short(file) : file)} for {AvatarAssignment.CleanName(playerName)}{(isLocal ? " (you)" : "")} on {owner.GetType().Name} ({owner.gameObject.name}).");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("attaching avatar: " + e);
            }
        }
    }
}
