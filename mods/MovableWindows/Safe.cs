using System;
using MovableWindowsCore;
using UnityEngine;

/// <summary>
/// Central, rate-limited error logging. Uses LogWarning on purpose: error-level
/// logs may trigger the game's crash-report dialog. Each distinct error is logged once (LogGate).
/// </summary>
public static class Safe
{
    private static readonly LogGate gate = new LogGate(50);

    public static void Info(string message)
    {
        try { Debug.Log("[MovableWindows] " + message); } catch { }
    }

    public static void Log(string where, Exception e)
    {
        try
        {
            if (!gate.ShouldLog(LogGate.Key(where, e?.GetType().Name, e?.Message))) return;
            Debug.LogWarning("[MovableWindows] " + where + ": " + e);
        }
        catch
        {
            // logging must never throw
        }
    }
}
