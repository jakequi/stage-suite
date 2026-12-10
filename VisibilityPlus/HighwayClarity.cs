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
            int samples = Plugin.Enabled.Value ? Plugin.HighwayMsaa.Value : 1;
            var cam = hw.Camera != null ? hw.Camera.Camera : null;
            var rt = cam != null ? cam.targetTexture : null;
            if (rt == null) return;
            EnsurePipelineMsaa(samples);
            if (rt.antiAliasing == samples) return;

            int before = rt.antiAliasing;
            cam.allowMSAA = samples > 1;
            // Recreate the same RenderTexture object so everything that displays it keeps working.
            rt.Release();
            rt.antiAliasing = samples;
            rt.Create();
            Plugin.Logger.LogInfo($"[Highway] MSAA {before}x -> {samples}x on highway render texture ({rt.width}x{rt.height}, allowMSAA={cam.allowMSAA})");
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
            float k = Plugin.Enabled.Value ? Plugin.BeatlineThickness.Value : 1f;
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
                if (Logged.Add(b.Pointer))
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
            if (!Plugin.Enabled.Value) return;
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
                DescribeMaterial("highway", mat);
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
