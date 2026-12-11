using System;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppManagers.Graphics;
using Il2CppUI.MainMenu;
using Il2CppUI.OptionsMenu;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

[assembly: MelonInfo(typeof(AeternaLucisUltrawide.Mod), "Aeterna Lucis Ultrawide Fix", "2.0.7", "biggsymobile-png")]
[assembly: MelonGame(null, "Aeterna Lucis")]

namespace AeternaLucisUltrawide
{
    public class Mod : MelonMod
    {
        internal static MelonLogger.Instance Log;
        private static bool _resolutionEnforced = true;
        private static string _lastDiag;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            Settings.Init();
            if (!Settings.Enabled.Value)
            {
                Log.Msg("Disabled in MelonPreferences.cfg (AeternaLucisUltrawide.Enabled = false).");
                return;
            }

            int ok = 0, failed = 0;
            void Patch(Type type, string method, Type[] args, string prefix = null, string postfix = null)
            {
                try
                {
                    var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
                    if (target == null) throw new MissingMethodException(type.Name, method);
                    HarmonyInstance.Patch(target,
                        prefix: prefix == null ? null : new HarmonyMethod(typeof(Hooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)),
                        postfix: postfix == null ? null : new HarmonyMethod(typeof(Hooks).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)));
                    ok++;
                }
                catch (Exception e)
                {
                    failed++;
                    Log.Warning($"Could not hook {type.Name}.{method}: {e.Message} (the game may have changed; that fix is skipped)");
                }
            }

