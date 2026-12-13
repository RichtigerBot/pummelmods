using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using Mono.Cecil;

namespace AvatarSkins.Updater
{
    /// <summary>
    /// BepInEx preloader patcher. Runs before the plugins are loaded and only moves a downloaded update
    /// (BepInEx/AvatarSkins-update, written by the plugin after the player agreed) into place. Patches no assembly.
    /// </summary>
    public static class Patcher
    {
        public static IEnumerable<string> TargetDLLs { get; } = new string[0];

        public static void Initialize()
        {
            var log = Logger.CreateLogSource("AvatarSkins.Updater");
            try
            {
                UpdateApply.Apply(Paths.BepInExRootPath, typeof(Patcher).Assembly.Location, log.LogInfo);
            }
            catch (Exception e)
            {
                log.LogError("update not installed: " + e.Message);
            }
            finally
            {
                Logger.Sources.Remove(log);
            }
        }

        public static void Patch(AssemblyDefinition assembly) { }
    }
}
