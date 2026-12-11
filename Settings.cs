using System;
using System.Linq;
using MelonLoader;
using UnityEngine;

namespace AeternaLucisUltrawide
{
    internal static class Settings
    {
        private static MelonPreferences_Category _cat;

        public static MelonPreferences_Entry<bool> Enabled;
        public static MelonPreferences_Entry<int> ResolutionWidth;
        public static MelonPreferences_Entry<int> ResolutionHeight;
        public static MelonPreferences_Entry<string> FullscreenMode;
        public static MelonPreferences_Entry<float> ViewportAspect;
        public static MelonPreferences_Entry<bool> RemovePillarbox;
        public static MelonPreferences_Entry<bool> KeepUiFrame16x9;
        public static MelonPreferences_Entry<bool> HeightBasedUIScale;
        public static MelonPreferences_Entry<bool> WidenBackgrounds;
        public static MelonPreferences_Entry<string> ContentLayout;
        public static MelonPreferences_Entry<bool> HudToScreenEdges;
        public static MelonPreferences_Entry<bool> KeepArtwork16x9;
        public static MelonPreferences_Entry<string> ArtworkMode;
        public static MelonPreferences_Entry<bool> MainMenuBars;
        public static MelonPreferences_Entry<bool> InGameMenuBars;
        public static MelonPreferences_Entry<bool> WatchNewUI;
        public static MelonPreferences_Entry<bool> DisableFrameMask;
        public static MelonPreferences_Entry<string> BackgroundKeywords;
        public static MelonPreferences_Entry<string> ForceBackground;
        public static MelonPreferences_Entry<string> Exclude;
        public static MelonPreferences_Entry<bool> DisableDynamicResolution;
        public static MelonPreferences_Entry<float> RescanInterval;
        public static MelonPreferences_Entry<int> TargetFrameRate;
        public static MelonPreferences_Entry<bool> DebugLog;

        public static string[] BgKeywords = Array.Empty<string>();
        public static string[] ForceBg = Array.Empty<string>();
        public static string[] Excluded = Array.Empty<string>();

