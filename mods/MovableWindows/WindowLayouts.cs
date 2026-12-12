using System;
using System.IO;
using System.Runtime.CompilerServices;
using MovableWindowsCore;

/// <summary>
/// The remembered layouts and their file: mods/config/MovableWindows/layouts-&lt;PC&gt;.txt, one file per computer
/// (LayoutStore.FileNameFor), so every PC keeps its own window positions even when the Documents folder is
/// synchronised. Nothing is stored in save files: a save loads the same with or without the mod.
/// </summary>
public static class WindowLayouts
{
    private static LayoutStore store;
    private static string path;

    /// <summary>Self-test: start empty and never touch the file (the player's layouts stay as they are).</summary>
    public static bool MemoryOnly { get; private set; }

    public static void UseMemoryOnly() { MemoryOnly = true; store = new LayoutStore(); }

    /// <summary>The layouts; read from the file on first use. Never null.</summary>
    public static LayoutStore Store
    {
        get
        {
            if (store == null) Load();
            return store;
        }
    }

    private static void Load()
    {
        store = new LayoutStore();
        try
        {
            path = FilePath();
            if (File.Exists(path))
            {
                store = LayoutStore.Parse(File.ReadAllText(path));
            }
            Safe.Info("window layouts: " + store.Count + " remembered on this PC");
        }
        catch (Exception e)
        {
            Safe.Log("WindowLayouts.Load (starting with none)", e);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string FilePath() => Path.Combine(MovableWindowsConfig.ConfigFolder(), LayoutStore.FileNameFor(Environment.MachineName));

    /// <summary>Writes the file (temporary file first, so a crash mid-write never leaves half a file). Errors are logged only.</summary>
    public static void Save()
    {
        try
        {
            if (store == null || MemoryOnly) return;
            if (path == null) path = FilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, store.Serialize());
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
        catch (Exception e)
        {
            Safe.Log("WindowLayouts.Save", e);
        }
    }

    /// <summary>Options button: every window back to the game's placement, the file emptied.</summary>
    public static void ResetAll()
    {
        try
        {
            WindowMover.RestoreAllWindows();
            if (Store.Clear()) Save();
            Safe.Info("all window layouts reset");
        }
        catch (Exception e)
        {
            Safe.Log("WindowLayouts.ResetAll", e);
        }
    }
}
