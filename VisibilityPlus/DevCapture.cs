using System;
using System.Collections;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VisibilityPlus
{
    /// <summary>
    /// Dev tool (off by default, [Dev] ScreenshotHotkey). Saves to BepInEx/screenshots.
    /// F11: Highway Plus before (x1.0) / after (your setting) pair, taken instantly; the setting is always restored.
    /// F12: Visibility Plus pair. Note models are only read when a highway is built, so: the styled "after" shot is
    /// taken now; on the next Restart Song the highway is built vanilla (no MSAA) and the "before" shot is taken at
    /// the same time into the song; the song after that is styled again.
    /// </summary>
    public class CaptureBehaviour : MonoBehaviour
    {
        public CaptureBehaviour(IntPtr ptr) : base(ptr) { }

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private bool _wasDown, _busy, _wasDown12;

        private enum VisState { Idle, WaitRestart, WaitBefore }
        private static VisState _vis;
        private static double _visSongTime;
        private static float _visUninitAt;
        private static string _visStamp;

        internal static void OnHighwayUninitialized()
        {
            if (_vis != VisState.WaitRestart) return;
            _visUninitAt = Time.unscaledTime;
            _vis = VisState.WaitBefore;
            Plugin.Logger.LogInfo($"[Capture] next highway is vanilla; 'before' shot at song time {_visSongTime:0.0}s");
        }

        private static Highway ActiveHighway()
        {
            foreach (var hw in Object.FindObjectsOfType<Highway>())
                if (hw != null && hw._initialized) return hw;
            return null;
        }

        private void Update()
        {
            bool down12 = Application.isFocused && (GetAsyncKeyState(0x7B) & 0x8000) != 0; // F12
            if (down12 && !_wasDown12 && !_busy && _vis == VisState.Idle)
            {
                if (Object.FindObjectsOfType<Highway>().Length == 0) Plugin.Logger.LogInfo("[Capture] start a song first");
                else this.StartCoroutine(VisAfter().WrapToIl2Cpp());
            }
            _wasDown12 = down12;
            if (_vis == VisState.WaitBefore && !_busy && Patches.LastInitTime > _visUninitAt)
            {
                var hw = ActiveHighway();
                if (hw != null && hw.VisualTime.ToSeconds() >= _visSongTime) this.StartCoroutine(VisBefore().WrapToIl2Cpp());
            }

            bool down = Application.isFocused && (GetAsyncKeyState(0x7A) & 0x8000) != 0; // F11
            if (down && !_wasDown && !_busy)
            {
                if (Object.FindObjectsOfType<Highway>().Length == 0) Plugin.Logger.LogInfo("[Capture] start a song first");
                else this.StartCoroutine(Run().WrapToIl2Cpp());
            }
            _wasDown = down;
        }

        private IEnumerator Run()
        {
            _busy = true;
            var setLength = AccessTools.Method("HighwayPlus.SettingsUi:SetLength");
            var entry = AccessTools.Field("HighwayPlus.Plugin:LengthMultiplier")?.GetValue(null) as BepInEx.Configuration.ConfigEntry<float>;
            if (setLength == null || entry == null) { Plugin.Logger.LogWarning("[Capture] Highway Plus not loaded"); _busy = false; yield break; }

            float restore = entry.Value <= 1.01f ? 2f : entry.Value;
            string dir = Path.Combine(Paths.BepInExRootPath, "screenshots");
            Directory.CreateDirectory(dir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            bool ok = true;

            setLength.Invoke(null, new object[] { 1.0f });
            yield return null; yield return null;
            yield return new WaitForEndOfFrame();
            ok &= Grab(Path.Combine(dir, $"highway_{stamp}_before_x1.0.png"));

            setLength.Invoke(null, new object[] { restore });
            yield return null; yield return null;
            yield return new WaitForEndOfFrame();
            ok &= Grab(Path.Combine(dir, $"highway_{stamp}_after_x{restore.ToString("0.0", CultureInfo.InvariantCulture)}.png"));

            Plugin.Logger.LogInfo(ok ? $"[Capture] saved before/after pair to {dir}" : "[Capture] failed (setting restored)");
            _busy = false;
        }

        private IEnumerator VisAfter()
        {
            _busy = true;
            var hw = ActiveHighway();
            if (hw == null || !Plugin.Enabled.Value) { Plugin.Logger.LogInfo("[Capture] needs a running song with Visibility Plus on"); _busy = false; yield break; }
            yield return new WaitForEndOfFrame();
            _visStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            _visSongTime = hw.VisualTime.ToSeconds();
            if (Grab(Path.Combine(Dir(), $"visibility_{_visStamp}_after.png")))
            {
                State.SetEnabled(false); // vanilla from the next highway on
                _vis = VisState.WaitRestart;
                Plugin.Logger.LogInfo($"[Capture] 'after' saved at song time {_visSongTime:0.0}s; now pause, choose Restart Song and don't pause again");
            }
            _busy = false;
        }

        private IEnumerator VisBefore()
        {
            _busy = true;
            yield return new WaitForEndOfFrame();
            Grab(Path.Combine(Dir(), $"visibility_{_visStamp}_before.png"));
            State.SetEnabled(true);
            _vis = VisState.Idle;
            Plugin.Logger.LogInfo("[Capture] 'before' saved; Visibility Plus is on again (note models from the next song/restart)");
            _busy = false;
        }

        private static string Dir()
        {
            string dir = Path.Combine(Paths.BepInExRootPath, "screenshots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static bool Grab(string path)
        {
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                var bytes = ImageConversion.EncodeToPNG(tex);
                Object.Destroy(tex);
                File.WriteAllBytes(path, bytes);
                return true;
            }
            catch (Exception e) { Plugin.Logger.LogError($"[Capture] {Path.GetFileName(path)}: {e.Message}"); return false; }
        }
    }
}
