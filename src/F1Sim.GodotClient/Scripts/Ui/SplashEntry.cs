using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SplashEntry : Control
{
    private bool _ready;
    private bool _checking;
    private Label? _status;
    private Label? _prompt;

    public override void _Ready()
    {
        try
        {
            var theme = GD.Load<Theme>("res://ui/themes/Broadcast.tres");
            if (theme != null) GetWindow().Theme = theme;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"Falha ao aplicar tema Broadcast: {ex.Message}");
        }

        TranslationServer.SetLocale("pt_BR");
        if (ScreenRouter.HasArg("--smoke-test") || ScreenRouter.HasArg("--visual-test"))
        {
            Callable.From(() => ScreenRouter.Change(this, ScreenRouter.SimulationPath)).CallDeferred();
            return;
        }

        try
        {
            var area = Broadcast.Mount(this);
            BroadcastHero.Install(this, true);
            var column = Broadcast.VBox(12);
            area.AddChild(column);
            column.AddChild(new Wordmark { Pixels = 126 });
            column.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
            _prompt = Broadcast.Text("Verificando dados locais…", 34, Broadcast.White, true);
            _prompt.HorizontalAlignment = HorizontalAlignment.Center;
            _prompt.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            column.AddChild(_prompt);
            _status = Broadcast.Text("", 20, Broadcast.Muted, true);
            _status.HorizontalAlignment = HorizontalAlignment.Center;
            _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            column.AddChild(_status);

            if (ScreenRouter.HasArg("--ui-test"))
            {
                CheckDataSync();
                Callable.From(() => GetTree().Root.AddChild(new UiFlowCheck())).CallDeferred();
            }
            else
            {
                _ = CheckDataAsync();
            }
        }
        catch (Exception ex)
        {
            RecordBootError(ex);
            ShowFallbackError(ex);
        }
    }

    private void CheckDataSync()
    {
        try
        {
            ValidateCatalogAndServices();
            MarkReady();
        }
        catch (Exception ex)
        {
            OnBootFailure(ex);
        }
    }

    private async Task CheckDataAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            string directory = GameAppState.GetCatalogCacheDirectory();
            if (!GameAppState.IsCatalogExtracted(directory))
            {
                if (_status != null) _status.Text = "Preparando catálogo 1950–2026…";
                byte[]? packBytes = F1AssetPackReader.TryReadWholePack(F1AssetPackReader.CatalogPack);
                await Task.Run(() => GameAppState.ExtractCatalogToDirectory(directory, packBytes));
            }
            if (!IsInsideTree()) return;
            ValidateCatalogAndServices();
            MarkReady();
        }
        catch (Exception ex)
        {
            OnBootFailure(ex);
        }
        finally
        {
            _checking = false;
        }
    }

    private static void ValidateCatalogAndServices()
    {
        var db = GameAppState.Current.Repository;
        var season = db.GetSeason(2026);
        var rounds = db.GetCalendar(2026).Rounds;
        if (season.Constructors.Count == 0 || rounds.Count == 0)
            throw new InvalidOperationException("Calendário incompleto");
        db.ResolveTrackDefinitionPath(rounds[0].CircuitId);
        db.GetCircuitClimate(rounds[0].CircuitId);
    }

    private void MarkReady()
    {
        if (!IsInsideTree()) return;
        if (_status != null)
        {
            _status.Text = "DADOS LOCAIS VERIFICADOS";
            _status.AddThemeColorOverride("font_color", Broadcast.Green);
        }
        if (_prompt != null) _prompt.Text = "Toque ou pressione qualquer tecla para iniciar";
        _ready = true;
        Callable.From(() =>
        {
            if (IsInsideTree() && GetTree().Root.FindChild("PackageProgress", false, false) == null)
                GetTree().Root.AddChild(new PackageProgress { Name = "PackageProgress" });
        }).CallDeferred();
    }

    private void OnBootFailure(Exception ex)
    {
        RecordBootError(ex);
        if (!IsInsideTree()) return;
        if (_prompt != null) _prompt.Text = "Não foi possível abrir os dados locais";
        if (_status != null)
        {
            _status.Text = $"{ex.GetType().Name}: {ex.Message} — toque para tentar novamente";
            _status.AddThemeColorOverride("font_color", Broadcast.Red);
        }
    }

    private void ShowFallbackError(Exception ex)
    {
        var label = new Label
        {
            Text = $"Erro ao inicializar F1 Sim:\n{ex.GetType().Name}: {ex.Message}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        label.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(label);
    }

    private static void RecordBootError(Exception ex)
    {
        GD.PushError(ex.ToString());
        try
        {
            string logPath = ProjectSettings.GlobalizePath("user://boot_error.log");
            File.WriteAllText(logPath, $"{DateTime.UtcNow:O}\n{ex}");
        }
        catch { }
    }

    public override void _Input(InputEvent ev)
    {
        if (ev is not (InputEventKey { Pressed: true, Echo: false } or InputEventJoypadButton { Pressed: true }
            or InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })) return;
        GetViewport().SetInputAsHandled();
        if (_ready) ScreenRouter.Go(this, "MainMenu");
        else if (!_checking) _ = CheckDataAsync();
    }
}
