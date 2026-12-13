using System;
using Rewired;
using UnityEngine;

namespace ModMenue
{
    /// <summary>
    /// Reads controllers directly through Rewired's gamepad template, independent of the game's maps.
    /// So the menu also works while it switches the game's maps off. Combines all connected pads.
    /// </summary>
    internal static class PadInput
    {
        public static bool BackHeld, A, B, LB, RB;
        /// <summary>Any button relevant for the menu currently down (for the delayed release).</summary>
        public static bool AnyHeld;
        public static int Vertical, Horizontal; // -1, 0, +1 (up = +1)

        private static int _frame = -1;

        public static void Poll()
        {
            if (_frame == Time.frameCount)
                return;
            _frame = Time.frameCount;
            BackHeld = A = B = LB = RB = AnyHeld = false;
            Vertical = Horizontal = 0;
            if (!ReInput.isReady)
                return;
            try
            {
                Vector2 dir = Vector2.zero;
                foreach (Joystick j in ReInput.controllers.Joysticks)
                {
                    IGamepadTemplate t = j.GetTemplate<IGamepadTemplate>();
                    if (t == null)
                        continue;
                    BackHeld |= t.back.value;
                    A |= t.actionBottomRow1.justPressed;
                    B |= t.actionBottomRow2.justPressed;
                    LB |= t.leftShoulder1.justPressed;
                    RB |= t.rightShoulder1.justPressed;
                    AnyHeld |= t.actionBottomRow1.value || t.actionBottomRow2.value || t.back.value || t.start.value
                        || t.leftShoulder1.value || t.rightShoulder1.value;
                    dir += t.dPad.value;
                    Vector2 s = t.leftStick.value;
                    if (s.sqrMagnitude > 0.35f)
                        dir += s;
                }
                if (Mathf.Abs(dir.y) >= 0.5f && Mathf.Abs(dir.y) >= Mathf.Abs(dir.x))
                    Vertical = dir.y > 0 ? 1 : -1;
                else if (Mathf.Abs(dir.x) >= 0.5f)
                    Horizontal = dir.x > 0 ? 1 : -1;
            }
            catch (Exception e)
            {
                Plugin.LogOnce("pad", "Reading controller: " + e.Message);
            }
        }
    }

    /// <summary>While the menu is open the game gets no input (like the chat): all maps of all players off.</summary>
    internal static class InputBlock
    {
        private static readonly System.Collections.Generic.HashSet<ControllerMap> Disabled = new System.Collections.Generic.HashSet<ControllerMap>();

        /// <summary>Every frame while open: also catch maps the game has switched on again in the meantime.</summary>
        public static void Hold()
        {
            if (!ReInput.isReady)
                return;
            try
            {
                foreach (Player p in ReInput.players.Players)
                    foreach (ControllerMap m in p.controllers.maps.GetAllMaps())
                        if (m.enabled)
                        {
                            m.enabled = false;
                            Disabled.Add(m);
                        }
            }
            catch (Exception e)
            {
                Plugin.LogOnce("block", "Blocking input: " + e.Message);
            }
        }

        /// <summary>Only switch on the maps we switched off.</summary>
        public static void Release()
        {
            foreach (ControllerMap m in Disabled)
            {
                try
                {
                    if (m != null)
                        m.enabled = true;
                }
                catch (Exception)
                {
                    // player/controller gone in the meantime
                }
            }
            Disabled.Clear();
        }
    }
}
