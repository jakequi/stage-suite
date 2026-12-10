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
    [BepInPlugin(Guid, "Visibility Plus", "1.0.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "local.stagetour.visibilityplus";
        internal static ManualLogSource Logger;

        internal static ConfigEntry<float> Glow;
        internal const float MinGlow = 1.0f, MaxGlow = 2.0f, GlowStep = 0.1f;
        /// <summary>True when any effect is on (HOPO Glow above 1.0).</summary>
        internal static bool IsOn => Glow.Value > MinGlow + 0.001f;
        /// <summary>0 (vanilla) .. 1 (maximum).</summary>
        internal static float GlowAmount => Mathf.Clamp01((Glow.Value - MinGlow) / (MaxGlow - MinGlow));
        internal static ConfigEntry<bool> HopoWhiteCap;
        internal static ConfigEntry<float> HopoCapSize;
        internal static ConfigEntry<float> HopoGlowScale;
        internal static ConfigEntry<bool> StrumDarkRing;
        internal static ConfigEntry<float> StrumRingOpacity;
        internal static ConfigEntry<int> HighwayMsaa;
        internal static ConfigEntry<float> BeatlineThickness;
        internal static ConfigEntry<bool> DevScreenshotHotkey;
        internal static ConfigEntry<bool> VerboseLogging;
        internal static bool Verbose => VerboseLogging != null && VerboseLogging.Value;

        public override void Load()
        {
            Logger = Log;

            Glow = Config.Bind("General", "HopoGlow", 1.5f,
                new ConfigDescription("HOPO Glow (also in the profile settings and pause menus). 1.0 = vanilla, every effect off. " +
                    "Above 1.0 the HOPO glow gets stronger and the white cap, strum rings and anti-flicker are on. Applies instantly.",
                    new AcceptableValueRange<float>(MinGlow, MaxGlow)));
            HopoWhiteCap = Config.Bind("HOPO", "WhiteCap", true,
                "Give HOPO notes a bright white glowing top (Clone Hero / Guitar Hero style).");
            HopoCapSize = Config.Bind("HOPO", "CapSize", 0.62f,
                new ConfigDescription("Size of the white top relative to the note width.", new AcceptableValueRange<float>(0.2f, 1.0f)));
            HopoGlowScale = Config.Bind("HOPO", "GlowScale", 1.6f,
                new ConfigDescription("Size of the extra HOPO glow relative to the game's own glow. 1 = no extra glow.", new AcceptableValueRange<float>(1f, 3f)));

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
                "Screenshot tool. During a song, F11 saves a Highway Plus before/after pair and F12 a Visibility Plus before/after pair (BepInEx/screenshots).");

            VerboseLogging = Config.Bind("Debug", "VerboseLogging", false, "Log extra detail to BepInEx/LogOutput.log.");

            if (DevScreenshotHotkey.Value) AddComponent<CaptureBehaviour>();
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Patches));
            harmony.PatchAll(typeof(VisibilityUi));
            Log.LogInfo("Visibility Plus 1.0.0 loaded");
        }
    }

    internal static class State
    {
        internal static void SetGlow(float v)
        {
            v = Mathf.Clamp(Mathf.Round(v / Plugin.GlowStep) * Plugin.GlowStep, Plugin.MinGlow, Plugin.MaxGlow);
            if (Mathf.Approximately(Plugin.Glow.Value, v)) return;
            Plugin.Glow.Value = v; // saved to the config file
            try { NoteStyler.ApplyState(); HighwayClarity.ApplyAll(); }
            catch (Exception e) { Plugin.Logger.LogError("Changing HOPO Glow failed: " + e); }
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
        private static int _lastMaintain = -1;

        [HarmonyPatch(typeof(Highway), nameof(Highway.OnDestroy))]
        [HarmonyPrefix]
        private static void DestroyPrefix(Highway __instance) => Applied.Remove(__instance.Pointer);

        [HarmonyPatch(typeof(Highway), nameof(Highway.LateUpdate))]
        [HarmonyPostfix]
        private static void LateUpdatePostfix(Highway __instance)
        {
            if (Time.frameCount % 30 == 0 && Time.frameCount != _lastMaintain)
            {
                _lastMaintain = Time.frameCount;
                try { HighwayClarity.Maintain(); } catch (Exception e) { Plugin.Logger.LogError("MSAA maintenance failed: " + e); }
            }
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
