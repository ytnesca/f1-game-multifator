using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public static class ScreenRouter
{
    public const string SimulationPath = "res://Scenes/MainSimulation.tscn";

    public static bool HasArg(string flag) => Array.IndexOf(OS.GetCmdlineUserArgs(), flag) >= 0
        || Array.IndexOf(OS.GetCmdlineArgs(), flag) >= 0;

    public static void Go(Node source, string screen)
    {
        if (screen is "MainMenu" or "CareerHub" or "SessionStepWizard") GameAppState.Current.LeaveRace();
        Change(source, $"res://ui/screens/{screen}.tscn");
    }

    public static void Race(Node source)
    {
        GameAppState.Current.Racing = true;
        Change(source, SimulationPath);
    }

    public static void Change(Node source, string path)
    {
        if (!source.IsInsideTree()) return;
        var tree = source.GetTree();
        tree.Paused = false;
        var result = tree.ChangeSceneToFile(path);
        if (result != Error.Ok) throw new InvalidOperationException($"Falha ao abrir {path} ({result})");
    }
}
