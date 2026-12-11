using System;
using System.Collections.Generic;
using System.Text;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

namespace AeternaLucisUltrawide
{
    /// <summary>
    /// Widens full-screen UI backgrounds to the full screen width while keeping UI content where the game put it.
    ///
    /// Only nodes that span the full width (stretched across their parent, or sized to the 16:9 width) are visited;
    /// the walk stops at anything narrower, so a pass touches a handful of objects per canvas, not the whole tree.
    /// All changes are made through anchors (and sizeDelta for fixed-size 16:9 backgrounds), never anchoredPosition,
    /// so the game's own position tweens keep working. Original values are remembered, so a pass is idempotent and
    /// can be re-run whenever the resolution changes or new UI appears.
    /// </summary>
    internal static class UiWidener
    {
        private const float Aspect16x9 = 16f / 9f;
        private const int MaxDepth = 24;

        private struct NodeState
        {
            public Vector2 OrigMin, OrigMax, OrigSize;
            public Vector2 AppliedMin, AppliedMax, AppliedSize;
        }

        private struct Ctx
        {
            public float W;           // parent width in the parent's units (after any widening we did)
            public float W16;         // width of the 16:9 region in the same units
            public float WidenBy;     // how far a background must extend past the parent on each side to reach the screen edge
            public bool FrameDerived; // parent sits inside the game's 16:9 frame chain: content keeps 16:9 placement
            public float Extra => Math.Max(0f, (W - W16) * 0.5f);
        }

        private enum Kind { Container, Background, Artwork, Content }

        private static readonly Dictionary<int, NodeState> States = new();
        private static readonly Dictionary<int, Canvas> Known = new();
        private static readonly Dictionary<int, Canvas> Pending = new();
        private static readonly HashSet<int> SeenGraphics = new();
        private static readonly Dictionary<int, Behaviour> DisabledMasks = new();
        private static readonly List<int> Scratch = new();

        public static int ChangedThisPass;

        public static void Enqueue(Canvas canvas)
        {
            if (canvas == null) return;
            var root = canvas.rootCanvas;
            if (root == null || root.renderMode == RenderMode.WorldSpace) return;
            int id = root.GetInstanceID();
            Pending[id] = root;
            Known[id] = root;
        }

        public static void RequeueAll()
        {
            foreach (var kv in Known) Pending[kv.Key] = kv.Value;
        }

        public static void Forget(Canvas canvas)
        {
            // The game removed its frame from this canvas: re-run so the root-level context takes over.
            Enqueue(canvas);
        }

        /// <summary>Called from Graphic.OnEnable. Only the first enable of each graphic queues work.</summary>
        public static void OnGraphicEnabled(Graphic g)
        {
            if (!SeenGraphics.Add(g.GetInstanceID())) return;
            var c = g.canvas;
            if (c != null) Enqueue(c);
        }

        public static void ProcessPending()
        {
            if (Pending.Count == 0) return;
            Scratch.Clear();
            Scratch.AddRange(Pending.Keys);
            foreach (int id in Scratch)
            {
                var canvas = Pending[id];
                Pending.Remove(id);
                try
                {
                    if (canvas == null) { Known.Remove(id); continue; }
                    if (!ProcessRoot(canvas)) Pending[id] = canvas; // rect not laid out yet: retry next frame
                }
                catch (Exception e)
                {
                    Known.Remove(id);
                    Mod.Log.Warning($"UI pass failed on a canvas: {e.Message}");
                }
            }
        }

        private static bool ProcessRoot(Canvas canvas)
        {
            var root = canvas.transform.TryCast<RectTransform>();
            if (root == null) return true;
            if (FixScaler(canvas)) return false; // scale changed: lay out again next frame before widening
            var r = root.rect;
            if (r.width <= 1f || r.height <= 1f) return false;

            ChangedThisPass = 0;
            float w16 = Math.Min(r.width, r.height * Aspect16x9);

            RectTransform frame = null;
            try { frame = ViewportAspectRatio.FindFrame(root); } catch { /* method missing after an update: no frame */ }

            var barsRoot = BarsRoot();
            var rootCtx = new Ctx { W = r.width, W16 = w16, WidenBy = 0f, FrameDerived = false };

            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i).TryCast<RectTransform>();
                if (child == null) continue;
                if (barsRoot != null && child.gameObject == barsRoot) continue;

                if (frame != null && child.GetInstanceID() == frame.GetInstanceID())
                    ProcessFrame(root, frame);
                else
                    Visit(child, rootCtx, 0);
            }

