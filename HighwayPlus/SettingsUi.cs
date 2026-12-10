using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using RebirthClient.Common.Localization;
using RebirthClient.Common.Menu;
using RebirthClient.Common.Menu.PlayerPanels;
using RebirthClient.Common.Players;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace HighwayPlus
{
    /// <summary>
    /// Adds a "Highway Length" slider right under the game's Track Speed slider (player profile panel),
    /// applies length/track-speed changes live during a song, and provides F9/F10 hotkeys as a fallback.
    /// </summary>
    internal static class SettingsUi
    {
        private const string CloneName = "HighwayPlus_LengthSlider";
        internal const float MinLength = 1.0f, MaxLength = 2.5f, Step = 0.1f;

        // ---------- Settings panel ----------

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnInitialize))]
        [HarmonyPostfix]
        private static void PanelInitPostfix(ProfileSettingsPanelMenu __instance)
        {
            try { AddLengthSlider(__instance); }
            catch (Exception e) { Plugin.Logger.LogError("Adding Highway Length slider failed: " + e); }
        }

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnRefresh))]
        [HarmonyPostfix]
        private static void PanelRefreshPostfix(ProfileSettingsPanelMenu __instance)
        {
            try
            {
                var f = FindClone(__instance);
                if (f != null) f.SetValueWithoutNotify(Plugin.LengthMultiplier.Value);
            }
            catch (Exception e) { Plugin.Logger.LogError("Refreshing Highway Length slider failed: " + e); }
        }

        private static SliderField FindClone(ProfileSettingsPanelMenu panel)
        {
            var orig = panel._trackSpeedSlider;
            if (orig == null || orig.transform.parent == null) return null;
            var t = orig.transform.parent.Find(CloneName);
            return t != null ? t.GetComponent<SliderField>() : null;
        }

        // A hidden, never-activated copy of the Track Speed slider, kept across scenes so we can build
        // sliders in the in-song pause menu (which has none of its own).
        private static GameObject _template;
        private static float _tsMin, _tsMax, _tsStep;
        private static int _tsDecimals;
        private static bool _tsPercent, _tsAllowZero;
        private static string _tsZeroKey;

        private static bool _forceDefaults;

        private static void EnsureTemplate(SliderField orig)
        {
            if (_template != null) return;
            var root = new GameObject("HighwayPlus_Templates");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            _template = Object.Instantiate(orig.gameObject, root.transform, false);
            _template.name = "TrackSpeedSliderTemplate";
            _tsMin = (float)orig.MinValue; _tsMax = (float)orig.MaxValue; _tsStep = (float)orig.StepSize;
            _tsDecimals = orig.DecimalPlaces; _tsPercent = orig._usePercentFormat;
            _tsZeroKey = orig.ZeroLocalizationKey; _tsAllowZero = orig._allowZeroBelowMin;
            // A prefab's serialized values may not be what the game sets at runtime; fall back to the game's known ones.
            if (_forceDefaults || _tsMax <= _tsMin || _tsStep <= 0f)
            {
                _tsMin = 5f; _tsMax = 25f; _tsStep = 0.5f; _tsDecimals = 1; _tsPercent = false;
                _tsZeroKey = "PlayerPanels.Menu.ProfileSettings.TrackSpeedAuto"; _tsAllowZero = true;
            }
            Plugin.Logger.LogInfo($"[UI] track speed slider: min={_tsMin} max={_tsMax} step={_tsStep} decimals={_tsDecimals} percent={_tsPercent} zeroKey='{_tsZeroKey}' allowZero={_tsAllowZero}");
        }

        /// <summary>The profile panel prefab is loaded even if the panel was never opened; copy its slider.</summary>
        private static void TemplateFromPrefab()
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<ProfileSettingsPanelMenu>())
            {
                var slider = p != null ? p._trackSpeedSlider : null;
                if (slider == null) continue;
                EnsureTemplate(slider);
                Plugin.Logger.LogInfo($"[UI] slider template taken from '{p.name}' (profile panel not opened yet)");
                return;
            }
            // The profile panel may not be loaded at all: any of the game's sliders has the same look, so copy one
            // and use Track Speed's known range (EnsureTemplate falls back to it when the values don't fit).
            foreach (var f in Resources.FindObjectsOfTypeAll<SliderField>())
            {
                if (f == null || f.gameObject.name.StartsWith("HighwayPlus")) continue;
                _forceDefaults = true;
                EnsureTemplate(f);
                Plugin.Logger.LogInfo($"[UI] slider template copied from '{f.gameObject.name}' (no profile panel loaded)");
                return;
            }
        }

        private static void AddLengthSlider(ProfileSettingsPanelMenu panel)
        {
            var orig = panel._trackSpeedSlider;
            if (orig == null) { Plugin.Logger.LogWarning("[UI] track speed slider not found on profile panel"); return; }
            EnsureTemplate(orig);
            if (FindClone(panel) != null) return;

            var go = Object.Instantiate(orig.gameObject, orig.transform.parent, false);
            go.transform.SetSiblingIndex(orig.transform.GetSiblingIndex() + 1);
            bool labelled = ConfigureLengthSlider(go);
            Plugin.Logger.LogInfo($"[UI] added Highway Length slider under Track Speed (labelled={labelled})");
        }

        private static bool ConfigureLengthSlider(GameObject go)
        {
            go.name = CloneName;
            var field = go.GetComponent<SliderField>();
            if (field == null) { Object.Destroy(go); return false; }

            bool labelled = Relabel(go, field, "Highway Length");

            field._onValueChanged?.RemoveAllListeners();
            var onChange = DelegateSupport.ConvertDelegate<UnityAction<float>>(new Action<float>(SetLength));
            field.Initialize(
                Mathf.Clamp(Plugin.LengthMultiplier.Value, MinLength, MaxLength),
                onChange,
                new Il2CppSystem.Nullable<float>(MinLength),
                new Il2CppSystem.Nullable<float>(MaxLength),
                new Il2CppSystem.Nullable<float>(Step),
                new Il2CppSystem.Nullable<int>(1),
                new Il2CppSystem.Nullable<bool>(false),
                null,
                new Il2CppSystem.Nullable<bool>(false));
            return labelled;
        }

        /// <summary>Strip localisation (so the game doesn't write its own label back) and set our label.</summary>
        private static bool Relabel(GameObject go, SliderField field, string text)
        {
            bool labelled = false;
            foreach (var lt in go.GetComponentsInChildren<LocalizeText>(true))
            {
                var tmp = lt.GetComponent<TMPro.TMP_Text>();
                Object.Destroy(lt);
                if (!labelled && tmp != null && (field._valueText == null || tmp.Pointer != field._valueText.Pointer))
                {
                    tmp.text = text;
                    labelled = true;
                }
            }
            if (!labelled)
            {
                foreach (var tmp in go.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    if (field._valueText != null && tmp.Pointer == field._valueText.Pointer) continue;
                    tmp.text = text;
                    labelled = true;
                    break;
                }
            }
            return labelled;
        }

        // ---------- In-song pause menu ----------

        [HarmonyPatch(typeof(RebirthClient.Gameplay.Menu.PausePanelMenu), nameof(RebirthClient.Gameplay.Menu.PausePanelMenu.OnInitialize))]
        [HarmonyPostfix]
        private static void PauseInitPostfix(RebirthClient.Gameplay.Menu.PausePanelMenu __instance)
        {
            try { AddPauseSliders(__instance); }
            catch (Exception e) { Plugin.Logger.LogError("Adding pause-menu sliders failed: " + e); }
        }

        private static void AddPauseSliders(PanelMenu panel)
        {
            if (_template == null) TemplateFromPrefab();
            if (_template == null) { Plugin.Logger.LogWarning("[UI] no Track Speed slider found to copy; pause sliders skipped"); return; }

            // Put our sliders after the pause menu's last button, in the same container.
            var navs = panel.GetComponentsInChildren<Navigatable>(true);
            if (navs == null || navs.Length == 0) { Plugin.Logger.LogWarning("[UI] pause menu has no navigatables"); return; }
            Navigatable last = null;
            foreach (var n in navs)
                if (last == null || (n.transform.parent == last.transform.parent && n.transform.GetSiblingIndex() > last.transform.GetSiblingIndex()))
                    last = n;
            var container = last.transform.parent;
            if (container.Find(CloneName) != null) return;
            float width = last.GetComponent<RectTransform>() is RectTransform lr ? lr.rect.width : 0f;

            // Track Speed (wired to this panel's player profile).
            var profile = panel.Player != null ? panel.Player.Profile : null;
            if (profile != null)
            {
                var ts = Object.Instantiate(_template, container, false);
                ts.name = "HighwayPlus_TrackSpeedSlider";
                ts.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
                FitWidth(ts, width);
                var f = ts.GetComponent<SliderField>();
                Relabel(ts, f, "Highway Speed"); // the template may be another slider (e.g. Song Speed)
                f._onValueChanged?.RemoveAllListeners();
                var p = profile;
                var set = DelegateSupport.ConvertDelegate<UnityAction<float>>(new Action<float>(v => p.TrackSpeed = v));
                f.Initialize(p.TrackSpeed, set,
                    new Il2CppSystem.Nullable<float>(_tsMin), new Il2CppSystem.Nullable<float>(_tsMax),
                    new Il2CppSystem.Nullable<float>(_tsStep), new Il2CppSystem.Nullable<int>(_tsDecimals),
                    new Il2CppSystem.Nullable<bool>(_tsPercent), _tsZeroKey, new Il2CppSystem.Nullable<bool>(_tsAllowZero));
                ts.SetActive(true);
            }

            // Highway Length.
            var hl = Object.Instantiate(_template, container, false);
            hl.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + (profile != null ? 2 : 1));
            FitWidth(hl, width);
            ConfigureLengthSlider(hl);
            hl.SetActive(true);

            Plugin.Logger.LogInfo($"[UI] added Track Speed{(profile != null ? "" : " (skipped: no profile)")} + Highway Length sliders to the pause menu (container '{container.name}')");
        }

        private static void FitWidth(GameObject go, float width)
        {
            if (width <= 1f) return;
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return;
            // Only meaningful when not stretched horizontally by anchors.
            if (Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x))
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }

        internal static void SetLength(float v)
        {
            v = Mathf.Clamp(Mathf.Round(v / Step) * Step, MinLength, MaxLength);
            if (Mathf.Approximately(v, Plugin.LengthMultiplier.Value)) return;
            Plugin.LengthMultiplier.Value = v; // BepInEx saves the config file on set
            int n = HighwayMask.ApplyAll();
            if (Plugin.VerboseLogging.Value) Plugin.Logger.LogInfo($"[UI] Highway Length -> x{v:0.0} (applied to {n} active highway(s))");
        }

        // ---------- Live track speed during a song ----------

        private static readonly List<(Highway hw, float before)> _speedSnapshot = new();

        [HarmonyPatch(typeof(Profile), nameof(Profile.TrackSpeed), MethodType.Setter)]
        [HarmonyPrefix]
        private static void TrackSpeedSetPrefix()
        {
            _speedSnapshot.Clear();
            try
            {
                foreach (var hw in Object.FindObjectsOfType<Highway>())
                {
                    if (hw == null || !hw._initialized || hw.Player == null) continue;
                    float helper = HighwaySpeedHelper.GetTrackSpeed(hw.Player);
                    // Only touch highways whose live speed still matches the profile value (same units).
                    if (Math.Abs(helper - hw.TrackSpeedSetting) < 1e-3) _speedSnapshot.Add((hw, helper));
                }
            }
            catch (Exception e) { Plugin.Logger.LogError("Track speed snapshot failed: " + e); }
        }

        [HarmonyPatch(typeof(Profile), nameof(Profile.TrackSpeed), MethodType.Setter)]
        [HarmonyPostfix]
        private static void TrackSpeedSetPostfix()
        {
            try
            {
                foreach (var (hw, before) in _speedSnapshot)
                {
                    if (hw == null) continue;
                    float now = HighwaySpeedHelper.GetTrackSpeed(hw.Player);
                    if (Math.Abs(now - before) < 1e-4) continue;
                    hw.TrackSpeedSetting = now;
                    Plugin.Logger.LogInfo($"[UI] live track speed {before:0.###} -> {now:0.###}");
                }
            }
            catch (Exception e) { Plugin.Logger.LogError("Live track speed failed: " + e); }
            _speedSnapshot.Clear();
        }

        // ---------- Hotkeys (F9 shorter / F10 longer) while a highway is on screen ----------

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private static int _lastFrame = -1;
        private static bool _downWasPressed, _upWasPressed;

        internal static void PollHotkeys()
        {
            if (!Plugin.HotkeysEnabled.Value || Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            if (!Application.isFocused) return;

            bool down = (GetAsyncKeyState((int)Plugin.ShorterKey.Value) & 0x8000) != 0;
            bool up = (GetAsyncKeyState((int)Plugin.LongerKey.Value) & 0x8000) != 0;
            if (down && !_downWasPressed) SetLength(Plugin.LengthMultiplier.Value - Step);
            if (up && !_upWasPressed) SetLength(Plugin.LengthMultiplier.Value + Step);
            _downWasPressed = down;
            _upWasPressed = up;
        }
    }
}
