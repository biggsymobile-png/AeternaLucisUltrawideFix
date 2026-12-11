using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AeternaLucisUltrawideInstaller;

internal static class Program
{
    private const string GameFolderName = "Aeterna Lucis";
    private const string GameExe = "Aeterna Lucis.exe";
    private const string ModFile = "AeternaLucisUltrawide.dll";

    private static int Main(string[] args)
    {
        Console.Title = "Aeterna Lucis Ultrawide Fix - Installer";
        Console.WriteLine("Aeterna Lucis Ultrawide Fix installer v" + Assembly.GetExecutingAssembly().GetName().Version?.ToString(3));
        Console.WriteLine();

        bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase) || a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
        bool quiet = args.Any(a => a.Equals("--quiet", StringComparison.OrdinalIgnoreCase));
        string pathArg = args.FirstOrDefault(a => !a.StartsWith("-") && !a.StartsWith("/"));

        int code;
        try
        {
            string game = ResolveGameFolder(pathArg);
            if (game == null)
            {
                Console.WriteLine("Could not find the game. Nothing was changed.");
                code = 1;
            }
            else
            {
                code = uninstall ? Uninstall(game) : Install(game);
            }
        }
        catch (Exception e)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("Error: " + e.Message);
            Console.ResetColor();
            code = 1;
        }

        if (!quiet)
        {
            Console.WriteLine();
            Console.WriteLine("Press any key to close.");
            try { Console.ReadKey(true); } catch { }
        }
        return code;
    }

    private static int Install(string game)
    {
        if (IsGameRunning())
        {
            Console.WriteLine("Aeterna Lucis is running. Close the game, then run the installer again.");
            return 1;
        }

        bool melonLoader = Directory.Exists(Path.Combine(game, "MelonLoader")) && File.Exists(Path.Combine(game, "version.dll"));
        if (!melonLoader)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("MelonLoader is not installed in this game folder. The mod needs MelonLoader 0.7 or newer.");
            Console.WriteLine("Install it first with the official MelonLoader installer (github.com/LavaGang/MelonLoader),");
            Console.WriteLine("run the game once, close it, then run this installer again.");
            Console.ResetColor();
            return 1;
        }

        string mods = Path.Combine(game, "Mods");
        Directory.CreateDirectory(mods);
        string target = Path.Combine(mods, ModFile);

        byte[] dll = ReadEmbeddedMod();

        if (File.Exists(target))
        {
            byte[] existing = File.ReadAllBytes(target);
            if (SHA256.HashData(existing).SequenceEqual(SHA256.HashData(dll)))
            {
                Console.WriteLine("This version is already installed:");
                Console.WriteLine("  " + target);
                return 0;
            }
            string backup = target + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Copy(target, backup);
            Console.WriteLine("Backed up the previous mod file to:");
            Console.WriteLine("  " + backup);
        }

        File.WriteAllBytes(target, dll);
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine("Installed:");
        Console.WriteLine("  " + target);
        Console.ResetColor();
        Console.WriteLine();
        Console.WriteLine("Settings are created on first launch in:");
        Console.WriteLine("  " + Path.Combine(game, "UserData", "MelonPreferences.cfg") + "  [AeternaLucisUltrawide]");
        return 0;
    }

    private static int Uninstall(string game)
    {
        if (IsGameRunning())
        {
            Console.WriteLine("Aeterna Lucis is running. Close the game, then run the uninstaller again.");
            return 1;
        }
        string target = Path.Combine(game, "Mods", ModFile);
        if (!File.Exists(target))
        {
            Console.WriteLine("The mod is not installed. Nothing was changed.");
            return 0;
        }
        string moved = target + ".removed-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        File.Move(target, moved);
        Console.WriteLine("Mod disabled. The file was kept as:");
        Console.WriteLine("  " + moved);
        Console.WriteLine("(MelonLoader only loads .dll files, so it no longer loads. Delete it whenever you like.)");
        return 0;
    }

    private static byte[] ReadEmbeddedMod()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ModFile)
                      ?? throw new InvalidOperationException("The mod is missing from this installer.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static bool IsGameRunning()
    {
        try { return System.Diagnostics.Process.GetProcessesByName("Aeterna Lucis").Length > 0; }
        catch { return false; }
    }

    private static bool IsGameFolder(string dir) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, GameExe));

    private static string ResolveGameFolder(string pathArg)
    {
        if (pathArg != null)
        {
            if (IsGameFolder(pathArg)) return Path.GetFullPath(pathArg);
            Console.WriteLine($"'{pathArg}' does not contain {GameExe}.");
        }

        // Next to the installer (dropped into the game folder).
        string here = AppContext.BaseDirectory;
        if (IsGameFolder(here)) return Path.GetFullPath(here);

        foreach (var lib in SteamLibraries())
        {
            string candidate = Path.Combine(lib, "steamapps", "common", GameFolderName);
            if (IsGameFolder(candidate))
            {
                Console.WriteLine("Found the game at:");
                Console.WriteLine("  " + candidate);
                Console.WriteLine();
                return candidate;
            }
        }

        Console.WriteLine("Could not find Aeterna Lucis automatically.");
        Console.Write("Paste the game folder path (the one with \"Aeterna Lucis.exe\"), or press Enter to cancel: ");
        string typed = Console.ReadLine()?.Trim().Trim('"');
        Console.WriteLine();
        return IsGameFolder(typed) ? Path.GetFullPath(typed) : null;
    }

    private static IEnumerable<string> SteamLibraries()
    {
        var roots = new List<string>();
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string p) roots.Add(p.Replace('/', '\\'));
                if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) is string p2) roots.Add(p2);
            }
        }
        catch { }
        roots.Add(@"C:\Program Files (x86)\Steam");

        var libs = new List<string>();
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            libs.Add(root);
            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        foreach (char d in "CDEFGH")
        {
            libs.Add($@"{d}:\SteamLibrary");
            libs.Add($@"{d}:\Steam");
        }
        return libs.Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
