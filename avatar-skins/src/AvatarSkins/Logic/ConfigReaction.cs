namespace AvatarSkins
{
    /// <summary>What a change of an [Avatars] config value needs so it takes effect at once (e.g. from the mod menu).</summary>
    public enum ConfigReaction
    {
        /// <summary>Already read live (brightness, shading, shadows, outline, language, hat/cape/extras, keys).</summary>
        None,
        /// <summary>Switch avatars on/off.</summary>
        Active,
        /// <summary>Attach the avatars again (size, fit, assignment, own file).</summary>
        Rebuild,
        /// <summary>Load the files again and rebuild (folder, shader, glitter: baked into the materials).</summary>
        Reload,
    }

    public static class ConfigReactions
    {
        public static ConfigReaction Of(string key)
        {
            switch (key)
            {
                case "Enabled": return ConfigReaction.Active;
                case "Scale":
                case "FitTo":
                case "Assignment":
                case "OwnAvatar":
                    return ConfigReaction.Rebuild;
                case "Folder":
                case "Shader":
                case "Glitter":
                    return ConfigReaction.Reload;
                default:
                    return ConfigReaction.None;
            }
        }
    }
}
