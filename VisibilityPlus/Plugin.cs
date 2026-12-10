using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;

namespace VisibilityPlus
{
    /// <summary>
    /// Visibility Plus: makes HOPOs stand out Clone Hero / Guitar Hero style (bright white glowing top, bigger glow),
    /// optionally gives strum notes a dark ring, and reduces beat-line shimmer with MSAA on the highway camera.
    /// Visual only: note timing, hit windows and scoring are untouched.
    /// </summary>
    [BepInPlugin(Guid, "Visibility Plus", "0.3.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "local.stagetour.visibilityplus";
        internal static ManualLogSource Logger;

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> HopoWhiteCap;
        internal static ConfigEntry<float> HopoCapSize;
        internal static ConfigEntry<float> HopoCapBrightness;
        internal static ConfigEntry<float> HopoGlowScale;
        internal static ConfigEntry<bool> StrumDarkRing;
        internal static ConfigEntry<float> StrumRingOpacity;
        internal static ConfigEntry<int> HighwayMsaa;
        internal static ConfigEntry<float> BeatlineThickness;
        internal static ConfigEntry<bool> DevScreenshotHotkey;

        public override void Load()
        {
            Logger = Log;

            Enabled = Config.Bind("General", "Enabled", true,
                "Master switch (also in the profile settings and pause menus). Caps/rings, MSAA and beat lines switch instantly; note models from the next song.");
            HopoWhiteCap = Config.Bind("HOPO", "WhiteCap", true,
                "Give HOPO notes a bright white glowing top (Clone Hero / Guitar Hero style).");
            HopoCapSize = Config.Bind("HOPO", "CapSize", 0.62f,
                new ConfigDescription("Size of the white top relative to the note width.", new AcceptableValueRange<float>(0.2f, 1.0f)));
            HopoCapBrightness = Config.Bind("HOPO", "CapBrightness", 0.8f,
                new ConfigDescription("Brightness of the white top.", new AcceptableValueRange<float>(0.1f, 1.0f)));
            HopoGlowScale = Config.Bind("HOPO", "GlowScale", 1.6f,
                new ConfigDescription("Size of the HOPO glow halo. 1 = vanilla.", new AcceptableValueRange<float>(1f, 3f)));

            StrumDarkRing = Config.Bind("Strum", "DarkRing", true,
                "Give strum notes a dark ring around the cap, so HOPOs (white) and strums (dark) contrast like in Clone Hero.");
            StrumRingOpacity = Config.Bind("Strum", "RingOpacity", 0.85f,
                new ConfigDescription("How dark the strum ring is.", new AcceptableValueRange<float>(0f, 1f)));

            HighwayMsaa = Config.Bind("Highway", "MSAA", 4,
                new ConfigDescription("Multisample anti-aliasing for the highway camera. Fixes flickering beat lines. 1 = off (vanilla).",
                    new AcceptableValueList<int>(1, 2, 4, 8)));
            BeatlineThickness = Config.Bind("Highway", "BeatlineThickness", 1.0f,
                new ConfigDescription("Beat line thickness multiplier. Slightly thicker lines shimmer less in the distance.",
                    new AcceptableValueRange<float>(0.5f, 3f)));

            DevScreenshotHotkey = Config.Bind("Dev", "ScreenshotHotkey", false,
                "Screenshot tool. F11 during a song: Highway Plus before/after pair. F12 during a song: Visibility Plus 'after' shot, then choose Restart Song and the matching vanilla 'before' shot is taken automatically.");

            if (DevScreenshotHotkey.Value) AddComponent<CaptureBehaviour>();
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Patches));
            harmony.PatchAll(typeof(VisibilityUi));
            Log.LogInfo("Visibility Plus 0.3.0 loaded");
        }
    }

    internal static class State
    {
        internal static void SetEnabled(bool on)
        {
            if (Plugin.Enabled.Value == on) return;
            Plugin.Enabled.Value = on; // saved to the config file
            try { NoteStyler.ApplyState(); HighwayClarity.ApplyAll(); }
            catch (Exception e) { Plugin.Logger.LogError("Toggling Visibility Plus failed: " + e); }
            Plugin.Logger.LogInfo($"[UI] Visibility Plus {(on ? "on" : "off")}");
        }
    }

    internal static class Patches
    {
        private static readonly HashSet<IntPtr> Applied = new();

        // Note model sets are loaded by the time a highway exists; swap in our styled copies before
        // the highway builds its instanced renderers.
        [HarmonyPatch(typeof(Highway), nameof(Highway.Awake))]
        [HarmonyPrefix]
        private static void HighwayAwakePrefix()
        {
            try { NoteStyler.ApplyOnce(); }
            catch (Exception e) { Plugin.Logger.LogError("Note styling failed: " + e); }
        }

        [HarmonyPatch(typeof(Highway), nameof(Highway.Uninitialize))]
        [HarmonyPostfix]
        private static void UninitPostfix(Highway __instance)
        {
            Applied.Remove(__instance.Pointer);
            CaptureBehaviour.OnHighwayUninitialized();
        }

        /// <summary>When the newest highway finished initializing (unscaled time).</summary>
        internal static float LastInitTime;

        [HarmonyPatch(typeof(Highway), nameof(Highway.OnDestroy))]
        [HarmonyPrefix]
        private static void DestroyPrefix(Highway __instance) => Applied.Remove(__instance.Pointer);

        [HarmonyPatch(typeof(Highway), nameof(Highway.LateUpdate))]
        [HarmonyPostfix]
        private static void LateUpdatePostfix(Highway __instance)
        {
            var key = __instance.Pointer;
            if (Applied.Contains(key)) return;
            try { if (!__instance._initialized) return; } catch { return; }
            Applied.Add(key);
            LastInitTime = Time.unscaledTime;
            try { HighwayClarity.Apply(__instance); }
            catch (Exception e) { Plugin.Logger.LogError("Highway clarity failed: " + e); }
        }
    }
}
