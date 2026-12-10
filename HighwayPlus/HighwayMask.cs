using System;
using System.Collections.Generic;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;

namespace HighwayPlus
{
    /// <summary>
    /// The game hides the highway above a fixed screen height using a 1xN "_MaskTexture" lookup indexed by
    /// screen Y (red = visible). We replace it with a remapped copy whose fade edge sits higher, keeping the
    /// original edge shape.
    /// </summary>
    internal static class HighwayMask
    {
        private class Original
        {
            public Texture Texture;
            public float[] Red;   // index 0 = screen bottom
            public float Cutoff;  // screen Y where visibility drops below 50%
        }

        // The game's mask profile, captured once from the untouched texture. We never put the original texture
        // back (Unity may unload it once nothing references it); at x1.0 our copy is simply identical to it.
        private static Original _orig;
        private const string ReplacementName = "HighwayMask_Extended";
        private static readonly Dictionary<IntPtr, Texture2D> Replacements = new();

        /// <summary>Re-apply to every highway currently on screen. Returns how many were updated.</summary>
        internal static int ApplyAll()
        {
            int n = 0;
            foreach (var hw in UnityEngine.Object.FindObjectsOfType<Highway>())
            {
                if (hw == null || !hw._initialized) continue;
                Apply(hw);
                n++;
            }
            return n;
        }

        internal static void Apply(Highway hw)
        {
            var hc = hw.Camera;
            if (hc == null) return;
            var mat = hc._depthFadeMaterial;
            if (mat == null || !mat.HasProperty("_MaskTexture")) return;
            var cam = hc.Camera;

            if (_orig == null)
            {
                var tex = mat.GetTexture("_MaskTexture");
                if (tex == null || tex.name == ReplacementName) return;
                _orig = Capture(tex);
                if (_orig == null) return;
                Plugin.Logger.LogInfo($"[Mask] original highway cut-off at screen y={_orig.Cutoff:0.###}");
            }
            var orig = _orig;

            float target = Plugin.VisibleCutoffScreenY.Value;
            if (target <= 0f)
            {
                float mult = Plugin.LengthMultiplier.Value;
                if (mult <= 1.0001f || cam == null || !TryGetTrack(hw, out var strike, out var far))
                {
                    target = orig.Cutoff; // vanilla
                    try { OverlayStretch.Restore(hw); } catch (Exception e) { Plugin.Logger.LogError("Overlay restore failed: " + e); }
                    goto build;
                }

                // Where along the track (0 = strikeline, 1 = model's far end) does the vanilla cut-off sit?
                float tCut = FindTrackParamAtScreenY(cam, strike, far, orig.Cutoff);
                if (tCut <= 0f) return;
                float tMax = 1f - Plugin.FarEndMargin.Value;
                float tTarget = Mathf.Min(tCut * mult, tMax);
                var vp = cam.WorldToViewportPoint(Vector3.Lerp(strike, far, tTarget));
                if (vp.z <= 0f) return;
                target = vp.y;
                try { OverlayStretch.Apply(hw, strike, far, tTarget / tCut); }
                catch (Exception e) { Plugin.Logger.LogError("Overlay stretch failed: " + e); }

                if (Plugin.VerboseLogging.Value)
                {
                    float len = Vector3.Distance(strike, far);
                    Plugin.Logger.LogInfo($"[Mask] vanilla shows {tCut * len:0.#} units ahead; now {tTarget * len:0.#} " +
                                          $"(x{tTarget / tCut:0.##}{(tCut * mult > tMax ? ", capped at highway model end" : "")})");
                }
            }
            build:
            target = Mathf.Clamp(target, 0.05f, 0.99f);

            if (!Replacements.TryGetValue(mat.Pointer, out var repl) || repl == null)
            {
                repl = new Texture2D(1, orig.Red.Length, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    name = ReplacementName,
                    hideFlags = HideFlags.DontUnloadUnusedAsset
                };
                Replacements[mat.Pointer] = repl;
            }

            // Remap: new(v) = orig(v * c0/c1), so the edge moves from c0 to c1 and keeps its shape.
            int n = orig.Red.Length;
            float k = orig.Cutoff / target;
            for (int i = 0; i < n; i++)
            {
                float v = i / (float)(n - 1) * k;
                float r = Sample(orig.Red, v);
                repl.SetPixel(0, i, new Color(r, 0f, 0f, 1f));
            }
            repl.Apply(false);
            mat.SetTexture("_MaskTexture", repl);

            if (Plugin.VerboseLogging.Value)
                Plugin.Logger.LogInfo($"[Mask] highway cut-off moved {orig.Cutoff:0.###} -> {target:0.###} (screen y)");
        }

