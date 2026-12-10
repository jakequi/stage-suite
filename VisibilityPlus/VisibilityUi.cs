using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using RebirthClient.Common.Localization;
using RebirthClient.Common.Menu;
using RebirthClient.Common.Menu.PlayerPanels;
using UnityEngine;
using UnityEngine.Events;
using Object = UnityEngine.Object;

namespace VisibilityPlus
{
    /// <summary>
    /// Adds a "HOPO Glow" slider (1.0 = vanilla) to the player profile settings panel and the in-song pause menu,
    /// placed after Highway Plus's sliders when that mod is installed. One of the game's own sliders is copied.
    /// </summary>
    internal static class VisibilityUi
    {
        private const string CloneName = "VisibilityPlus_GlowSlider";
        private const string Label = "HOPO Glow";
        private static GameObject _template;

        private static void EnsureTemplate(SliderField orig)
        {
            if (_template != null || orig == null) return;
            var root = new GameObject("VisibilityPlus_Templates");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            _template = Object.Instantiate(orig.gameObject, root.transform, false);
            _template.name = "SliderTemplate";
        }

        private static void FindAnyTemplate()
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<ProfileSettingsPanelMenu>())
                if (p != null && p._trackSpeedSlider != null) { EnsureTemplate(p._trackSpeedSlider); return; }
            foreach (var f in Resources.FindObjectsOfTypeAll<SliderField>())
                if (f != null && !f.gameObject.name.StartsWith("VisibilityPlus")) { EnsureTemplate(f); Plugin.Logger.LogInfo($"[UI] slider template copied from '{f.gameObject.name}'"); return; }
        }

        // ---------- Profile settings panel ----------

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnInitialize))]
        [HarmonyPostfix, HarmonyPriority(Priority.Low)] // after Highway Plus adds its slider
        private static void PanelInitPostfix(ProfileSettingsPanelMenu __instance)
        {
            try
            {
                EnsureTemplate(__instance._trackSpeedSlider);
                var anchor = __instance._trackSpeedSlider != null ? __instance._trackSpeedSlider.transform : null;
                if (anchor == null || anchor.parent == null || _template == null) { Plugin.Logger.LogWarning("[UI] profile panel: no place for the slider"); return; }
                var hp = anchor.parent.Find("HighwayPlus_LengthSlider");
                if (hp != null) anchor = hp;
                if (anchor.parent.Find(CloneName) != null) return;
                var go = Create(anchor.parent, anchor.GetSiblingIndex() + 1, 0f);
                Plugin.Logger.LogInfo($"[UI] added HOPO Glow slider to the profile panel ({(go != null ? "ok" : "failed")})");
            }
            catch (Exception e) { Plugin.Logger.LogError("Adding profile slider failed: " + e); }
        }

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnRefresh))]
        [HarmonyPostfix]
        private static void PanelRefreshPostfix(ProfileSettingsPanelMenu __instance)
        {
            try
            {
                var t = __instance._trackSpeedSlider?.transform.parent?.Find(CloneName);
                t?.GetComponent<SliderField>()?.SetValueWithoutNotify(Plugin.Glow.Value);
            }
            catch (Exception e) { Plugin.Logger.LogError("Refreshing slider failed: " + e); }
        }

        // ---------- In-song pause menu ----------

        [HarmonyPatch(typeof(RebirthClient.Gameplay.Menu.PausePanelMenu), nameof(RebirthClient.Gameplay.Menu.PausePanelMenu.OnInitialize))]
        [HarmonyPostfix, HarmonyPriority(Priority.Low)] // after Highway Plus adds its sliders
        private static void PauseInitPostfix(RebirthClient.Gameplay.Menu.PausePanelMenu __instance)
        {
            try
            {
                if (_template == null) FindAnyTemplate();
                if (_template == null) { Plugin.Logger.LogWarning("[UI] no slider found to copy; pause-menu slider skipped"); return; }
                var navs = __instance.GetComponentsInChildren<Navigatable>(true);
                if (navs == null || navs.Length == 0) return;
                Navigatable last = null;
                foreach (var n in navs)
                    if (last == null || (n.transform.parent == last.transform.parent && n.transform.GetSiblingIndex() > last.transform.GetSiblingIndex()))
                        last = n;
                var container = last.transform.parent;
                if (container.Find(CloneName) != null) return;
                float width = last.GetComponent<RectTransform>() is RectTransform lr ? lr.rect.width : 0f;
                var go = Create(container, last.transform.GetSiblingIndex() + 1, width);
                Plugin.Logger.LogInfo($"[UI] added HOPO Glow slider to the pause menu ({(go != null ? "ok" : "failed")})");
            }
            catch (Exception e) { Plugin.Logger.LogError("Adding pause slider failed: " + e); }
        }

        // ---------- Shared ----------

        private static GameObject Create(Transform parent, int siblingIndex, float width)
        {
            var go = Object.Instantiate(_template, parent, false);
            go.name = CloneName;
            go.transform.SetSiblingIndex(siblingIndex);
            var field = go.GetComponent<SliderField>();
            if (field == null) { Object.Destroy(go); return null; }

            // Relabel: drop localisation so the game doesn't write its own label back over ours.
            bool labelled = false;
            foreach (var lt in go.GetComponentsInChildren<LocalizeText>(true))
            {
                var tmp = lt.GetComponent<TMPro.TMP_Text>();
                Object.Destroy(lt);
                if (!labelled && tmp != null && (field._valueText == null || tmp.Pointer != field._valueText.Pointer)) { tmp.text = Label; labelled = true; }
            }
            if (!labelled)
                foreach (var tmp in go.GetComponentsInChildren<TMPro.TMP_Text>(true))
                {
                    if (field._valueText != null && tmp.Pointer == field._valueText.Pointer) continue;
                    tmp.text = Label;
                    break;
                }

            if (width > 1f && go.GetComponent<RectTransform>() is RectTransform rt && Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x))
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);

            field._onValueChanged?.RemoveAllListeners();
            field.Initialize(
                Plugin.Glow.Value,
                DelegateSupport.ConvertDelegate<UnityAction<float>>(new Action<float>(State.SetGlow)),
                new Il2CppSystem.Nullable<float>(Plugin.MinGlow),
                new Il2CppSystem.Nullable<float>(Plugin.MaxGlow),
                new Il2CppSystem.Nullable<float>(Plugin.GlowStep),
                new Il2CppSystem.Nullable<int>(1),
                new Il2CppSystem.Nullable<bool>(false),
                null,
                new Il2CppSystem.Nullable<bool>(false));
            go.SetActive(true);
            return go;
        }
    }
}
