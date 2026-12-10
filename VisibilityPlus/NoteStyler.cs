using System;
using System.Collections.Generic;
using RebirthClient.Common.Rendering;
using RebirthClient.Common.Visuals.Highway;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VisibilityPlus
{
    /// <summary>
    /// Guitar note models are instanced from NoteModelSetConfig.Types[style] (0 = Strum, 1 = HOPO, 2 = Tap); each entry
    /// is a ModelInfo prefab whose child ModelInfos are drawn as extra layers (the HOPO already has a glow card).
    /// The meshes aren't CPU-readable, so instead of recolouring them we swap in copies of the prefabs with extra
    /// overlay layers: a white glowing disc on HOPO tops, a larger glow halo, and a dark ring on strum tops.
    /// </summary>
    internal static class NoteStyler
    {
        private const int Strum = 0, Hopo = 1;
        private static bool _done;
        private static GameObject _root;
        private static Mesh _disc;
        private static Texture2D _capTex, _ringTex;
        private static Material _capMat, _ringMat;
        private static readonly List<(NoteModelSetConfig set, int index, ModelInfo original, ModelInfo styled)> Swaps = new();

        /// <summary>
        /// Follow the on/off toggle. The white caps and dark rings switch instantly (their materials are shared);
        /// the note models themselves (incl. the bigger glow) are read when a highway is built, i.e. next song/restart.
        /// </summary>
        internal static void ApplyState()
        {
            bool on = Plugin.Enabled.Value;
            if (Swaps.Count > 0) SetStyled(on);
            float bright = on ? Plugin.HopoCapBrightness.Value : 0f; // additive: black = invisible
            if (_capMat != null) _capMat.SetColor("_BaseColor", new Color(bright, bright, bright, 1f));
            if (_ringMat != null) _ringMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, on ? Plugin.StrumRingOpacity.Value : 0f));
        }

        /// <summary>Switch between styled and vanilla note models (takes effect when the next highway is built).</summary>
        internal static void SetStyled(bool styled)
        {
            foreach (var s in Swaps)
                if (s.set != null) s.set.Types[s.index] = styled ? s.styled : s.original;
            Plugin.Logger.LogInfo($"[HOPO] note models -> {(styled ? "styled" : "vanilla")}");
        }

        internal static void ApplyOnce()
        {
            if (_done) return;
            var sets = Resources.FindObjectsOfTypeAll<NoteModelSetConfig>();
            if (sets == null || sets.Length == 0) return; // not loaded yet; try again on the next highway
            _done = true;

            // Borrow the HOPO glow card's material: it already supports the game's instanced renderer.
            Material cardMat = null;
            foreach (var set in sets)
            {
                if (!IsGuitar(set)) continue;
                var hopo = set.Types[Hopo];
                foreach (var part in hopo.GetComponentsInChildren<ModelInfo>(true))
                    if (part.gameObject != hopo.gameObject && part.Material != null) { cardMat = part.Material; break; }
                if (cardMat != null) break;
            }
            if (cardMat == null) { Plugin.Logger.LogWarning("[HOPO] couldn't find the HOPO glow material; nothing changed"); return; }

            BuildResources(cardMat);
            _root = new GameObject("VisibilityPlus_NoteModels");
            Object.DontDestroyOnLoad(_root);
            _root.hideFlags = HideFlags.HideAndDontSave;
            // The instancer bakes each part's transform (SubModel.BaseTransform), so the copies must sit at the origin
            // exactly like the prefab assets do. Keep the root inactive instead so they never show up in the scene.
            _root.SetActive(false);

            int hopos = 0, strums = 0;
            foreach (var set in sets)
            {
                if (!IsGuitar(set)) continue;
                var types = set.Types;
                if (Plugin.HopoWhiteCap.Value || Plugin.HopoGlowScale.Value > 1.001f)
                {
                    var copy = StyledCopy(types[Hopo], true);
                    if (copy != null) { Swaps.Add((set, Hopo, types[Hopo], copy)); types[Hopo] = copy; hopos++; }
                }
                if (Plugin.StrumDarkRing.Value && Plugin.StrumRingOpacity.Value > 0.001f)
                {
                    var copy = StyledCopy(types[Strum], false);
                    if (copy != null) { Swaps.Add((set, Strum, types[Strum], copy)); types[Strum] = copy; strums++; }
                }
            }
            Plugin.Logger.LogInfo($"[HOPO] styled {hopos} HOPO and {strums} strum note models");
            if (!Plugin.Enabled.Value) ApplyState();
        }

        // Guitar sets have exactly 3 styles (Strum/HOPO/Tap); skip the grey "missed" set.
        private static bool IsGuitar(NoteModelSetConfig set) =>
            set != null && set.name.Contains("Guitar") && !set.name.StartsWith("Missed") && set.Types != null && set.Types.Length >= 3;

        private static ModelInfo StyledCopy(ModelInfo original, bool hopo)
        {
            if (original == null || original.Mesh == null) return null;
            var go = Object.Instantiate(original.gameObject, _root.transform, false);
            go.name = original.gameObject.name + (hopo ? "_VisibilityPlus" : "_StrumPlus");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false; // never draw the copy itself
            var mi = go.GetComponent<ModelInfo>();

            // Top of the note in its own (mesh) space, and its width.
            var b = original.Mesh.bounds;
            float width = Mathf.Min(b.size.x, b.size.z);
            float top = b.max.y;

            if (hopo)
            {
                if (Plugin.HopoGlowScale.Value > 1.001f)
                    foreach (var part in go.GetComponentsInChildren<ModelInfo>(true))
                        if (part.gameObject != go) part.transform.localScale *= Plugin.HopoGlowScale.Value;
                if (Plugin.HopoWhiteCap.Value)
                    AddLayer(go, "VisibilityPlus_WhiteCap", _capMat, top + 0.004f, width * Plugin.HopoCapSize.Value);
            }
            else
            {
                AddLayer(go, "VisibilityPlus_DarkRing", _ringMat, top + 0.004f, width * 0.78f);
            }
            mi.UpdateProperties();
            return mi;
        }

        private static void AddLayer(GameObject parent, string name, Material mat, float y, float size)
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(parent.transform, false);
            layer.transform.localPosition = new Vector3(0f, y, 0f);
            layer.transform.localRotation = Quaternion.identity;
            layer.transform.localScale = new Vector3(size, 1f, size);
            var mf = layer.AddComponent<MeshFilter>();
            mf.sharedMesh = _disc;
            var mr = layer.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.enabled = false;
            var mi = layer.AddComponent<ModelInfo>();
            mi.Mesh = _disc;
            mi.Material = mat;
            mi.UpdateProperties();
        }

        private static void BuildResources(Material cardMat)
        {
            // Flat unit quad facing +Y.
            _disc = new Mesh { name = "VisibilityPlus_Disc" };
            _disc.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            _disc.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            _disc.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            _disc.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _disc.RecalculateBounds();
            _disc.hideFlags = HideFlags.DontUnloadUnusedAsset;

            // White glowing dome: solid centre, soft edge.
            _capTex = MakeTexture(128, (r) =>
            {
                float a = Mathf.Clamp01((1f - r) / 0.25f);
                a = a * a * (3f - 2f * a);
                return new Color(1f, 1f, 1f, a);
            });
            // Dark ring with transparent centre (alpha-blended).
            _ringTex = MakeTexture(128, (r) =>
            {
                float inner = Mathf.SmoothStep(0.52f, 0.62f, r);
                float outer = 1f - Mathf.SmoothStep(0.88f, 1f, r);
                return new Color(0f, 0f, 0f, inner * outer);
            });

            float bright = Plugin.HopoCapBrightness.Value;
            _capMat = new Material(cardMat) { name = "VisibilityPlus_WhiteCap" };
            _capMat.SetTexture("_BaseMap", _capTex);
            _capMat.SetColor("_BaseColor", new Color(bright, bright, bright, 1f));
            _capMat.SetFloat("_Cull", 0f);
            _capMat.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _ringMat = new Material(cardMat) { name = "VisibilityPlus_DarkRing" };
            _ringMat.SetTexture("_BaseMap", _ringTex);
            _ringMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, Plugin.StrumRingOpacity.Value));
            _ringMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _ringMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _ringMat.SetFloat("_Blend", 0f);
            _ringMat.SetFloat("_Cull", 0f);
            _ringMat.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        private static Texture2D MakeTexture(int size, Func<float, Color> f)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                t.SetPixel(x, y, f(Mathf.Sqrt(dx * dx + dy * dy)));
            }
            t.Apply(true);
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return t;
        }
    }
}
