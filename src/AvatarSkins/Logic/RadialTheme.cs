using System;

namespace AvatarSkins
{
    /// <summary>Task 025: colours (0xRRGGBB) of the radial, the avatar list and the preview panel.</summary>
    public sealed class RadialTheme
    {
        public string Name;
        /// <summary>Ring near the hub and at the outer edge.</summary>
        public int RingInner, RingOuter;
        /// <summary>Glowing edge and the lines between the segments.</summary>
        public int Glow;
        public int Hub;
        /// <summary>Pointed-at segment, current avatar, slider.</summary>
        public int Accent;
        public int Panel, PanelRow;
        public int TextDim;

        public static readonly RadialTheme[] All =
        {
            new RadialTheme { Name = "Lagoon", RingInner = 0x1a5558, RingOuter = 0x182e33, Glow = 0x1fa39c, Hub = 0x20262e,
                              Accent = 0x3fe0d0, Panel = 0x15232a, PanelRow = 0x24525a, TextDim = 0x9fc0c2 },
            new RadialTheme { Name = "Violet", RingInner = 0x46357a, RingOuter = 0x241c3c, Glow = 0x8a6bf0, Hub = 0x1c172b,
                              Accent = 0xffd23f, Panel = 0x1f1930, PanelRow = 0x45376e, TextDim = 0xb9b0d6 },
            new RadialTheme { Name = "Ember", RingInner = 0x5c3018, RingOuter = 0x2a1812, Glow = 0xe8782c, Hub = 0x1e1715,
                              Accent = 0xffb35c, Panel = 0x221814, PanelRow = 0x5a3520, TextDim = 0xd0b5a2 },
            new RadialTheme { Name = "Graphite", RingInner = 0x3a4350, RingOuter = 0x1b2028, Glow = 0x7f93ad, Hub = 0x14181e,
                              Accent = 0xf2f5fa, Panel = 0x171b22, PanelRow = 0x39424f, TextDim = 0xa7b1bf },
        };

        /// <summary>Theme by config name; unknown names give the first one.</summary>
        public static RadialTheme Find(string name)
        {
            foreach (var t in All)
                if (string.Equals(t.Name, (name ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                    return t;
            return All[0];
        }
    }
}