            // Playfield: drive the game's own aspect system instead of fighting it.
            if (Settings.RemovePillarbox.Value)
            {
                Patch(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.Recalculate), null, prefix: nameof(Hooks.RecalculatePrefix), postfix: nameof(Hooks.RecalculatePostfix));
                Patch(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.ApplyViewportAspectRatio), new[] { typeof(float) }, prefix: nameof(Hooks.ApplyAspect1Prefix));
                if (Settings.KeepUiFrame16x9.Value)
                {
                    try
                    {
                        var getter = AccessTools.PropertyGetter(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.Rect16x9));
                        HarmonyInstance.Patch(getter, postfix: new HarmonyMethod(typeof(Hooks).GetMethod(nameof(Hooks.Rect16x9Postfix))));
                        ok++;
                    }
                    catch (Exception e) { failed++; Log.Warning($"Could not hook Rect16x9: {e.Message}"); }
                }
                Patch(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.ApplyViewportAspectRatio), new[] { typeof(float), typeof(float) }, prefix: nameof(Hooks.ApplyAspect2Prefix));
            }

            if (Settings.RemovePillarbox.Value && Settings.MainMenuBars.Value)
            {
                Patch(typeof(UIMainMenu), nameof(UIMainMenu.Awake), Type.EmptyTypes, postfix: nameof(Hooks.MainMenuAwakePostfix));
                Patch(typeof(UIMainMenu), nameof(UIMainMenu.OnDestroy), Type.EmptyTypes, postfix: nameof(Hooks.MainMenuDestroyPostfix));
            }

            // UI: react when the game frames a canvas, and when new UI first appears.
            if (Settings.WidenBackgrounds.Value)
            {
                Patch(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.ApplyFrame), new[] { typeof(Canvas) }, postfix: nameof(Hooks.ApplyFramePostfix));
                Patch(typeof(ViewportAspectRatio), nameof(ViewportAspectRatio.RemoveFrame), new[] { typeof(Canvas) }, postfix: nameof(Hooks.RemoveFramePostfix));
                if (Settings.WatchNewUI.Value)
                    Patch(typeof(Graphic), "OnEnable", Type.EmptyTypes, postfix: nameof(Hooks.GraphicOnEnablePostfix));
            }

            // UI scale: the game can reset the scaler (it restores its saved values when its frame is removed); keep it height-based.
            if (Settings.HeightBasedUIScale.Value)
            {
                try
                {
                    var setter = AccessTools.PropertySetter(typeof(CanvasScaler), nameof(CanvasScaler.matchWidthOrHeight));
                    HarmonyInstance.Patch(setter, prefix: new HarmonyMethod(typeof(Hooks).GetMethod(nameof(Hooks.MatchSetterPrefix))));
                    ok++;
                }
                catch (Exception e) { failed++; Log.Warning($"Could not hook CanvasScaler.matchWidthOrHeight: {e.Message}"); }
            }

            // Frame pacing.
            if (Settings.DisableDynamicResolution.Value)
                Patch(typeof(DynamicResolution), nameof(DynamicResolution.SetEnabled), new[] { typeof(bool) }, prefix: nameof(Hooks.DynResSetEnabledPrefix));

            if (Settings.ResolutionWidth.Value > 0 && Settings.ResolutionHeight.Value > 0)
                Patch(typeof(UIResolutionOption), nameof(UIResolutionOption.OnSelectItem), new[] { typeof(int) }, postfix: nameof(Hooks.ResolutionPickedPostfix));

            Log.Msg($"Hooks installed: {ok}" + (failed > 0 ? $", {failed} skipped (see warnings)" : "") + ".");
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            if (!Settings.Enabled.Value) return;
            ApplyForcedResolution();
        }

        public override void OnLateUpdate()
        {
            if (!Settings.Enabled.Value) return;

            int fps = Settings.TargetFrameRate.Value;
            if (fps > 0 && Application.targetFrameRate != fps) Application.targetFrameRate = fps;

            if (Settings.MainMenuBars.Value && Settings.RemovePillarbox.Value) PollPauseMenu();

            UiWidener.ProcessPending();
        }

        private static int _gmRetry;

        // Read the game's own "pause menu open" flag (no hook on the pause callback: hooking it crashed the game).
        private static void PollPauseMenu()
        {
            if (_gmRetry > 0) { _gmRetry--; return; }
            bool open;
            try
            {
                var gm = GameManager.Instance;
                if (gm == null) { _gmRetry = 60; open = false; }
                else open = gm._pauseMenuOpen || (Settings.InGameMenuBars.Value && gm._menuPaused);
            }
            catch { _gmRetry = 300; open = false; }
            if (open != _paused) SetPauseBars(open);
        }

        private static void ApplyForcedResolution()
        {
            int w = Settings.ResolutionWidth.Value, h = Settings.ResolutionHeight.Value;
            if (!_resolutionEnforced || w <= 0 || h <= 0) return;
            var mode = Settings.ResolveFullscreenMode();
            if (Screen.width == w && Screen.height == h && Screen.fullScreenMode == mode) return;
            Log.Msg($"Setting resolution {w}x{h} ({mode}).");
            Screen.SetResolution(w, h, mode);
        }

        internal static bool MenuBarsActive => _inMainMenu || _paused;
        private static bool _inMainMenu, _paused;

        internal static void SetMenuBars(bool on) => SetBarsState(on, _paused, on ? "Main menu" : "Left the main menu");
        internal static void SetPauseBars(bool on) => SetBarsState(_inMainMenu, on, on ? "Menu open" : "Back to gameplay");

        private static void SetBarsState(bool mainMenu, bool paused, string why)
        {
            bool before = MenuBarsActive;
            _inMainMenu = mainMenu;
            _paused = paused;
            if (MenuBarsActive == before) return;
            Log.Msg(MenuBarsActive ? $"{why}: using the game's 16:9 side bars." : $"{why}: full width.");
            try
            {
                var inst = ViewportAspectRatio._instance;
                if (inst != null) inst.Recalculate();
            }
            catch (Exception e) { Log.Warning($"Could not switch bars: {e.Message}"); }
        }

        internal static float TargetAspect()
        {
            if (MenuBarsActive)
            {
                try { return ViewportAspectRatio.DefaultAspectRatio; } catch { return 16f / 9f; }
            }
            float aspect = Settings.ViewportAspect.Value;
            if (aspect <= 0f)
            {
                float sw = Screen.width, sh = Screen.height;
                aspect = sh > 0 ? sw / sh : 16f / 9f;
            }
            float def = 16f / 9f;
            try { def = ViewportAspectRatio.DefaultAspectRatio; } catch { }
            // Never narrower than the game's default: tall screens keep the game's own handling.
            return Math.Max(aspect, def) + 0.0005f;
        }

        internal static void LogDiagnostics()
        {
            try
            {
                string d = $"Screen {Screen.width}x{Screen.height} | aspect target {ViewportAspectRatio._aspectRatio:0.####} " +
                           $"(default {ViewportAspectRatio.DefaultAspectRatio:0.####}, min {ViewportAspectRatio.MinAspectRatio:0.####}) | " +
                           $"viewport {Fmt(ViewportAspectRatio.ViewportRect)} | 16:9 rect {Fmt(ViewportAspectRatio.Rect16x9)} | " +
                           $"bars {ViewportAspectRatio.HasBars} | Hor+ {ViewportAspectRatio.HorPlusFactor:0.###} | " +
                           $"rescan {ViewportAspectRatio.RescanInterval:0.##}s | frame '{ViewportAspectRatio.FrameName}'";
                if (d == _lastDiag) return;
                _lastDiag = d;
                Log.Msg(d);
                if (ViewportAspectRatio.HasBars && Settings.RemovePillarbox.Value && !MenuBarsActive)
                    Log.Warning("The game still reports pillarbox bars after the override. Please send this log.");
            }
            catch (Exception e)
            {
                Log.Warning($"Diagnostics unavailable: {e.Message}");
            }
        }

        private static string Fmt(Rect r) => $"({r.x:0.###},{r.y:0.###} {r.width:0.###}x{r.height:0.###})";

        internal static void OnResolutionPicked() => _resolutionEnforced = false;
    }

    internal static class Hooks
    {
        private static bool _rescanApplied;

        internal static void RecalculatePrefix()
        {
            try { ViewportAspectRatio._aspectRatio = Mod.TargetAspect(); }
            catch (Exception e) { Mod.Log.Warning($"Aspect override failed: {e.Message}"); }
        }

        private static int _lastW, _lastH;
        private static float _lastAspect;

        internal static void RecalculatePostfix(ViewportAspectRatio __instance)
        {
            if (Settings.KeepUiFrame16x9.Value) Restore16x9Rect(__instance);

            float aspect;
            try { aspect = ViewportAspectRatio._aspectRatio; } catch { return; }
            if (Screen.width == _lastW && Screen.height == _lastH && Math.Abs(aspect - _lastAspect) < 1e-5f) return;
            _lastW = Screen.width; _lastH = Screen.height; _lastAspect = aspect;

            if (!_rescanApplied && Settings.RescanInterval.Value > 0f)
            {
                _rescanApplied = true;
                try { ViewportAspectRatio.RescanInterval = Settings.RescanInterval.Value; } catch { }
            }
            Mod.LogDiagnostics();
            UiWidener.RequeueAll(); // resolution or aspect changed: re-fit every known canvas
        }

        /// <summary>The true centred 16:9 area of the screen, as a 0-1 rect. Null when the screen is not wider than 16:9.</summary>
        internal static Rect? Desired16x9()
        {
            float sw = Screen.width, sh = Screen.height;
            if (sh <= 0) return null;
            float a = sw / sh, a16 = 16f / 9f;
            if (a <= a16 + 0.001f) return null;
            float r = a16 / a;
            return new Rect((1f - r) * 0.5f, 0f, r, 1f);
        }

        private static bool _loggedRect;

        // The game derives its UI "16:9 rect" from the same aspect value that sets the playfield viewport.
        // With the playfield at full width that rect became 21:9 and the UI frames/scalers zoomed in.
        // Put the rect back to the real centred 16:9 area and let the game re-frame its canvases.
        internal static void Restore16x9Rect(ViewportAspectRatio inst)
        {
            try
            {
                var want = Desired16x9();
                if (want == null) return;
                var cur = ViewportAspectRatio._Rect16x9_k__BackingField;
                var w = want.Value;
                if (Math.Abs(cur.x - w.x) < 1e-4f && Math.Abs(cur.width - w.width) < 1e-4f &&
                    Math.Abs(cur.y - w.y) < 1e-4f && Math.Abs(cur.height - w.height) < 1e-4f) return;

                ViewportAspectRatio._Rect16x9_k__BackingField = w;
                if (!_loggedRect)
                {
                    _loggedRect = true;
                    Mod.Log.Msg($"UI 16:9 rect restored to ({w.x:0.####},{w.y:0} {w.width:0.####}x{w.height:0}) while the playfield stays full width.");
                }
                if (inst != null)
                {
                    inst._framesApplied = false;
                    inst.ApplyToOverlayCanvases();
                }
            }
            catch (Exception e) { Mod.Log.Warning($"Could not restore the UI 16:9 rect: {e.Message}"); }
        }

        public static void Rect16x9Postfix(ref Rect __result)
        {
            var want = Desired16x9();
            if (want != null) __result = want.Value;
        }

        internal static void ApplyAspect1Prefix(ref float viewportAspectRatio)
        {
            viewportAspectRatio = Mod.TargetAspect();
        }

        internal static void ApplyAspect2Prefix(ref float widthRatio, ref float heightRatio)
        {
            widthRatio = Mod.TargetAspect();
            heightRatio = 1f;
        }

        private static int _framesLogged;

        internal static void ApplyFramePostfix(Canvas canvas)
        {
            try
            {
                if (_framesLogged < 8 || Settings.DebugLog.Value)
                {
                    _framesLogged++;
                    Mod.Log.Msg($"Game framed canvas '{canvas.name}'.");
                }
                UiWidener.Enqueue(canvas);
            }
            catch { }
        }

        internal static void RemoveFramePostfix(Canvas canvas)
        {
            try { UiWidener.Forget(canvas); } catch { }
        }

        internal static void GraphicOnEnablePostfix(Graphic __instance)
        {
            try { UiWidener.OnGraphicEnabled(__instance); } catch { }
        }

        public static void MatchSetterPrefix(CanvasScaler __instance, ref float value)
        {
            try
            {
                if (value < 0.999f && UiWidener.IsWide() &&
                    __instance.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize &&
                    __instance.screenMatchMode == CanvasScaler.ScreenMatchMode.MatchWidthOrHeight)
                    value = 1f;
            }
            catch { }
        }

        internal static void MainMenuAwakePostfix() => Mod.SetMenuBars(true);
        internal static void MainMenuDestroyPostfix() => Mod.SetMenuBars(false);

        internal static void DynResSetEnabledPrefix(ref bool enabled)
        {
            enabled = false;
        }

        internal static void ResolutionPickedPostfix()
        {
            Mod.OnResolutionPicked();
        }
    }
}
