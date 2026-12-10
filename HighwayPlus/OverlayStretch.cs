using System;
using System.Collections.Generic;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;

namespace HighwayPlus
{
    /// <summary>
    /// Some highway overlays (the star power tint) are sized for the vanilla visible length, so with a longer highway
    /// they stop part-way. Stretch them along the track by the same ratio, about the strikeline, so their near end
    /// stays where it was. Ratio 1 restores them exactly.
    /// </summary>
    internal static class OverlayStretch
    {
        private static readonly Dictionary<IntPtr, (Vector3 pos, Vector3 scale)> Orig = new();
        private static readonly HashSet<IntPtr> Logged = new();

        private static bool IsOverlay(Renderer r)
        {
            foreach (var m in r.sharedMaterials)
                if (m != null && m.name.IndexOf("StarPower", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static readonly Dictionary<IntPtr, (Vector3 strike, Vector3 far, float ratio)> Last = new();

        internal static void Maintain(Highway hw)
        {
            if (Last.TryGetValue(hw.Pointer, out var l) && Mathf.Abs(l.ratio - 1f) > 1e-3f) Apply(hw, l.strike, l.far, l.ratio);
        }

        internal static void Apply(Highway hw, Vector3 strike, Vector3 far, float ratio)
        {
            Last[hw.Pointer] = (strike, far, ratio);
            var dir = far - strike;
            if (dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            foreach (var r in hw.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !IsOverlay(r)) continue;
                var t = r.transform;
                if (!Orig.TryGetValue(t.Pointer, out var o))
                    Orig[t.Pointer] = o = (t.localPosition, t.localScale);

                // Back to the game's own size first.
                t.localPosition = o.pos;
                t.localScale = o.scale;
                if (Logged.Add(t.Pointer))
                {
                    var b = r.bounds;
                    Plugin.Logger.LogInfo($"[Overlay] '{t.name}' ({r.GetType().Name}, material '{r.sharedMaterial?.name}'): " +
                        $"along track {Vector3.Dot(b.min - strike, dir):0.#}..{Vector3.Dot(b.max - strike, dir):0.#} units");
                }
                if (Mathf.Abs(ratio - 1f) < 1e-3f) continue;

                // Which of the object's own axes runs along the track?
                float dx = Mathf.Abs(Vector3.Dot(t.right, dir)), dy = Mathf.Abs(Vector3.Dot(t.up, dir)), dz = Mathf.Abs(Vector3.Dot(t.forward, dir));
                var s = o.scale;
                if (dx >= dy && dx >= dz) s.x *= ratio; else if (dy >= dz) s.y *= ratio; else s.z *= ratio;
                t.localScale = s;

                // Scale about the strikeline: push the pivot out along the track in proportion.
                var p = t.position;
                float along = Vector3.Dot(p - strike, dir);
                t.position = p + dir * along * (ratio - 1f);
            }
        }

        internal static void Restore(Highway hw)
        {
            Last.Remove(hw.Pointer);
            foreach (var r in hw.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !Orig.TryGetValue(r.transform.Pointer, out var o)) continue;
                r.transform.localPosition = o.pos;
                r.transform.localScale = o.scale;
            }
        }
    }
}
