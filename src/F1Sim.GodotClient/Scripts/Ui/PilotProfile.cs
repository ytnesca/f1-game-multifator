using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using F1Sim.Career;
using F1Sim.ModularDownload;

namespace F1Sim.GodotClient.Scripts;

/// <summary>The seed belongs to the save. Restoring it must not roll a new rookie season.</summary>
public sealed class PilotProfile
{
    public DateOnly BirthDate { get; set; }
    public uint DebutDraw { get; set; }
    public string FirstName { get; set; } = "Alex";
    public string LastName { get; set; } = "Silva";
    public string Nickname { get; set; } = "Alex";
    public DriverGender Gender { get; set; }
    public string SkinTone { get; set; } = "Médio";
    public string FaceShape { get; set; } = "Oval";
    public string Eyes { get; set; } = "Castanhos";
    public string Eyebrows { get; set; } = "Arqueadas";
    public string Nose { get; set; } = "Reto";
    public string Mouth { get; set; } = "Sorriso";
    public string Hair { get; set; } = "Curto";
    public string Beard { get; set; } = "Sem barba";
    public int HeightCm { get; set; } = 176;
    public int WeightKg { get; set; } = 72;
    public string VoiceStyle { get; set; } = "Média";
    public string PodiumCelebrationStyle { get; set; } = "Punho ao alto";
    public string CustomHelmetPreset { get; set; } = "Velocidade";
    public int PermanentRaceNumber { get; set; } = 27;
    public string HelmetFinish { get; set; } = "Fosco";
    public List<string> Palette { get; set; } = ["E91B3A", "F8FAFF", "182338"];
    public List<HelmetLayer> Layers { get; set; } = [new("Chevron", 1), new("Faixa", 2)];
    [JsonIgnore] public string FullName => $"{FirstName.Trim()} {LastName.Trim()}";

    public PilotCreationBuilder Build(MobileModularDownloadManager? downloads)
    {
        var builder = new PilotCreationBuilder(downloads);
        builder.Step1SubmitBirthDate(BirthDate, DebutDraw);
        builder.Step2FillRemaining16CustomizationFields(FirstName, LastName, Nickname, Gender,
            SkinTone, FaceShape, Eyes, Eyebrows, Nose, Mouth, Hair, Beard, HeightCm, WeightKg,
            VoiceStyle, PodiumCelebrationStyle, CustomHelmetPreset, PermanentRaceNumber);
        return builder;
    }

    public PilotProfile Draft()
    {
        var copy = (PilotProfile)MemberwiseClone();
        copy.Palette = [.. Palette];
        copy.Layers = Layers.Select(l => l with { }).ToList();
        return copy;
    }
}

public sealed record HelmetLayer(string Design, int ColorSlot);