        public static void Init()
        {
            _cat = MelonPreferences.CreateCategory("AeternaLucisUltrawide", "Aeterna Lucis Ultrawide");

            Enabled = _cat.CreateEntry("Enabled", true, description: "Master switch for the whole mod.");

            ResolutionWidth = _cat.CreateEntry("ResolutionWidth", 0,
                description: "Resolution to force at startup. 0 = leave whatever the game uses (e.g. 3440).");
            ResolutionHeight = _cat.CreateEntry("ResolutionHeight", 0,
                description: "Resolution height to force at startup. 0 = leave whatever the game uses (e.g. 1440).");
            FullscreenMode = _cat.CreateEntry("FullscreenMode", "Keep",
                description: "Used with a forced resolution: Keep, Borderless, Exclusive or Windowed.");

            ViewportAspect = _cat.CreateEntry("ViewportAspect", 0f,
                description: "Widest aspect the playfield may use. 0 = match the screen. E.g. 2.3889 for 21:9 on a 32:9 screen.");
            RemovePillarbox = _cat.CreateEntry("RemovePillarbox", true,
                description: "Tell the game's own ViewportAspectRatio system to use the full width (removes its black bars, Hor+ view).");

            KeepUiFrame16x9 = _cat.CreateEntry("KeepUiFrame16x9", true,
                description: "Keep the game's UI frame and menu scaling at the real centred 16:9 area while the playfield uses the full width (fixes zoomed-in menus).");
            HeightBasedUIScale = _cat.CreateEntry("HeightBasedUIScale", true,
                description: "Scale menus and HUD from screen height so they keep their 16:9 size instead of zooming in on wide screens.");
            WidenBackgrounds = _cat.CreateEntry("WidenBackgrounds", true,
                description: "Stretch full-screen UI backgrounds (fades, black screens, dims, flashes, banners) to the full width.");
            ContentLayout = _cat.CreateEntry("ContentLayout", "Native",
                description: "Native = UI content keeps the game's layout (16:9 inside the game's frame, native layout elsewhere). Frame16x9 = force all UI content into a centred 16:9 area.");
            HudToScreenEdges = _cat.CreateEntry("HudToScreenEdges", false,
                description: "Let UI content anchored to the left/right edge move out to the screen edges instead of the 16:9 edges.");
            MainMenuBars = _cat.CreateEntry("MainMenuBars", true,
                description: "Use the game's own black side bars on the main menu and pause menu, whose cloud backdrop is only built for 16:9. Gameplay stays full width.");
            InGameMenuBars = _cat.CreateEntry("InGameMenuBars", true,
                description: "Also use 16:9 with black bars while in-game menus (map, progress, inventory screens) are open. Needs MainMenuBars.");
            ArtworkMode = _cat.CreateEntry("ArtworkMode", "Fill",
                description: "Full-screen artwork (menu backdrops): Fill = scale up keeping its shape to cover the width (crops a little top/bottom), Stretch = stretch to the width, Keep16x9 = leave it 16:9 in the centre.");
            KeepArtwork16x9 = _cat.CreateEntry("KeepArtwork16x9", true,
                description: "Used when ArtworkMode is Keep16x9, or for artwork that can't be filled: keep it in the centred 16:9 area.");
            WatchNewUI = _cat.CreateEntry("WatchNewUI", true,
                description: "Fix UI that is created after a scene loads (popups, quest-complete screen) the moment it first appears.");
            DisableFrameMask = _cat.CreateEntry("DisableFrameMask", true,
                description: "If the game's 16:9 UI frame clips its children, switch the clipping off so widened backgrounds show.");

            BackgroundKeywords = _cat.CreateEntry("BackgroundKeywords",
                "bg,background,black,blackout,fade,fader,dim,overlay,vignette,flash,backdrop,shade,curtain,darken,fill,tint,glow",
                description: "Object-name keywords (case-insensitive) that mark an image as a stretchable background.");
            ForceBackground = _cat.CreateEntry("ForceBackground", "",
                description: "Comma-separated names or path fragments (from UnityExplorer) that are always treated as backgrounds.");
            Exclude = _cat.CreateEntry("Exclude", "",
                description: "Comma-separated names or path fragments (from UnityExplorer) that the mod must never touch.");

            DisableDynamicResolution = _cat.CreateEntry("DisableDynamicResolution", true,
                description: "Keep the game's dynamic resolution off. It re-scales the render target from GPU timings, which causes uneven frame times at high refresh rates.");
            RescanInterval = _cat.CreateEntry("RescanInterval", 0f,
                description: "Seconds between the game's own periodic UI canvas rescans. 0 = keep the game's value. Higher = fewer periodic hitches.");
            TargetFrameRate = _cat.CreateEntry("TargetFrameRate", 0,
                description: "Force Application.targetFrameRate. 0 = leave the game's FPS limit alone. Ignored by Unity while VSync is on.");

            DebugLog = _cat.CreateEntry("DebugLog", false,
                description: "Log every UI object the mod changes, with its full path (match them up in UnityExplorer).");

            Parse();
        }

        private static void Parse()
        {
            BgKeywords = Split(BackgroundKeywords.Value);
            ForceBg = Split(ForceBackground.Value);
            Excluded = Split(Exclude.Value);
        }

        private static string[] Split(string s) =>
            string.IsNullOrWhiteSpace(s)
                ? Array.Empty<string>()
                : s.Split(',').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToArray();

        public static bool ArtworkModeIs(string mode) =>
            string.Equals((ArtworkMode.Value ?? "").Trim(), mode, StringComparison.OrdinalIgnoreCase);

        public static bool Frame16x9Content =>
            string.Equals(ContentLayout.Value, "Frame16x9", StringComparison.OrdinalIgnoreCase);

        public static FullScreenMode ResolveFullscreenMode()
        {
            switch ((FullscreenMode.Value ?? "").Trim().ToLowerInvariant())
            {
                case "borderless": return FullScreenMode.FullScreenWindow;
                case "exclusive": return FullScreenMode.ExclusiveFullScreen;
                case "windowed": return FullScreenMode.Windowed;
                default: return Screen.fullScreenMode;
            }
        }
    }
}
