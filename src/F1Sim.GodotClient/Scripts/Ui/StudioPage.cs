using System;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Shared frame for the paddock, career, setup and store screens.</summary>
public abstract partial class StudioPage : Control
{
    protected static GameAppState App => GameAppState.Current;
    protected abstract string Title { get; }
    protected virtual string ReturnTo => "MainMenu";
    protected VBoxContainer Body { get; private set; } = null!;
    protected Label Status { get; private set; } = null!;
    private ScrollContainer _scroll = null!;
    private Label _heading = null!;
    protected abstract void Build();

    public override void _Ready()
    {
        var area = Broadcast.Mount(this);
        var page = Broadcast.VBox(18);
        area.AddChild(page);
        var bar = Broadcast.HBox(22);
        page.AddChild(bar);
        bar.AddChild(new ColorRect { Color = Broadcast.Red, CustomMinimumSize = new(7, 0) });
        var mark = Broadcast.VBox(0);
        mark.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(mark);
        mark.AddChild(Broadcast.Text("F1SIM     /     " + (Name == "MultiplayerLobby" ? "MULTIPLAYER" :
            GetMeta("screen_id").AsString()[..2] + "     /     1950 – 2026"), 18, Broadcast.Muted, true));
        _heading = Broadcast.Text(Title, 41, Broadcast.White, true);
        mark.AddChild(_heading);
        var back = Btn("Back", "Voltar", Back);
        back.CustomMinimumSize = new(195, 60);
        back.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bar.AddChild(back);
        page.AddChild(new ColorRect { Color = Broadcast.Line, CustomMinimumSize = new(0, 2) });
        _scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        page.AddChild(_scroll);
        Body = Broadcast.VBox(16);
        Body.SizeFlagsHorizontal = Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        _scroll.AddChild(Body);
        Status = Txt("", 21, Broadcast.Muted, true);
        Status.CustomMinimumSize = new(0, 28);
        page.AddChild(Status);
        Build();
    }

    protected void Rebuild()
    {
        foreach (var node in Body.GetChildren())
        {
            Body.RemoveChild(node);
            node.QueueFree();
        }
        _heading.Text = Title;
        Status.Text = "";
        Build();
    }

    protected void Go(string name) => ScreenRouter.Go(this, name);
    protected virtual void Back() => Go(ReturnTo);

    public override void _UnhandledInput(InputEvent ev)
    {
        if (!ev.IsActionPressed("ui_cancel")) return;
        GetViewport().SetInputAsHandled();
        Back();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMGoBackRequest && IsInsideTree()) Back();
    }

    protected static Button Btn(string id, string label, Action click, bool primary = false)
    {
        var button = Broadcast.Button(label, click, primary);
        button.Name = id;
        return button;
    }

    protected static Label Txt(string text, int size = 23, Color? color = null, bool bold = false)
    {
        var label = Broadcast.Text(text, size, color, bold);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    protected static VBoxContainer Card(Container parent, float stretch = 1)
    {
        var panel = Broadcast.Panel(24);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panel.SizeFlagsStretchRatio = stretch;
        parent.AddChild(panel);
        var content = Broadcast.VBox(13);
        panel.AddChild(content);
        return content;
    }
}
