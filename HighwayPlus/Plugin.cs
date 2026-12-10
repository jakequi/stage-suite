using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;

namespace HighwayPlus
{
    /// <summary>
    /// Makes more of the highway visible.
    ///
    /// The game's highway mesh is ~70 units long and notes already spawn past its far end, but a screen-space
    /// mask (HighwayMask, a 1x512 "_MaskTexture" indexed by screen Y) hides everything above ~58% of the screen,
    /// i.e. only ~21 units past the strikeline. We move that mask's edge further up. Nothing about the camera,
    /// meshes, note timing, hit windows or scoring is changed.
    /// </summary>
    [BepInPlugin(Guid, "Highway Plus", "1.0.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "local.stagetour.highwayplus";
        internal static ManualLogSource Logger;

        internal static ConfigEntry<float> LengthMultiplier;
        internal static ConfigEntry<float> VisibleCutoffScreenY;
        internal static ConfigEntry<float> FarEndMargin;
        internal static ConfigEntry<bool> HotkeysEnabled;
        internal static ConfigEntry<int> ShorterKey;
        internal static ConfigEntry<int> LongerKey;
        internal static ConfigEntry<bool> VerboseLogging;

        public override void Load()
        {
            Logger = Log;

            LengthMultiplier = Config.Bind("Highway", "LengthMultiplier", 2.0f,
                new ConfigDescription(
                    "How much further ahead you can see along the highway. 1 = vanilla. " +
                    "Capped automatically at the end of the game's highway model (roughly 2.5x).",
                    new AcceptableValueRange<float>(SettingsUi.MinLength, SettingsUi.MaxLength)));
            VisibleCutoffScreenY = Config.Bind("Highway", "VisibleCutoffScreenY", 0f,
                new ConfigDescription(
                    "Override: exact screen height where the highway fades out (0 = bottom, 1 = top). " +
                    "0 = use LengthMultiplier. Vanilla is about 0.58.",
                    new AcceptableValueRange<float>(0f, 1f)));
            FarEndMargin = Config.Bind("Highway", "FarEndMargin", 0.04f,
                new ConfigDescription(
                    "Fraction of the highway model kept hidden at its far end so its hard edge never shows.",
                    new AcceptableValueRange<float>(0f, 0.5f)));
            HotkeysEnabled = Config.Bind("Hotkeys", "Enabled", true,
                "Keyboard shortcuts to change Highway Length during a song.");
            ShorterKey = Config.Bind("Hotkeys", "ShorterKey", 0x78,
                "Windows virtual-key code for 'shorter' (0x78 = 120 = F9).");
            LongerKey = Config.Bind("Hotkeys", "LongerKey", 0x79,
                "Windows virtual-key code for 'longer' (0x79 = 121 = F10).");
            VerboseLogging = Config.Bind("Debug", "VerboseLogging", false,
                "Log the computed cut-off each time a highway is set up.");

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Patches));
            harmony.PatchAll(typeof(SettingsUi));
            Log.LogInfo($"Highway Plus {MyPluginInfo} loaded (length x{LengthMultiplier.Value}).");
        }

        private const string MyPluginInfo = "1.0.0";
    }

    internal static class Patches
    {
        // NOTE: Highway.Initialize(ref HighwayConfig) must NOT be patched: Il2CppInterop's trampoline
        // corrupts the by-ref non-blittable struct and the game NREs in FretArray.BuildFrets.
        private static readonly HashSet<IntPtr> Applied = new();

        [HarmonyPatch(typeof(Highway), nameof(Highway.Uninitialize))]
        [HarmonyPostfix]
        private static void HighwayUninitializePostfix(Highway __instance) => Applied.Remove(__instance.Pointer);

        [HarmonyPatch(typeof(Highway), nameof(Highway.OnDestroy))]
        [HarmonyPrefix]
        private static void HighwayOnDestroyPrefix(Highway __instance) => Applied.Remove(__instance.Pointer);

        // Apply once per initialised highway, after the game has fully set it up.
        [HarmonyPatch(typeof(Highway), nameof(Highway.LateUpdate))]
        [HarmonyPostfix]
        private static void HighwayLateUpdatePostfix(Highway __instance)
        {
            try { SettingsUi.PollHotkeys(); } catch (Exception e) { Plugin.Logger.LogError("Hotkeys failed: " + e); }
            var key = __instance.Pointer;
            // Overlays may be created later (e.g. when star power starts): re-apply the stretch now and then.
            if (Applied.Contains(key) && Time.frameCount % 30 == 0)
                try { OverlayStretch.Maintain(__instance); } catch (Exception e) { Plugin.Logger.LogError("Overlay stretch failed: " + e); }
            if (Applied.Contains(key)) return;
            bool ready;
            try { ready = __instance._initialized; } catch { return; }
            if (!ready) return;
            Applied.Add(key);

            try { HighwayMask.Apply(__instance); }
            catch (Exception e) { Plugin.Logger.LogError("Highway mask patch failed: " + e); }
        }
    }
}
