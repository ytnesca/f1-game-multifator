using System;
using System.Globalization;
using System.IO;
using System.Linq;
using F1Sim.Mods;
using F1Sim.ModularDownload;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class SettingsAndPackages : StudioPage
{
    private static string PackageConfig => GameAppState.Testing ? "user://qa-packages.cfg" : "user://packages.cfg";
    private const string ControlsConfig = MultiSchemeInputAndCameraDirector.TouchConfig;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private int _tab;
    private bool _circuits;
    private string? _selected;
    private Action? _updateStorage;
    private double _elapsed;

    protected override string Title => "Opções";

    public static void Restore(ModManagerService mods, MobileModularDownloadManager downloads)
    {
        LocalModLibrary.Restore(mods);
        if (!downloads.IsModularDownloadActive) return;
        using var prefs = new ConfigFile();
        if (prefs.Load(PackageConfig) != Error.Ok) return;
        // Restore only known catalog entries, still going through the dependencies and storage checks.
        foreach (var pack in downloads.Packages)
        {
            if (pack.IsProtectedBase) continue;
            float progress = prefs.GetValue("progress", pack.PackageId, 0f).AsSingle();
            if (!float.IsFinite(progress) || progress <= 0 || progress > 1) continue;
            downloads.EnqueuePackageWithDependencies(pack.PackageId);
            pack.Progress01 = progress;
            if (progress == 1) pack.State = ModularPackState.InstalledVerified;
        }
        if (prefs.GetValue("storage", "complete", false).AsBool())
            downloads.SetMobileInstallPreference(MobileInstallPreference.DownloadFullGameOffline);
    }

    public static void SaveDownloads(MobileModularDownloadManager downloads)
    {
        if (!downloads.IsModularDownloadActive) return;
        using var prefs = new ConfigFile();
        prefs.SetValue("storage", "complete", downloads.MobilePreference == MobileInstallPreference.DownloadFullGameOffline);
        foreach (var pack in downloads.Packages)
            if (!pack.IsProtectedBase && pack.State != ModularPackState.RemoteNotInstalled)
                prefs.SetValue("progress", pack.PackageId, pack.Progress01);
        if (prefs.Save(PackageConfig) != Error.Ok) GD.PushWarning("Falha ao salvar as preferências de pacotes.");
    }

    protected override void Build()
    {
        _updateStorage = null;
        var tabs = Broadcast.HBox(10);
        Body.AddChild(tabs);
        void Tab(int index, string id, string label)
        {
            var button = Btn("Settings" + id, label, () =>
            {
                if (_tab == index) return;
                if (_tab == 2) SaveDownloads(App.Downloads);
                _tab = index;
                Rebuild();
            }, _tab == index);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tabs.AddChild(button);
        }
        Tab(0, "Assists", "Assistências");
        Tab(1, "Controls", "Controles PC e mobile");
        Tab(2, "Packages", "Pacotes e armazenamento");
        Tab(3, "Mods", "Mods 1-Clique");
        switch (_tab)
        {
            case 0:
                Card(Body).AddChild(AssistPanel.Create(null));
                Status.Text = "As assistências são livres em qualquer dificuldade e são salvas automaticamente.";
                break;
            case 1: BuildControls(); break;
            case 2: BuildStorage(); break;
            case 3: BuildMods(); break;
        }
    }

    public override void _ExitTree() => SaveDownloads(App.Downloads);

    public override void _Process(double delta)
    {
        if (_updateStorage == null) return;
        _elapsed += delta;
        if (_elapsed < 0.25) return;
        _elapsed = 0;
        _updateStorage();
    }

    private static Label Header(string label) => Txt(label, 30, Broadcast.White, true);
    private static Label Caption(string label) => Txt(label, 21, Broadcast.Muted);

    private void SaveControl(string section, string key, Variant value)
    {
        using var prefs = new ConfigFile();
        prefs.Load(ControlsConfig);
        prefs.SetValue(section, key, value);
        Status.Text = prefs.Save(ControlsConfig) == Error.Ok
            ? "Preferência salva para a próxima sessão."
            : "Falha ao salvar as preferências de controle.";
    }

    private void BuildControls()
    {
        var row = Broadcast.HBox(18);
        Body.AddChild(row);
        var pc = Card(row);
        var mobile = Card(row);
        using var prefs = new ConfigFile();
        prefs.Load(ControlsConfig);
        void Slider(VBoxContainer parent, string section, string key, string title,
            float min, float max, float step, float fallback)
        {
            var info = Broadcast.HBox();
            info.AddChild(Txt(title, 23, Broadcast.White, true));
            var display = Broadcast.Text("", 22, Broadcast.Green, true);
            info.AddChild(display);
            parent.AddChild(info);
            var slider = new HSlider
            {
                Name = key, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 44),
                MinValue = min, MaxValue = max, Step = step,
                Value = MultiSchemeInputAndCameraDirector.ReadSetting(prefs, section, key, fallback, min, max)
            };
            void Update(double v) => display.Text = key == "gyro_sensitivity" ? $"{v.ToString("0.00", Pt)}×"
                : $"{v * 100:0}%";
            Update(slider.Value);
            slider.ValueChanged += Update;
            slider.DragEnded += changed => { if (changed) SaveControl(section, key, slider.Value); };
            parent.AddChild(slider);
        }
        pc.AddChild(Header("Teclado e controle"));
        pc.AddChild(Caption("W / S   Acelerar e frear      •      A / D   Virar\nQ / E   Trocar marcha      •      C   Embreagem"));
        Slider(pc, "pc", "steering_response", "Resposta da direção no teclado", 0.5f, 1.5f, 0.05f, 1f);
        Slider(pc, "pc", "gamepad_deadzone", "Zona morta do analógico", 0f, 0.3f, 0.01f, 0.07f);
        pc.AddChild(Caption("R   DRS ou modo X/Z      •      L   Limitador de boxes\nEspaço   Ultrapassagem      •      Esc   Pausa"));
        if (!OS.HasFeature("mobile"))
        {
            string LabelForMode() => DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
                ? "Usar modo janela" : "Usar tela cheia";
            var window = Btn("WindowMode", LabelForMode(), () =>
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
                    ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen));
            window.Pressed += () => window.Text = LabelForMode();
            pc.AddChild(window);
        }
        mobile.AddChild(Header("Toque e giroscópio"));
        bool analog = prefs.GetValue("mobile", "analog_side_throttle", false).AsBool();
        string AnalogCaption() => $"Acelerador analógico lateral     /     {(analog ? "Ligado" : "Desligado")}";
        var toggle = Btn("AnalogThrottle", AnalogCaption(), () =>
        {
            analog = !analog;
            SaveControl("mobile", "analog_side_throttle", analog);
        });
        toggle.Pressed += () => toggle.Text = AnalogCaption();
        mobile.AddChild(toggle);
        Slider(mobile, "mobile", "pedal_scale", "Tamanho dos pedais", 0.85f, 1.25f, 0.05f, 1f);
        Slider(mobile, "mobile", "gyro_sensitivity", "Sensibilidade do giroscópio", 0.5f, 3f, 0.05f, 1.75f);
        mobile.AddChild(Caption("Na pista, escolha entre duas setas, volante virtual e giroscópio. A barra lateral permite dosar a aceleração por arraste."));
        Status.Text = "As opções de toque se aplicam ao jogar no celular.";
    }

    private void BuildStorage()
    {
        var manager = App.Downloads;
        bool mobile = manager.IsModularDownloadActive;
        bool full = manager.MobilePreference == MobileInstallPreference.DownloadFullGameOffline;
        long total = manager.Packages.Sum(p => p.SizeBytes);
        var row = Broadcast.HBox(18);
        Body.AddChild(row);
        var summary = Card(row);
        var packs = Card(row);
        summary.AddChild(Header(mobile ? "Armazenamento mobile" : "Instalação integral no PC"));
        var usage = Txt("", 35, Broadcast.White, true);
        summary.AddChild(usage);
        var meter = new ProgressBar
        {
            Name = "StorageUsage", ShowPercentage = false, CustomMinimumSize = new Vector2(0, 20),
            MaxValue = manager.MaxStorageCeilingBytes ?? total
        };
        meter.AddThemeStyleboxOverride("background", Broadcast.Box(Broadcast.Line, 0, 5));
        meter.AddThemeStyleboxOverride("fill", Broadcast.Box(Broadcast.Green, 0, 5));
        summary.AddChild(meter);
        var count = Caption("");
        summary.AddChild(count);
        var choice = Btn("FullDownload", MobileModularDownloadManager.FullOfflineOptionLabelPtBr,
            () => ChangeStorage(() =>
            {
                manager.SetMobileInstallPreference(MobileInstallPreference.DownloadFullGameOffline);
                return "Jogo completo solicitado. Os pacotes entram na fila em paralelo.";
            }), true);
        choice.Disabled = !mobile || full;
        summary.AddChild(choice);
        if (mobile)
        {
            var modular = Btn("ModularDownload", "Usar pacotes sob demanda", () => ChangeStorage(() =>
            {
                manager.SetMobileInstallPreference(MobileInstallPreference.ModularOnDemandDefault);
                return "Modo modular ativo. Você pode remover os pacotes não utilizados.";
            }));
            modular.Disabled = !full;
            summary.AddChild(modular);
        }
        summary.AddChild(Caption(mobile
            ? "A remoção preserva resultados, prêmios e o campeão mundial. A base e os pacotes em uso são protegidos."
            : "O PC inclui todas as temporadas. No celular você pode usar pacotes sob demanda ou o jogo completo, com limite de 30 GB."));

        packs.AddChild(Header("Pacotes por conteúdo"));
        var filters = Broadcast.HBox();
        packs.AddChild(filters);
        foreach (bool circuits in new[] { false, true })
        {
            var filter = Btn(circuits ? "PackCircuits" : "PackSeasons", circuits ? "Circuitos" : "Temporadas",
                () => { _circuits = circuits; _selected = null; Rebuild(); }, circuits == _circuits);
            filter.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            filters.AddChild(filter);
        }
        var list = manager.Packages.Where(p => p.Kind == (_circuits ? ModularPackKind.CircuitAssets : ModularPackKind.SeasonAssets))
            .OrderByDescending(p => p.SeasonYear).ThenBy(p => p.TitlePtBr).ToArray();
        var picker = new OptionButton
        {
            Name = "PackagePicker", FocusMode = FocusModeEnum.None, FitToLongestItem = false,
            CustomMinimumSize = new Vector2(0, 60)
        };
        foreach (var pack in list)
            picker.AddItem(pack.SeasonYear is int year ? $"Temporada {year}" : pack.TitlePtBr);
        picker.Selected = Math.Max(0, Array.FindIndex(list, p => p.PackageId == _selected));
        packs.AddChild(picker);
        var detail = Txt("", 23, Broadcast.Green, true);
        packs.AddChild(detail);
        var action = Btn("ManagePackage", "", () => ChangeStorage(() =>
        {
            var pack = list[picker.Selected];
            if (pack.State == ModularPackState.RemoteNotInstalled)
            {
                manager.EnqueuePackageWithDependencies(pack.PackageId);
                return "Pacote incluído na fila.";
            }
            return manager.TryRemovePackageSafely(pack.PackageId, out long freed)
                ? $"Espaço liberado no catálogo    •    {freed / 1_000_000} MB"
                : "Pacote protegido por uso ativo ou dependência.";
        }));
        packs.AddChild(action);
        packs.AddChild(Caption("Histórico preservado"));
        var history = manager.PreservedSeasonHistory;
        if (history.Count == 0) packs.AddChild(Txt("Nenhuma temporada encerrada.", 21));
        else foreach (var record in history.Reverse())
            packs.AddChild(Txt($"{record.SeasonYear}    /    {record.Points:0.##} pts    •    Campeão mundial    {record.WorldDriversChampionName}", 21));

        void Update()
        {
            meter.Value = manager.OccupiedDiskBytes;
            string gb = (meter.Value / 1_000_000_000d).ToString("0.00", Pt);
            usage.Text = mobile ? $"{gb} / 30 GB" : $"{gb} GB no catálogo";
            int ready = manager.Packages.Count(p => p.State == ModularPackState.InstalledVerified);
            int waiting = manager.Packages.Count(p => p.State == ModularPackState.DownloadingInBackground);
            count.Text = $"{ready} de {manager.Packages.Count} disponíveis    •    {waiting} na fila";
            var pack = list[picker.Selected];
            _selected = pack.PackageId;
            bool available = pack.State == ModularPackState.InstalledVerified;
            bool remote = pack.State == ModularPackState.RemoteNotInstalled;
            bool locked = pack.SeasonYear is int y && (y == manager.ActiveCareerSeasonYear || y == App.Career?.CurrentSeasonYear)
                || pack.CircuitId != null && pack.CircuitId == manager.ActiveSessionCircuitId;
            detail.Text = $"{pack.SizeBytes / 1_000_000} MB    •    " + (available ? "Disponível" : remote ? "Sob demanda" : $"Na fila    {pack.Progress01 * 100:0}%");
            action.Disabled = !mobile || (!remote && (full || locked));
            action.Text = !mobile ? "Incluído no PC" : remote ? "Baixar pacote" : locked ? "Protegido em uso" :
                full ? "Jogo completo ativo" : available ? "Remover pacote" : "Cancelar download";
        }
        picker.ItemSelected += _ => Update();
        _updateStorage = Update;
        Update();
        Status.Text = "Estimativas do manifesto. Nesta versão, a fila simula o download localmente, sem transferência pela internet.";
    }

    private void ChangeStorage(Func<string> change)
    {
        try
        {
            string info = change();
            SaveDownloads(App.Downloads);
            Rebuild();
            Status.Text = info;
        }
        catch (InvalidOperationException ex) { Status.Text = ex.Message; }
    }

    private void BuildMods()
    {
        var intro = Card(Body);
        intro.AddChild(Header("Mods 1-Clique"));
        intro.AddChild(Caption("Escolha um .zip com mod_manifest.json na raiz. As alterações visuais ficam separadas dos arquivos do jogo."));
        var row = Broadcast.HBox();
        intro.AddChild(row);
        row.AddChild(Btn("ImportZip", "Importar .zip", ChooseArchive, true));
        var reset = Btn("RestoreDefault", "Restaurar padrão", () => ChangeMod(() =>
        {
            LocalModLibrary.RestoreDefaults(App.Mods);
            return "Identidades de fábrica restauradas. Os mods continuam instalados.";
        }));
        row.AddChild(reset);
        reset.Disabled = !LocalModLibrary.Entries.Any(m => m.Enabled);
        if (!LocalModLibrary.Entries.Any()) Body.AddChild(Txt("Nenhum mod instalado.", 25, Broadcast.Muted));
        foreach (var entry in LocalModLibrary.Entries)
        {
            string id = entry.Manifest.ModId;
            var line = Broadcast.HBox(16);
            Card(Body).AddChild(line);
            var info = Broadcast.VBox(4);
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(info);
            info.AddChild(Txt(entry.Manifest.ModName, 26, Broadcast.White, true));
            info.AddChild(Txt($"{(entry.Enabled ? "Ativo" : "Inativo")}    /    v{entry.Manifest.ModVersion}    •    {entry.Manifest.Author}",
                20, entry.Enabled ? Broadcast.Green : Broadcast.Muted));
            line.AddChild(Btn("ToggleMod_" + id, entry.Enabled ? "Desativar" : "Ativar", () => ChangeMod(() =>
            {
                LocalModLibrary.SetEnabled(App.Mods, id, !entry.Enabled);
                return "Preferência do mod salva.";
            })));
            line.AddChild(Btn("RemoveMod_" + id, "Remover", () => ChangeMod(() =>
            {
                LocalModLibrary.Remove(App.Mods, id);
                return "Mod removido. O ZIP original foi preservado.";
            })));
        }
        Status.Text = "Os mods são aplicados às próximas seleções de equipe e piloto.";
    }

    private void ChooseArchive()
    {
        var dialog = new FileDialog
        {
            Access = FileDialog.AccessEnum.Filesystem, FileMode = FileDialog.FileModeEnum.OpenFile,
            UseNativeDialog = true, Title = "Escolha um mod", Name = "ModPicker"
        };
        var downloads = OS.GetSystemDir(OS.SystemDir.Downloads);
        if (Directory.Exists(downloads)) dialog.CurrentDir = downloads;
        dialog.AddFilter("*.zip", "Pacotes de mods");
        AddChild(dialog);
        dialog.FileSelected += file =>
        {
            dialog.QueueFree();
            ChangeMod(() => $"Mod instalado    •    {LocalModLibrary.Import(App.Mods, ProjectSettings.GlobalizePath(file))}");
        };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCenteredRatio(0.8f);
    }

    private void ChangeMod(Func<string> op)
    {
        try
        {
            string info = op();
            Rebuild();
            Status.Text = info;
        }
        catch (Exception ex) { Status.Text = $"Não foi possível alterar os mods. {ex.Message}"; }
    }
}
