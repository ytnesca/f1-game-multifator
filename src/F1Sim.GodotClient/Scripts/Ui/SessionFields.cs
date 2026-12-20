using System;
using System.Collections.Generic;
using System.Linq;
using F1Sim.Core;
using Godot;

namespace F1Sim.GodotClient.Scripts;

internal static class SessionFields
{
    public static IEnumerable<string> Years()
    {
        for (int y = HistoricalSeasonRepository.LastSeasonYear; y >= HistoricalSeasonRepository.FirstSeasonYear; y--)
            yield return y.ToString();
    }

    public static IEnumerable<string> Stops(int year) => GameAppState.Current.Repository.GetCalendar(year).Rounds
        .Select(r => $"{r.Round:00}   /   {r.Locality}");

    public static OptionButton Choice(Container parent, string title, string id, IEnumerable<string> items, int selected, Action<int> change)
    {
        var column = Broadcast.VBox(5);
        column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        parent.AddChild(column);
        column.AddChild(Broadcast.Text(title.ToUpperInvariant(), 17, Broadcast.Muted, true));
        var picker = new OptionButton
        {
            Name = id, CustomMinimumSize = new Vector2(0, 58), FocusMode = Control.FocusModeEnum.None,
            FitToLongestItem = false, ClipText = true, MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        picker.AddThemeStyleboxOverride("normal", Broadcast.Box(Broadcast.Ink, 12, 7, Broadcast.Line));
        picker.AddThemeStyleboxOverride("hover", Broadcast.Box(Broadcast.Surface, 12, 7, Broadcast.Muted));
        picker.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        picker.AddThemeFontSizeOverride("font_size", 24);
        foreach (string text in items) picker.AddItem(text);
        if (picker.ItemCount > 0) picker.Selected = Math.Clamp(selected, 0, picker.ItemCount - 1);
        else picker.Disabled = true;
        picker.ItemSelected += index => change((int)index);
        column.AddChild(picker);
        return picker;
    }
}
