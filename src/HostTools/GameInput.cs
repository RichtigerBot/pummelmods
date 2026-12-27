using System;
using System.Collections.Generic;
using Rewired;
using UnityEngine;

namespace HostTools
{
    /// <summary>
    /// While an own window is open the game gets no keys and buttons: all Rewired maps of all players are switched off
    /// (same way as the mod menu). Only maps switched off here are switched on again.
    /// </summary>
    internal static class InputBlock
    {
        private static readonly HashSet<ControllerMap> Disabled = new HashSet<ControllerMap>();

        /// <summary>Every frame while open: the game may have switched maps on again in the meantime.</summary>
        public static void Hold()
        {
            if (!ReInput.isReady)
                return;
            foreach (Player p in ReInput.players.Players)
                foreach (ControllerMap m in p.controllers.maps.GetAllMaps())
                    if (m.enabled)
                    {
                        m.enabled = false;
                        Disabled.Add(m);
                    }
        }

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
                    // player or controller gone in the meantime
                }
            }
            Disabled.Clear();
        }
    }

    /// <summary>All connected controllers through Rewired's gamepad template, also works while the maps are off.</summary>
    internal struct PadState
    {
        public bool A, B, X, LB, RB, AnyHeld;
        public int Horizontal, Vertical; // -1, 0, +1 (down = +1)

        public static PadState Read()
        {
            var s = new PadState();
            if (!ReInput.isReady)
                return s;
            Vector2 dir = Vector2.zero;
            foreach (Joystick j in ReInput.controllers.Joysticks)
            {
                IGamepadTemplate t = j.GetTemplate<IGamepadTemplate>();
                if (t == null)
                    continue;
                s.A |= t.actionBottomRow1.justPressed;
                s.B |= t.actionBottomRow2.justPressed;
                s.X |= t.actionTopRow1.justPressed;
                s.LB |= t.leftShoulder1.justPressed;
                s.RB |= t.rightShoulder1.justPressed;
                s.AnyHeld |= t.actionBottomRow1.value || t.actionBottomRow2.value || t.actionTopRow1.value
                    || t.leftShoulder1.value || t.rightShoulder1.value;
                dir += t.dPad.value;
                Vector2 stick = t.leftStick.value;
                if (stick.sqrMagnitude > 0.35f)
                    dir += stick;
            }
            if (Mathf.Abs(dir.y) >= 0.5f && Mathf.Abs(dir.y) >= Mathf.Abs(dir.x))
                s.Vertical = dir.y > 0f ? -1 : 1;
            else if (Mathf.Abs(dir.x) >= 0.5f)
                s.Horizontal = dir.x > 0f ? 1 : -1;
            return s;
        }
    }
}
