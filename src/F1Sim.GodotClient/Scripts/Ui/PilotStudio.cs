using System;
using System.Globalization;
using F1Sim.Career;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Shared character form. All edits are made on a draft until the player confirms.</summary>
public abstract partial class PilotStudio : StudioPage
{
    protected PilotProfile Draft = new();
    protected static readonly Color CreditGreen = new("2ECC71");
    protected static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    private PilotPortrait _portrait = null!;
    private Label _badge = null!;

    protected VBoxContainer Layout(string heading, bool helmet = false, string? clothing = null)
    {
        var row = Broadcast.HBox(22);
        row.CustomMinimumSize = new(0, 475);
        Body.AddChild(row);
        var card = Card(row, .82f);
        card.AddChild(Txt(helmet ? "ESTÚDIO   /   CAPACETE" : "CREDENCIAL   /   PILOTO", 19, Broadcast.Muted, true));
        _portrait = new PilotPortrait { Pilot = Draft, Helmet = helmet, Outfit = clothing };
        card.AddChild(_portrait);
        _badge = Txt("", 32, Broadcast.White, true);
        _badge.AddThemeFontOverride("font", Broadcast.Display);
        _badge.HorizontalAlignment = HorizontalAlignment.Center;
        card.AddChild(_badge);
        Redraw();
        var controls = Card(row, 1.44f);
        controls.AddChild(Txt(heading, 32, Broadcast.White, true));
        return controls;
    }

    protected void Redraw()
    {
        _portrait.QueueRedraw();
        _badge.Text = $"#{Draft.PermanentRaceNumber}   {Draft.FullName}";
    }

    protected static HBoxContainer Row(Container parent)
    {
        var row = Broadcast.HBox(16);
        parent.AddChild(row);
        return row;
    }

    protected static void Cell(Container parent, string title, Control input)
    {
        var column = Broadcast.VBox(6);
        column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        parent.AddChild(column);
        column.AddChild(Txt(title, 20, Broadcast.Muted, true));
        input.CustomMinimumSize = new(0, 55);
        input.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        input.AddThemeFontSizeOverride("font_size", 24);
        column.AddChild(input);
    }

    protected static LineEdit Entry(string id, string value, int length = 22)
    {
        var edit = new LineEdit
        {
            Name = id, Text = value, MaxLength = length, SelectAllOnFocus = true,
            VirtualKeyboardEnabled = true
        };
        edit.AddThemeStyleboxOverride("normal", Broadcast.Box(Broadcast.Ink, 12, 6, Broadcast.Line));
        edit.AddThemeStyleboxOverride("focus", Broadcast.Box(Colors.Transparent, 12, 6, Broadcast.Red));
        return edit;
    }

    private void Field(Container row, string id, string label, string value, Action<string> set)
    {
        var field = Entry(id, value);
        field.TextChanged += text => { set(text.Trim()); Redraw(); };
        Cell(row, label, field);
    }

    protected static OptionButton Pick(Container row, string id, string label, string[] items, int selected, Action<int> set)
    {
        var pick = new OptionButton { Name = id, FocusMode = FocusModeEnum.None, FitToLongestItem = false };
        for (int i = 0; i < items.Length; i++) pick.AddItem(items[i], i);
        pick.Selected = Math.Clamp(selected, 0, items.Length - 1);
        pick.ItemSelected += i => set((int)i);
        pick.AddThemeStyleboxOverride("normal", Broadcast.Box(Broadcast.Ink, 12, 6, Broadcast.Line));
        Cell(row, label, pick);
        return pick;
    }

    protected void SelectField(Container row, string id, string label, string[] values, string current, Action<string> set)
    {
        Pick(row, id, label, values, Array.IndexOf(values, current), i => { set(values[i]); Redraw(); });
    }

    private void Numeric(Container row, string id, string label, int value, int min, int max, Action<int> set)
    {
        var number = new SpinBox { Name = id, MinValue = min, MaxValue = max, Step = 1, Value = value };
        number.GetLineEdit().AddThemeFontSizeOverride("font_size", 23);
        number.ValueChanged += next => { set((int)next); Redraw(); };
        Cell(row, label, number);
    }

    protected void Identity(Container column, bool editing)
    {
        var p = Draft;
        var row = Row(column);
        Field(row, "FirstName", "Nome", p.FirstName, v => p.FirstName = v);
        Field(row, "LastName", "Sobrenome", p.LastName, v => p.LastName = v);
        row = Row(column);
        Field(row, "Nickname", "Apelido", p.Nickname, v => p.Nickname = v);
        Pick(row, "Gender", "Gênero", ["Masculino", "Feminino"], (int)p.Gender, v =>
        {
            p.Gender = (DriverGender)v;
            Redraw();
        });
        row = Row(column);
        Numeric(row, "HeightCm", "Altura (cm)", p.HeightCm, 150, 205, v => p.HeightCm = v);
        Numeric(row, "WeightKg", "Peso (kg)", p.WeightKg, 48, 105, v => p.WeightKg = v);
        if (!editing) Numeric(row, "RaceNumber", "Número permanente", p.PermanentRaceNumber, 2, 99, v => p.PermanentRaceNumber = v);
        row = Row(column);
        SelectField(row, "Voice", "Voz", ["Grave", "Média", "Aguda"], p.VoiceStyle, v => p.VoiceStyle = v);
        SelectField(row, "Celebration", "Comemoração", ["Punho ao alto", "Braços abertos", "Aceno", "Dança"],
            p.PodiumCelebrationStyle, v => p.PodiumCelebrationStyle = v);
        if (editing)
            column.AddChild(Txt($"Nascimento em {p.BirthDate:dd/MM/yyyy}   •   Número permanente {p.PermanentRaceNumber}", 20, Broadcast.Muted));
    }

    protected void Features(Container column)
    {
        var p = Draft;
        var row = Row(column);
        SelectField(row, "SkinTone", "Tom da pele", ["Claro", "Médio", "Moreno", "Escuro", "Retinto"], p.SkinTone, v => p.SkinTone = v);
        SelectField(row, "FaceShape", "Rosto", ["Quadrado", "Oval", "Redondo", "Fino"], p.FaceShape, v => p.FaceShape = v);
        row = Row(column);
        SelectField(row, "Eyes", "Olhos", ["Castanhos", "Verdes", "Azuis"], p.Eyes, v => p.Eyes = v);
        SelectField(row, "Eyebrows", "Sobrancelhas", ["Finas", "Retas", "Arqueadas"], p.Eyebrows, v => p.Eyebrows = v);
        row = Row(column);
        SelectField(row, "Nose", "Nariz", ["Fino", "Reto", "Largo"], p.Nose, v => p.Nose = v);
        SelectField(row, "Mouth", "Boca", ["Sorriso", "Discreta", "Neutra"], p.Mouth, v => p.Mouth = v);
        row = Row(column);
        SelectField(row, "Hair", "Cabelo", ["Curto", "Topete", "Raspado", "Cacheado", "Longo"], p.Hair, v => p.Hair = v);
        SelectField(row, "Beard", "Barba", ["Sem barba", "Bigode", "Cheia"], p.Beard, v => p.Beard = v);
    }

    protected bool HasName()
    {
        if (!string.IsNullOrWhiteSpace(Draft.FirstName) && !string.IsNullOrWhiteSpace(Draft.LastName)) return true;
        Status.Text = "Informe o nome e o sobrenome do piloto na aba Identidade.";
        return false;
    }
}