        internal static bool TryGetTrack(Highway hw, out Vector3 strike, out Vector3 far)
        {
            strike = far = Vector3.zero;
            strike = hw.FretArray != null ? hw.FretArray.transform.position : hw.transform.position;
            var mats = hw.GetComponentsInChildren<HighwayMaterial>(true);
            if (mats == null) return false;
            foreach (var hm in mats)
            {
                var mr = hm._trackMesh;
                if (mr == null) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var tr = mr.transform;
                var b = mf.sharedMesh.bounds;
                Vector3 size = b.size;
                int axis = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
                Vector3 d = Vector3.zero; d[axis] = b.extents[axis];
                Vector3 a = tr.TransformPoint(b.center - d), c = tr.TransformPoint(b.center + d);
                far = (a - strike).sqrMagnitude > (c - strike).sqrMagnitude ? a : c;
                // Keep the strikeline point on the track's centre line.
                Vector3 local = tr.InverseTransformPoint(strike);
                Vector3 onTrack = b.center; onTrack[axis] = local[axis];
                strike = tr.TransformPoint(onTrack);
                return true;
            }
            return false;
        }

        /// <summary>Binary search the track parameter whose screen Y equals y (screen Y rises along the track).</summary>
        private static float FindTrackParamAtScreenY(Camera cam, Vector3 strike, Vector3 far, float y)
        {
            float lo = 0f, hi = 1f;
            float yHi = cam.WorldToViewportPoint(far).y;
            if (yHi <= y) return 1f; // whole model already visible
            for (int i = 0; i < 40; i++)
            {
                float mid = (lo + hi) * 0.5f;
                var vp = cam.WorldToViewportPoint(Vector3.Lerp(strike, far, mid));
                if (vp.z > 0f && vp.y < y) lo = mid; else hi = mid;
            }
            return lo;
        }

        private static float Sample(float[] a, float v)
        {
            if (v <= 0f) return a[0];
            if (v >= 1f) return a[a.Length - 1];
            float f = v * (a.Length - 1);
            int i = (int)f;
            float t = f - i;
            return Mathf.Lerp(a[i], a[Math.Min(i + 1, a.Length - 1)], t);
        }

        /// <summary>Reads the (possibly non-readable) mask texture through a blit.</summary>
        private static Original Capture(Texture src)
        {
            int w = src.width, h = src.height;
            var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, tmp);
            var prev = RenderTexture.active;
            RenderTexture.active = tmp;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(tmp);

            // Treat the long axis as screen Y (texture is 1x512).
            bool vertical = h >= w;
            int n = vertical ? h : w;
            var red = new float[n];
            for (int i = 0; i < n; i++)
                red[i] = vertical ? tex.GetPixel(w / 2, i).r : tex.GetPixel(i, h / 2).r;
            UnityEngine.Object.Destroy(tex);

            // Cut-off = last index (from the bottom) still >= 50% visible.
            int last = -1;
            for (int i = 0; i < n; i++) if (red[i] >= 0.5f) last = i;
            if (last <= 0 || last >= n - 1)
            {
                Plugin.Logger.LogWarning($"[Mask] mask texture doesn't look like a bottom-up cut-off (last visible index {last}/{n}); leaving it alone.");
                return null;
            }
            return new Original { Texture = src, Red = red, Cutoff = last / (float)(n - 1) };
        }
    }
}