            if (ChangedThisPass > 0 && Settings.DebugLog.Value)
                Mod.Log.Msg($"UI pass on '{canvas.name}': {ChangedThisPass} object(s) adjusted.");
            return true;
        }

        private static void ProcessFrame(RectTransform root, RectTransform frame)
        {
            // Screen width and frame width in frame-local units.
            float rootWorld = root.rect.width * Math.Abs(root.lossyScale.x);
            float frameScale = Math.Abs(frame.lossyScale.x);
            if (frameScale < 1e-6f) return;
            float frameW = frame.rect.width;
            float screenW = rootWorld / frameScale;
            float widenBy = Math.Max(0f, (screenW - frameW) * 0.5f);

            if (widenBy > 0.5f && Settings.DisableFrameMask.Value) DisableMask(frame);

            var ctx = new Ctx { W = frameW, W16 = frameW, WidenBy = widenBy, FrameDerived = true };
            for (int i = 0; i < frame.childCount; i++)
            {
                var child = frame.GetChild(i).TryCast<RectTransform>();
                if (child != null) Visit(child, ctx, 0);
            }
        }

        private static void Visit(RectTransform rt, Ctx ctx, int depth)
        {
            if (depth > MaxDepth) return;
            if (ctx.Extra < 0.5f && ctx.WidenBy < 0.5f) return; // nothing wider than 16:9 here

            int id = rt.GetInstanceID();
            var st = CurrentState(rt, id);
            Vector2 aMin = st.OrigMin, aMax = st.OrigMax, size = st.OrigSize;

            float scale = Math.Abs(rt.localScale.x);
            if (scale < 1e-4f) scale = 1f;
            float tol = Math.Max(2f, ctx.W16 * 0.02f);

            bool stretchX = Math.Abs(aMin.x) < 0.001f && Math.Abs(aMax.x - 1f) < 0.001f;
            float offMinX = rt.anchoredPosition.x - size.x * rt.pivot.x;
            bool fullStretch = stretchX && Math.Abs(size.x) <= tol && Math.Abs(offMinX) <= tol;
            bool pointX = Math.Abs(aMin.x - aMax.x) < 0.0001f;
            float widthInParent = size.x * scale;
            bool fixed16 = pointX && Math.Abs(widthInParent - ctx.W16) <= tol && widthInParent < ctx.W + 2f * ctx.WidenBy - 1f;
            bool spansWidth = fullStretch || fixed16;

            Kind kind = Classify(rt, spansWidth);

            Vector2 newMin = aMin, newMax = aMax, newSize = size;
            Ctx child = default;
            bool recurse = false;

            if (spansWidth && (kind == Kind.Background || kind == Kind.Container) && Settings.WidenBackgrounds.Value)
            {
                if (fullStretch)
                {
                    if (ctx.WidenBy > 0f && ctx.W > 1f)
                    {
                        newMin.x = -ctx.WidenBy / ctx.W;
                        newMax.x = 1f + ctx.WidenBy / ctx.W;
                    }
                    // else: parent is already full width and this node stretches with it.
                }
                else // fixed16
                {
                    if (ctx.Extra > 0f) { newMin.x = Remap(aMin.x, ctx); newMax.x = newMin.x; }
                    if (Math.Abs(rt.pivot.x - 0.5f) < 0.01f)
                        newSize.x = size.x + 2f * (ctx.Extra + ctx.WidenBy) / scale;
                }
                float fullW = ctx.W + 2f * ctx.WidenBy;
                child = new Ctx { W = fullW / scale, W16 = ctx.W16 / scale, WidenBy = 0f, FrameDerived = ctx.FrameDerived };
                recurse = true;
            }
            else if (spansWidth && kind == Kind.Artwork && Settings.ArtworkModeIs("Stretch") && Settings.WidenBackgrounds.Value)
            {
                if (fullStretch && ctx.WidenBy > 0f && ctx.W > 1f)
                {
                    newMin.x = -ctx.WidenBy / ctx.W;
                    newMax.x = 1f + ctx.WidenBy / ctx.W;
                }
                else if (fixed16 && Math.Abs(rt.pivot.x - 0.5f) < 0.01f)
                {
                    if (ctx.Extra > 0f) { newMin.x = Remap(aMin.x, ctx); newMax.x = newMin.x; }
                    newSize.x = size.x + 2f * (ctx.Extra + ctx.WidenBy) / scale;
                }
                LogArtwork(rt, "stretched to full width");
                child = new Ctx { W = (ctx.W + 2f * ctx.WidenBy) / scale, W16 = ctx.W16 / scale, WidenBy = 0f, FrameDerived = ctx.FrameDerived };
                recurse = true;
            }
            else if (spansWidth && kind == Kind.Artwork && Settings.ArtworkModeIs("Fill") && Settings.WidenBackgrounds.Value &&
                     fullStretch && rt.childCount == 0 &&
                     Math.Abs(aMin.y) < 0.001f && Math.Abs(aMax.y - 1f) < 0.001f && Math.Abs(size.y) <= tol)
            {
                // Scale the picture up (keeping its shape) until it covers the full width; a little of the top and bottom is cropped.
                float fullW = ctx.W + 2f * ctx.WidenBy;
                float k = ctx.W16 > 1f ? fullW / ctx.W16 : 1f;
                if (k > 1.001f)
                {
                    if (ctx.WidenBy > 0f && ctx.W > 1f)
                    {
                        newMin.x = -ctx.WidenBy / ctx.W;
                        newMax.x = 1f + ctx.WidenBy / ctx.W;
                    }
                    newMin.y = 0.5f - k * 0.5f;
                    newMax.y = 0.5f + k * 0.5f;
                    LogArtwork(rt, $"scaled x{k:0.###} to fill the width");
                }
            }
            else if (spansWidth && kind == Kind.Artwork)
            {
                if (ctx.Extra > 0f && Settings.KeepArtwork16x9.Value)
                {
                    newMin.x = Remap(aMin.x, ctx);
                    newMax.x = Remap(aMax.x, ctx);
                    LogArtwork(rt, "kept at 16:9");
                    child = new Ctx { W = ctx.W16 / scale, W16 = ctx.W16 / scale, WidenBy = (ctx.Extra + ctx.WidenBy) / scale, FrameDerived = true };
                }
                else
                {
                    child = new Ctx { W = ctx.W / scale, W16 = ctx.W16 / scale, WidenBy = ctx.WidenBy / scale, FrameDerived = ctx.FrameDerived };
                }
                recurse = true;
            }
            else
            {
                // Content (text, widgets, panels): keep its 16:9 placement where the game intended one.
                bool remap = ctx.Extra > 0f && (ctx.FrameDerived || Settings.Frame16x9Content);
                if (remap && Settings.HudToScreenEdges.Value && pointX && (aMin.x < 0.001f || aMin.x > 0.999f))
                    remap = false;
                if (remap)
                {
                    newMin.x = Remap(aMin.x, ctx);
                    newMax.x = Remap(aMax.x, ctx);
                }
            }

            Apply(rt, id, st, newMin, newMax, newSize, kind);

            if (!recurse) return;
            for (int i = 0; i < rt.childCount; i++)
            {
                var c = rt.GetChild(i).TryCast<RectTransform>();
                if (c != null) Visit(c, child, depth + 1);
            }
        }

        private static readonly HashSet<int> LoggedScalers = new();
        private static int _scalerLogs;

        internal static bool IsWide()
        {
            float h = Screen.height;
            return h > 0 && Screen.width / h > Aspect16x9 + 0.001f;
        }

        /// <summary>
        /// The game's canvases scale from screen width. On 16:9 that equals height, but on a wider screen the whole
        /// UI grows and runs off the bottom (the game's 16:9 frame used to hide this). Scale from height instead.
        /// Returns true if the scaler was changed.
        /// </summary>
        private static bool FixScaler(Canvas canvas)
        {
            if (!Settings.HeightBasedUIScale.Value || !IsWide()) return false;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler == null || scaler.uiScaleMode != CanvasScaler.ScaleMode.ScaleWithScreenSize) return false;

            int id = scaler.GetInstanceID();
            if (LoggedScalers.Add(id) && (_scalerLogs++ < 12 || Settings.DebugLog.Value))
                Mod.Log.Msg($"Canvas '{canvas.name}': {scaler.screenMatchMode}, match {scaler.matchWidthOrHeight:0.##}, ref {scaler.referenceResolution.x:0}x{scaler.referenceResolution.y:0}");

            bool changed = false;
            if (scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Shrink)
            {
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // Expand uses height on wide screens
                changed = true;
            }
            else if (scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.MatchWidthOrHeight && scaler.matchWidthOrHeight < 0.999f)
            {
                scaler.matchWidthOrHeight = 1f;
                changed = true;
            }
            return changed;
        }

        private static readonly HashSet<int> LoggedArtwork = new();

        private static void LogArtwork(RectTransform rt, string what)
        {
            if (LoggedArtwork.Add(rt.GetInstanceID()) && (LoggedArtwork.Count <= 20 || Settings.DebugLog.Value))
                Mod.Log.Msg($"Artwork '{PathOf(rt)}' {what}.");
        }

        /// <summary>Anchor that puts a point at the same place relative to the centred 16:9 region of a wider parent.</summary>
        private static float Remap(float a, Ctx ctx) => (a * ctx.W16 + ctx.Extra) / ctx.W;

        private static NodeState CurrentState(RectTransform rt, int id)
        {
            Vector2 min = rt.anchorMin, max = rt.anchorMax, size = rt.sizeDelta;
            if (States.TryGetValue(id, out var st) &&
                min == st.AppliedMin && max == st.AppliedMax && size == st.AppliedSize)
                return st; // our last values are still in place: originals are valid

            // First visit, or the game changed this object since: what is there now is the original.
            return new NodeState { OrigMin = min, OrigMax = max, OrigSize = size, AppliedMin = min, AppliedMax = max, AppliedSize = size };
        }

        private static void Apply(RectTransform rt, int id, NodeState st, Vector2 min, Vector2 max, Vector2 size, Kind kind)
        {
            bool changed = false;
            if (rt.anchorMin != min) { rt.anchorMin = min; changed = true; }
            if (rt.anchorMax != max) { rt.anchorMax = max; changed = true; }
            if (rt.sizeDelta != size) { rt.sizeDelta = size; changed = true; }

            st.AppliedMin = min; st.AppliedMax = max; st.AppliedSize = size;
            States[id] = st;

            if (changed)
            {
                ChangedThisPass++;
                if (Settings.DebugLog.Value)
                    Mod.Log.Msg($"  [{kind}] {PathOf(rt)}  anchors x {st.OrigMin.x:0.###}-{st.OrigMax.x:0.###} -> {min.x:0.###}-{max.x:0.###}" +
                                (size != st.OrigSize ? $", width {st.OrigSize.x:0.#} -> {size.x:0.#}" : ""));
            }
        }

        private static Kind Classify(RectTransform rt, bool spansWidth)
        {
            string name = rt.name ?? "";
            string lname = name.ToLowerInvariant();

            if (Settings.Excluded.Length > 0 && MatchesPath(rt, lname, Settings.Excluded)) return Kind.Content;
            if (!spansWidth) return Kind.Content;

            // Layout-driven or self-sizing objects manage their own children: leave them as content.
            if (rt.GetComponent<LayoutGroup>() != null || rt.GetComponent<AspectRatioFitter>() != null ||
                rt.GetComponent<ScrollRect>() != null)
                return Kind.Content;

            if (Settings.ForceBg.Length > 0 && MatchesPath(rt, lname, Settings.ForceBg)) return Kind.Background;

            var g = rt.GetComponent<Graphic>();
            if (g == null) return Kind.Container;

            string typeName = g.GetIl2CppType().Name;
            if (typeName.Contains("Text")) return Kind.Content; // Text, TextMeshProUGUI

            bool keyword = HasKeyword(lname);

            var img = g.TryCast<Image>();
            if (img != null)
            {
                var sprite = img.sprite;
                if (sprite == null || keyword) return Kind.Background;
                if (img.type == Image.Type.Sliced || img.type == Image.Type.Tiled) return Kind.Background;
                var tex = sprite.texture;
                if (tex != null && (tex.width <= 64 || tex.height <= 64)) return Kind.Background;
                return Kind.Artwork;
            }

            // Raw images and custom graphics (render textures, particle/trail overlays) are drawn to match the screen:
            // only plain fills or named backgrounds are widened, everything else is left where the game puts it.
            var raw = g.TryCast<RawImage>();
            if (raw != null)
                return raw.texture == null || keyword ? Kind.Background : Kind.Content;

            return keyword ? Kind.Background : Kind.Content;
        }

        private static bool HasKeyword(string lname)
        {
            foreach (var k in Settings.BgKeywords)
                if (lname.Contains(k)) return true;
            return false;
        }

        private static bool MatchesPath(RectTransform rt, string lname, string[] patterns)
        {
            string path = null;
            foreach (var p in patterns)
            {
                if (p.IndexOf('/') < 0)
                {
                    if (lname == p) return true;
                }
                else
                {
                    path ??= PathOf(rt).ToLowerInvariant();
                    if (path.Contains(p)) return true;
                }
            }
            return false;
        }

        private static void DisableMask(RectTransform frame)
        {
            int id = frame.GetInstanceID();
            if (DisabledMasks.ContainsKey(id)) return;
            Behaviour mask = frame.GetComponent<RectMask2D>();
            if (mask == null) mask = frame.GetComponent<Mask>();
            if (mask == null || !mask.enabled) return;
            mask.enabled = false;
            DisabledMasks[id] = mask;
            Mod.Log.Msg($"Switched off clipping on the game's 16:9 UI frame '{PathOf(frame)}'.");
        }

        private static GameObject BarsRoot()
        {
            try
            {
                var inst = ViewportAspectRatio._instance;
                return inst != null ? inst._barsRoot : null;
            }
            catch { return null; }
        }

        public static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            var p = t.parent;
            int guard = 0;
            while (p != null && guard++ < 32)
            {
                sb.Insert(0, p.name + "/");
                p = p.parent;
            }
            return sb.ToString();
        }
    }
}
