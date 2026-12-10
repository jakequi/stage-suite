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
        private static Texture2D _capTex, _ringTex, _blankTex;
        private static Material _capMat, _ringMat;
        // Copies of the game's own HOPO glow card, enlarged; switched on one by one as HOPO Glow rises.
        // One set per distinct glow-card material (normal and star power HOPOs use different ones).
        private sealed class GlowSet
        {
            public Material Card;
            public Texture Src;
            public readonly Material[] Mats = new Material[2];
            public Color32[] Pixels;
            public Texture2D[] Dyn;
            public bool Failed;
        }
        private static readonly Dictionary<IntPtr, GlowSet> GlowSets = new();
        private static readonly List<(NoteModelSetConfig set, int index, ModelInfo original, ModelInfo styled)> Swaps = new();
        private const int TexSize = 128;

        /// <summary>
        /// Follow the HOPO Glow setting (1.0 = vanilla). The game overrides each note's colour as it draws it, so the
        /// strength of every layer is baked into its texture, and the textures are rewritten in place: notes already
        /// on the highway change immediately.
        /// </summary>
        internal static void ApplyState()
        {
            if (_capTex == null) return;
            float t = Plugin.GlowAmount; // 0 = off, 1 = max
            float cap = t > 0f ? 0.5f + 0.5f * t : 0f;
            float ring = t > 0f ? Plugin.StrumRingOpacity.Value : 0f;

            Fill(_capTex, r =>
            {
                float a = Mathf.Clamp01((1f - r) / 0.25f);
                a = a * a * (3f - 2f * a) * cap;
                return new Color(a, a, a, a);
            });
            int shown = ApplyGlow(t);
            Fill(_ringTex, r =>
            {
                float inner = Mathf.SmoothStep(0.52f, 0.62f, r);
                float outer = 1f - Mathf.SmoothStep(0.88f, 1f, r);
                return new Color(0f, 0f, 0f, inner * outer * ring);
            });
            if (Plugin.Verbose) Plugin.Logger.LogInfo($"[HOPO] glow x{Plugin.Glow.Value:0.0}: cap {cap:0.00}, glow layers {shown}, ring {ring:0.00}");
        }

        // ---------- Glow intensity ----------
        // The game's glow texture isn't CPU-readable, so it is copied once through a render texture into a readable
        // 512x512 version. Two enlarged glow layers then get their own copies, scaled to the exact strength:
        // layer 1 goes 0 -> full between 1.0 and 1.5, layer 2 adds 0 -> full between 1.5 and 2.0.
        private const int GlowRes = 512;
        private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32> _glowBuf;

        private static bool EnsureSmoothGlow(GlowSet g)
        {
            if (g.Pixels != null) return true;
            if (g.Failed || g.Src == null) return false;
            try
            {
                var rt = RenderTexture.GetTemporary(GlowRes, GlowRes, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                Graphics.Blit(g.Src, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var read = new Texture2D(GlowRes, GlowRes, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, GlowRes, GlowRes), 0, 0);
                read.Apply(false);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                var px = read.GetPixels32();
                g.Pixels = new Color32[px.Length];
                for (int i = 0; i < px.Length; i++) g.Pixels[i] = px[i];
                Object.Destroy(read);
                _glowBuf ??= new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(g.Pixels.Length);
                g.Dyn = new Texture2D[2];
                for (int i = 0; i < 2; i++)
                    g.Dyn[i] = new Texture2D(GlowRes, GlowRes, TextureFormat.RGBA32, true)
                        { wrapMode = g.Src.wrapMode, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontUnloadUnusedAsset };
                Plugin.Logger.LogInfo($"[HOPO] smooth glow ready for '{g.Card.name}' ({g.Src.name} {g.Src.width}x{g.Src.height} -> {GlowRes}x{GlowRes})");
                return true;
            }
            catch (Exception e)
            {
                g.Failed = true;
                Plugin.Logger.LogWarning($"[HOPO] smooth glow unavailable for '{g.Card.name}', using steps: {e.Message}");
                return false;
            }
        }

        private static int ApplyGlow(float t)
        {
            float[] k = { Mathf.Clamp01(t * 2f), Mathf.Clamp01(t * 2f - 1f) };
            int shown = 0;
            foreach (var g in GlowSets.Values)
            {
                bool smooth = EnsureSmoothGlow(g);
                for (int i = 0; i < 2; i++)
                {
                    var mat = g.Mats[i];
                    if (mat == null) continue;
                    if (k[i] <= 0.001f) { mat.SetTexture("_BaseMap", _blankTex); continue; }
                    shown++;
                    if (!smooth) { mat.SetTexture("_BaseMap", k[i] >= 0.5f ? g.Src : _blankTex); continue; }
                    float f = k[i];
                    var src = g.Pixels;
                    for (int p = 0; p < src.Length; p++)
                    {
                        var c = src[p];
                        _glowBuf[p] = new Color32((byte)(c.r * f), (byte)(c.g * f), (byte)(c.b * f), c.a);
                    }
                    g.Dyn[i].SetPixels32(_glowBuf);
                    g.Dyn[i].Apply(true);
                    mat.SetTexture("_BaseMap", g.Dyn[i]);
                }
            }
            return shown;
        }

        private static readonly Color[] Pixels = new Color[TexSize * TexSize];

        private static void Fill(Texture2D tex, Func<float, Color> f)
        {
            for (int y = 0; y < TexSize; y++)
            for (int x = 0; x < TexSize; x++)
            {
                float dx = (x + 0.5f) / TexSize * 2f - 1f, dy = (y + 0.5f) / TexSize * 2f - 1f;
                Pixels[y * TexSize + x] = f(Mathf.Sqrt(dx * dx + dy * dy));
            }
            tex.SetPixels(Pixels);
            tex.Apply(true);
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
                if (Plugin.HopoWhiteCap.Value || Plugin.HopoGlowScale.Value > 0.01f)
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
            ApplyState();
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
                // Bigger glow: enlarged copies of the game's own glow card (the original stays as it is).
                if (Plugin.HopoGlowScale.Value > 1.001f)
                    foreach (var part in go.GetComponentsInChildren<ModelInfo>(true))
                        if (part.gameObject != go && part.Mesh != null && part.Material != null)
                        {
                            AddGlowLayer(part, 0, Plugin.HopoGlowScale.Value);
                            AddGlowLayer(part, 1, Plugin.HopoGlowScale.Value);
                            break;
                        }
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

        private static void AddGlowLayer(ModelInfo card, int level, float scale)
        {
            if (!GlowSets.TryGetValue(card.Material.Pointer, out var g))
                GlowSets[card.Material.Pointer] = g = new GlowSet { Card = card.Material, Src = card.Material.GetTexture("_BaseMap") };
            if (g.Mats[level] == null)
                g.Mats[level] = new Material(card.Material) { name = $"VisibilityPlus_Glow{level}_{card.Material.name}", hideFlags = HideFlags.DontUnloadUnusedAsset };
            var glowMat = g.Mats[level];
            var t = card.transform;
            var layer = new GameObject("VisibilityPlus_Glow" + level);
            layer.transform.SetParent(t.parent, false);
            layer.transform.localPosition = t.localPosition;
            layer.transform.localRotation = t.localRotation;
            layer.transform.localScale = t.localScale * scale;
            var mf = layer.AddComponent<MeshFilter>();
            mf.sharedMesh = card.Mesh;
            var mr = layer.AddComponent<MeshRenderer>();
            mr.sharedMaterial = glowMat;
            mr.enabled = false;
            var mi = layer.AddComponent<ModelInfo>();
            mi.Mesh = card.Mesh;
            mi.Material = glowMat;
            mi.UpdateProperties();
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

            _capTex = NewTexture();
            _blankTex = NewTexture();
            Fill(_blankTex, r => new Color(0f, 0f, 0f, 0f));
            _ringTex = NewTexture();

            _capMat = new Material(cardMat) { name = "VisibilityPlus_WhiteCap" };
            _capMat.SetTexture("_BaseMap", _capTex);
            _capMat.SetColor("_BaseColor", Color.white);
            _capMat.SetFloat("_Cull", 0f);
            _capMat.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _ringMat = new Material(cardMat) { name = "VisibilityPlus_DarkRing" };
            _ringMat.SetTexture("_BaseMap", _ringTex);
            _ringMat.SetColor("_BaseColor", Color.white);
            _ringMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _ringMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _ringMat.SetFloat("_Blend", 0f);
            _ringMat.SetFloat("_Cull", 0f);
            _ringMat.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        private static Texture2D NewTexture()
        {
            var t = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            t.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return t;
        }
    }
}
