namespace HostTools.Logic
{
    public enum GiftKind { Item, Keys, Trophies }

    /// <summary>
    /// What the host can give, without Unity. In the grid of the window keys and trophies are the first two tiles,
    /// the active items follow.
    /// </summary>
    public static class Gifts
    {
        /// <summary>Tiles before the first item.</summary>
        public const int Lead = 2;

        public static GiftKind KindAt(int tile) => tile == 0 ? GiftKind.Keys : tile == 1 ? GiftKind.Trophies : GiftKind.Item;

        /// <summary>Lowest amount per click, also the step.</summary>
        public static int Step(GiftKind kind) => kind == GiftKind.Keys ? 5 : 1;

        /// <summary>Highest amount per click. Items show their receive effects next to each other, hence only a few.</summary>
        public static int Max(GiftKind kind) => kind == GiftKind.Keys ? 100 : kind == GiftKind.Trophies ? 3 : 5;

        public static int Start(GiftKind kind) => kind == GiftKind.Keys ? 10 : 1;

        /// <summary>Most the game can store: keys as short, trophies and each item as byte.</summary>
        public static int Limit(GiftKind kind) => kind == GiftKind.Keys ? short.MaxValue : byte.MaxValue;

        /// <summary>Name on the tile; the item name comes from the game.</summary>
        public static string Name(GiftKind kind, bool english) =>
            kind == GiftKind.Keys ? (english ? "Keys" : "Schlüssel") : english ? "Trophies" : "Pokale";
    }

    /// <summary>Heights in a tile of the grid: name at the top, icon below it, never overlapping. Offsets from the tile's centre.</summary>
    public readonly struct TileLayout
    {
        private const float Margin = 7f, NameHeight = 38f, Space = 3f; // two lines of the smallest font fit

        public readonly float NameY, NameH, IconY, IconH;

        public TileLayout(float tileHeight, bool hasIcon)
        {
            float top = tileHeight / 2f - Margin;
            NameH = hasIcon ? NameHeight : tileHeight - 2f * Margin;
            NameY = top - NameH / 2f;
            IconH = hasIcon ? tileHeight - 2f * Margin - NameHeight - Space : 0f;
            IconY = -top + IconH / 2f;
        }
    }
}
