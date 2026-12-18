namespace AvatarSkins
{
    /// <summary>Task 023: RenderType of the material for hidden parts. Maps with Dynamic Decals (LlockhamIndustries) render
    /// the scene again with a replacement shader by "RenderType"; with a known type (Opaque, TransparentCutout …) the hidden
    /// parts are drawn there too and the decals show their outline. A type no replacement shader knows skips them.</summary>
    public static class RenderTags
    {
        public const string HiddenType = "AvatarSkinsHidden";

        /// <summary>The types Unity's built-in shaders and common replacement shaders handle.</summary>
        public static readonly string[] KnownTypes =
        {
            "Opaque", "Transparent", "TransparentCutout", "Background", "Overlay", "TreeOpaque", "TreeTransparentCutout",
            "TreeBillboard", "Grass", "GrassBillboard",
        };
    }
}
