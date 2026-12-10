using System;
using System.Collections.Generic;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VisibilityPlus
{
    /// <summary>
    /// The highway is drawn by its own camera into a render texture with no MSAA (the game only applies SMAA,
    /// which can't stop thin moving beat lines from shimmering). Turn on MSAA for that texture, sharpen texture
    /// filtering in the distance, and optionally thicken the beat lines. All of it follows the on/off toggle live.
    /// </summary>
    internal static class HighwayClarity
    {
        private static readonly Dictionary<IntPtr, (float m, float s, float w)> OrigThickness = new();
        private static readonly HashSet<IntPtr> Logged = new();

        internal static void Apply(Highway hw)
        {
            ApplyMsaa(hw);
            ApplyBeatlines(hw);
            ApplyFiltering(hw);
        }

        internal static void ApplyAll()
        {
            foreach (var hw in Object.FindObjectsOfType<Highway>())
                if (hw != null && hw._initialized) Apply(hw);
        }

        internal static void ApplyMsaa(Highway hw)
        {
            int samples = Plugin.IsOn ? Plugin.HighwayMsaa.Value : 1;
            var cam = hw.Camera != null ? hw.Camera.Camera : null;
            var rt = cam != null ? cam.targetTexture : null;
            if (rt == null) return;
            RestrictMsaaToHighways(samples); // before the pipeline switch, so no other camera ever renders with it
            EnsurePipelineMsaa(samples);

            SetCameraMsaa(cam, samples);
            // The HUD camera (highway overlay: surface/beat lines) renders into its own texture too.
            foreach (var c in Object.FindObjectsOfType<Camera>())
                if (IsHudCamera(c)) SetCameraMsaa(c, samples);
        }

        private static bool IsHudCamera(Camera c) => c != null && c.targetTexture != null && c.name == "HUDCamera";

        private static void SetCameraMsaa(Camera cam, int samples)
        {
            var rt = cam.targetTexture;
            if (rt == null || rt.antiAliasing == samples) return;
            int before = rt.antiAliasing;
            cam.allowMSAA = samples > 1;
            // Recreate the same RenderTexture object so everything that displays it keeps working.
            rt.Release();
            rt.antiAliasing = samples;
            rt.Create();
            Plugin.Logger.LogInfo($"[Highway] MSAA {before}x -> {samples}x on '{cam.name}' texture ({rt.width}x{rt.height})");
        }

        // URP's MSAA switch is global: with it on, every camera that allows MSAA gets it, and the stage camera's
        // effects break (dark/missing background). Only the highway cameras may use it; everything else stays 1x.
        private static readonly HashSet<IntPtr> MsaaDisabledByUs = new();
        private static readonly HashSet<IntPtr> CamsLogged = new();

        internal static void RestrictMsaaToHighways(int samples)
        {
            var highwayCams = new HashSet<IntPtr>();
            foreach (var hw in Object.FindObjectsOfType<Highway>())
            {
                var c = hw != null && hw.Camera != null ? hw.Camera.Camera : null;
                if (c != null) highwayCams.Add(c.Pointer);
            }
            foreach (var cam in Object.FindObjectsOfType<Camera>(true))
            {
                if (cam == null) continue;
                if (Plugin.Verbose && CamsLogged.Add(cam.Pointer))
                {
                    var t = cam.targetTexture;
                    Plugin.Logger.LogInfo($"[Diag] camera '{cam.name}' (go '{cam.gameObject.name}') enabled={cam.isActiveAndEnabled} depth={cam.depth} " +
                        $"target={(t != null ? $"'{t.name}' {t.width}x{t.height} aa={t.antiAliasing}" : "screen")} allowMSAA={cam.allowMSAA} " +
                        $"highway={highwayCams.Contains(cam.Pointer)} mask=0x{cam.cullingMask:X}");
                }
                if (highwayCams.Contains(cam.Pointer) || IsHudCamera(cam)) continue;
                if (samples > 1)
                {
                    if (cam.allowMSAA) { cam.allowMSAA = false; MsaaDisabledByUs.Add(cam.Pointer); }
                }
                else if (MsaaDisabledByUs.Remove(cam.Pointer)) cam.allowMSAA = true;
            }
            if (samples <= 1) MsaaDisabledByUs.Clear();
        }

        /// <summary>Called regularly while a song runs, to catch cameras created later (cutscenes, scene loads).</summary>
        internal static void Maintain()
        {
            int samples = Plugin.IsOn ? Plugin.HighwayMsaa.Value : 1;
            if (samples > 1) RestrictMsaaToHighways(samples);
        }

        // URP only honours a target texture's MSAA when the pipeline asset itself has MSAA enabled (it ships with 1x).
        private static void EnsurePipelineMsaa(int samples)
        {
            var asset = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?
                .TryCast<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>();
            if (asset == null) { Plugin.Logger.LogWarning("[Highway] URP asset not found; MSAA unchanged"); return; }
            if (asset.msaaSampleCount == samples) return;
            Plugin.Logger.LogInfo($"[Highway] URP '{asset.name}' MSAA {asset.msaaSampleCount}x -> {samples}x (renderScale {asset.renderScale})");
            asset.msaaSampleCount = samples;
        }

        private static void ApplyBeatlines(Highway hw)
        {
            float k = Plugin.IsOn ? Plugin.BeatlineThickness.Value : 1f;
            var comps = hw._visualComponents;
            if (comps == null) return;
            for (int i = 0; i < comps.Count; i++)
            {
                var b = comps[i]?.TryCast<BeatlineRenderer>();
                if (b == null) continue;
                if (!OrigThickness.TryGetValue(b.Pointer, out var o))
                    OrigThickness[b.Pointer] = o = (b._measureThickness, b._strongBeatThickness, b._weakBeatThickness);
                b._measureThickness = o.m * k;
                b._strongBeatThickness = o.s * k;
                b._weakBeatThickness = o.w * k;
                if (Plugin.Verbose && Logged.Add(b.Pointer))
                {
                    Plugin.Logger.LogInfo($"[Highway] beat lines x{k}: {b._measureThickness}/{b._strongBeatThickness}/{b._weakBeatThickness}");
                }
            }
        }

        // Distant highway/beat-line textures shimmer when sampled at a steep angle; anisotropic filtering helps
        // where MSAA (which only smooths geometry edges) can't.
        private static readonly HashSet<IntPtr> Filtered = new();

        private static void ApplyFiltering(Highway hw)
        {
            if (!Plugin.IsOn) return;
            var mats = new List<Material>();
            foreach (var r in hw.GetComponentsInChildren<Renderer>(true))
                if (r != null) foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            foreach (var cfg in Resources.FindObjectsOfTypeAll<HighwayEventConfig>())
            {
                var m = cfg != null && cfg.BeatlineModel != null ? cfg.BeatlineModel.Material : null;
                if (m != null) mats.Add(m);
            }

            foreach (var mat in mats)
            {
                if (!Filtered.Add(mat.Pointer)) continue;
                if (Plugin.Verbose) DescribeMaterial("highway", mat);
                foreach (var prop in mat.GetTexturePropertyNames())
                {
                    var tex = mat.GetTexture(prop);
                    if (tex == null || tex.mipmapCount <= 1) continue;
                    tex.anisoLevel = 16;
                    if (tex.filterMode == FilterMode.Bilinear) tex.filterMode = FilterMode.Trilinear;
                }
            }
        }

        private static void DescribeMaterial(string what, Material mat)
        {
            try
            {
                var parts = new List<string>();
                foreach (var prop in mat.GetTexturePropertyNames())
                {
                    var tex = mat.GetTexture(prop);
                    if (tex == null) continue;
                    parts.Add($"{prop}='{tex.name}' {tex.width}x{tex.height} mips={tex.mipmapCount} {tex.filterMode} aniso={tex.anisoLevel}");
                }
                Plugin.Logger.LogInfo($"[Diag] {what} material '{mat.name}' shader '{mat.shader?.name}': {string.Join("; ", parts)}");
            }
            catch (Exception e) { Plugin.Logger.LogInfo($"[Diag] {what} material '{mat.name}': {e.Message}"); }
        }
    }
}
