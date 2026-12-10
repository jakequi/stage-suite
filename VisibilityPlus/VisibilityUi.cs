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
    /// Adds a "Visibility Plus" on/off toggle to the player profile settings panel and the in-song pause menu,
    /// placed after Highway Plus's sliders when that mod is installed. The game's own toggle (Lefty Flip) is copied.
    /// </summary>
    internal static class VisibilityUi
    {
        private const string CloneName = "VisibilityPlus_Toggle";
        private const string Label = "Visibility Plus";
        private static GameObject _template;

        private static void EnsureTemplate(ToggleField orig)
        {
            if (_template != null || orig == null) return;
            var root = new GameObject("VisibilityPlus_Templates");
            root.SetActive(false);
            Object.DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideAndDontSave;
            _template = Object.Instantiate(orig.gameObject, root.transform, false);
            _template.name = "ToggleTemplate";
        }

        private static void FindAnyTemplate()
        {
            foreach (var p in Resources.FindObjectsOfTypeAll<ProfileSettingsPanelMenu>())
                if (p != null && p._leftyFlipToggle != null) { EnsureTemplate(p._leftyFlipToggle); return; }
            foreach (var t in Resources.FindObjectsOfTypeAll<ToggleField>())
                if (t != null && !t.gameObject.name.StartsWith("VisibilityPlus")) { EnsureTemplate(t); Plugin.Logger.LogInfo($"[UI] toggle template copied from '{t.gameObject.name}'"); return; }
        }

        // ---------- Profile settings panel ----------

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnInitialize))]
        [HarmonyPostfix, HarmonyPriority(Priority.Low)] // after Highway Plus adds its slider
        private static void PanelInitPostfix(ProfileSettingsPanelMenu __instance)
        {
            try
            {
                EnsureTemplate(__instance._leftyFlipToggle);
                var anchor = __instance._trackSpeedSlider != null ? __instance._trackSpeedSlider.transform : null;
                if (anchor == null || anchor.parent == null || _template == null) { Plugin.Logger.LogWarning("[UI] profile panel: no place for the toggle"); return; }
                var hp = anchor.parent.Find("HighwayPlus_LengthSlider");
                if (hp != null) anchor = hp;
                if (anchor.parent.Find(CloneName) != null) return;
                var go = Create(anchor.parent, anchor.GetSiblingIndex() + 1, 0f);
                Plugin.Logger.LogInfo($"[UI] added Visibility Plus toggle to the profile panel ({(go != null ? "ok" : "failed")})");
            }
            catch (Exception e) { Plugin.Logger.LogError("Adding profile toggle failed: " + e); }
        }

        [HarmonyPatch(typeof(ProfileSettingsPanelMenu), nameof(ProfileSettingsPanelMenu.OnRefresh))]
        [HarmonyPostfix]
        private static void PanelRefreshPostfix(ProfileSettingsPanelMenu __instance)
        {
            try
            {
                var t = __instance._trackSpeedSlider?.transform.parent?.Find(CloneName);
                t?.GetComponent<ToggleField>()?.SetValueWithoutNotify(Plugin.Enabled.Value);
            }
            catch (Exception e) { Plugin.Logger.LogError("Refreshing toggle failed: " + e); }
        }

        // ---------- In-song pause menu ----------

        [HarmonyPatch(typeof(RebirthClient.Gameplay.Menu.PausePanelMenu), nameof(RebirthClient.Gameplay.Menu.PausePanelMenu.OnInitialize))]
        [HarmonyPostfix, HarmonyPriority(Priority.Low)] // after Highway Plus adds its sliders
        private static void PauseInitPostfix(RebirthClient.Gameplay.Menu.PausePanelMenu __instance)
        {
            try
            {
                if (_template == null) FindAnyTemplate();
                if (_template == null) { Plugin.Logger.LogWarning("[UI] no toggle found to copy; pause-menu toggle skipped"); return; }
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
                Plugin.Logger.LogInfo($"[UI] added Visibility Plus toggle to the pause menu ({(go != null ? "ok" : "failed")})");
            }
            catch (Exception e) { Plugin.Logger.LogError("Adding pause toggle failed: " + e); }
        }

        // ---------- Shared ----------

        private static GameObject Create(Transform parent, int siblingIndex, float width)
        {
            var go = Object.Instantiate(_template, parent, false);
            go.name = CloneName;
            go.transform.SetSiblingIndex(siblingIndex);
            var field = go.GetComponent<ToggleField>();
            if (field == null) { Object.Destroy(go); return null; }

            // Relabel: drop localisation so the game doesn't write "Lefty Flip" back over our label.
            TMPro.TMP_Text label = null;
            foreach (var lt in go.GetComponentsInChildren<LocalizeText>(true))
            {
                var tmp = lt.GetComponent<TMPro.TMP_Text>();
                Object.Destroy(lt);
                if (label == null && tmp != null) label = tmp;
            }
            if (label == null)
                foreach (var tmp in go.GetComponentsInChildren<TMPro.TMP_Text>(true)) { label = tmp; break; }
            if (label != null) label.text = Label;

            if (width > 1f && go.GetComponent<RectTransform>() is RectTransform rt && Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x))
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);

            field._onValueChanged?.RemoveAllListeners();
            field.Initialize(Plugin.Enabled.Value, DelegateSupport.ConvertDelegate<UnityAction<bool>>(new Action<bool>(State.SetEnabled)));
            go.SetActive(true);
            return go;
        }
    }
}
