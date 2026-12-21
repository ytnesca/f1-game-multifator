using System;
using System.Linq;
using F1Sim.ModularDownload;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>The domain manager advances its local package model even between screens.</summary>
internal partial class PackageProgress : Node
{
    private double _elapsed;
    private bool _wasActive;

    public override void _Process(double delta)
    {
        if (!GameAppState.IsInitialized) return;
        _elapsed += delta;
        if (_elapsed < 0.25) return;
        float seconds = (float)_elapsed;
        _elapsed = 0;
        try
        {
            var downloads = GameAppState.Current.Downloads;
            if (!downloads.IsModularDownloadActive) { QueueFree(); return; }
            bool active = downloads.Packages.Any(p => p.State == ModularPackState.DownloadingInBackground);
            if (active) downloads.AdvanceBackgroundDownloads(seconds / 6f);
            else if (_wasActive) SettingsAndPackages.SaveDownloads(downloads);
            _wasActive = active;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"PackageProgress ignorou falha: {ex.Message}");
        }
    }
}
