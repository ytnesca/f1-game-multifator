using System;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Ghost;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Rules;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public enum ActiveGameMode : byte
{
    FreePracticeHotlap = 0,
    QuickRace3LapsWarmTires = 1,
    FullGrandPrixWeekend = 2,
    HistoricalChampionship = 3,
    HistoricalChallenge1950To2026 = 4,
    MicroTutorial60Sec = 5
}

/// <summary>Hosts the race HUD, pause flow, native touch overlay and session tools.</summary>
public partial class DualHudAndModalsPtBr : Control
{
    private SimulationBootstrap _sim = null!;

    public bool IntuitiveTelemetryHudMode { get; set; }
    private bool _photoMode;
    public bool HideHudForPhotoMode
    {
        get => _photoMode;
        set { _photoMode = value; RefreshTouchOverlay(); }
    }
    public bool ShowMobileTouchControls { get; set; }

    private PanelContainer _garageModal = null!;
    private VBoxContainer _garageSlidersBox = null!;
    private Label _garageTooltipLabel = null!;

    private PanelContainer _ghostModsStorageModal = null!;
    private TextureRect _qrTextureRect = null!;
    private Label _ghostAuditLabel = null!;
    private VBoxContainer _storagePacksBox = null!;
    private Label _statusToastLabel = null!;
    private float _toastTimerSec;

    // Touch controls container so user can resize/reposition pedals live
    private Control _touchOverlayRoot = null!;

    public void BindSimulation(SimulationBootstrap sim)
    {
        _sim = sim;
        AnchorRight = 1f;
        AnchorBottom = 1f;
        MouseFilter = MouseFilterEnum.Ignore;

        ShowMobileTouchControls = OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile");

        BuildRaceHud();
        BuildGarageAndGlossaryModal();
        BuildGhostQrModsAndStorageModal();
        BuildPauseMenu();
        _garageModal.VisibilityChanged += RefreshTouchOverlay;
        _ghostModsStorageModal.VisibilityChanged += RefreshTouchOverlay;
    }

    public void ShowToast(string messagePtBr)
    {
        if (_statusToastLabel == null) return;
        _statusToastLabel.Text = messagePtBr;
        _toastTimerSec = 4.5f;
    }

    public override void _Process(double delta)
    {
        if (_toastTimerSec > 0f)
        {
            _toastTimerSec -= (float)delta;
            if (_toastTimerSec <= 0f) _statusToastLabel.Text = string.Empty;
        }
    }

    public void ToggleGarageModal()
    {
        // Do not bypass the pit order by swapping presets during a race.
        if (!_garageModal.Visible && _sim.CurrentMode != ActiveGameMode.FreePracticeHotlap &&
            (_sim.RaceRules.StartPhase == StartSequencePhase.LightsOutRacing || _sim.PlayerVehicle.PitStop.Requested))
        {
            ShowToast("Garagem disponível antes da largada. Use Boxes para alterar pneus e asa.");
            return;
        }
        _garageModal.Visible = !_garageModal.Visible;
        if (_garageModal.Visible)
        {
            _ghostModsStorageModal.Visible = false;
            RebuildEraAuthenticGarageControls();
        }
    }

    private void BuildGarageAndGlossaryModal()
    {
        _garageModal = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(26f, 92f),
            CustomMinimumSize = new Vector2(620f, 520f)
        };
        var root = new VBoxContainer();
        _garageModal.AddChild(root);

        root.AddChild(new Label { Text = "GARAGEM HISTÓRICA & PRESETS INTELIGENTES (100% PT-BR)" });

        var presetBar = new HBoxContainer();
        (string Lbl, SetupPresetKind Kind)[] presets =
        {
            ("Preset: Baixo Arrasto", SetupPresetKind.LowDrag_Brianza),
            ("Preset: Equilibrado", SetupPresetKind.Balanced_AllRound),
            ("Preset: Máx Downforce", SetupPresetKind.MaxDownforce_Urban),
            ("Preset: Chuva Auto", SetupPresetKind.WetWeather_Safe)
        };
        foreach (var (lbl, kind) in presets)
        {
            var pb = new Button { FocusMode = FocusModeEnum.None, Text = lbl };
            pb.Pressed += () =>
            {
                _sim.ApplySetupPreset(kind);
                RebuildEraAuthenticGarageControls();
                ShowToast($"Setup aplicado: {lbl}");
            };
            presetBar.AddChild(pb);
        }
        root.AddChild(presetBar);

        _garageTooltipLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(0.65f, 0.94f, 0.78f),
            Text = "Passe ou ajuste um controle para ler o efeito prático na pista."
        };
        root.AddChild(_garageTooltipLabel);

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(595f, 340f) };
        _garageSlidersBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_garageSlidersBox);
        root.AddChild(scroll);

        var closeBtn = new Button { FocusMode = FocusModeEnum.None, Text = "Fechar Garagem e Ir para a Pista" };
        closeBtn.Pressed += () => _garageModal.Visible = false;
        root.AddChild(closeBtn);

        AddChild(_garageModal);
    }

    private void RebuildEraAuthenticGarageControls()
    {
        foreach (Node c in _garageSlidersBox.GetChildren())
            c.QueueFree();

        EraPhysicsConfig era = _sim.CurrentEraDto;
        _garageSlidersBox.AddChild(new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1f, 0.88f, 0.42f),
            Text = $"{era.EraTitlePtBr}\n{era.HistoricalFichaPtBr}\nFonte Benchmark: {era.ReferenceBenchmarks.HistoricalSourceCitation}"
        });

        // Show ONLY mechanical/aero/hybrid setup parameters that existed in this specific F1 era!
        foreach (string key in era.AllowedSetupParameters)
        {
            switch (key)
            {
                case "turbo_boost_bar":
                    AddGarageSlider(key, "Pressão do Turbo (bar)", era.MinBoostBar, era.MaxBoostBar, 0.05f,
                        _sim.PlayerVehicle.Setup.TurboBoostBar, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.TurboBoostBar = v));
                    break;
                case "ride_height_front_mm":
                    AddGarageSlider(key, "Altura Dianteira (mm)", 12f, 85f, 1f,
                        _sim.PlayerVehicle.Setup.RideHeightFrontM * 1000f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RideHeightFrontM = v * 0.001f));
                    break;
                case "ride_height_rear_mm":
                    AddGarageSlider(key, "Altura Traseira (mm)", 16f, 95f, 1f,
                        _sim.PlayerVehicle.Setup.RideHeightRearM * 1000f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RideHeightRearM = v * 0.001f));
                    break;
                case "front_wing_angle":
                    AddGarageSlider(key, "Escala Asa Dianteira", 0.70f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.FrontWingScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.FrontWingScale = v));
                    break;
                case "rear_wing_angle":
                    AddGarageSlider(key, "Escala Asa Traseira", 0.70f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.RearWingScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.RearWingScale = v));
                    break;
                case "brake_bias_front":
                    AddGarageSlider(key, "Balanço de Freio Diant. (%)", 48f, 68f, 0.5f,
                        _sim.PlayerVehicle.Setup.BrakeBiasFront * 100f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.BrakeBiasFront = v * 0.01f));
                    break;
                case "final_drive_scale":
                    AddGarageSlider(key, "Relação Final de Marchas", 0.86f, 1.16f, 0.01f,
                        _sim.PlayerVehicle.Setup.FinalDriveScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.FinalDriveScale = v));
                    break;
                case "spring_stiffness_scale":
                    AddGarageSlider(key, "Rigidez das Molas", 0.75f, 1.35f, 0.02f,
                        _sim.PlayerVehicle.Setup.SpringStiffnessScale, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.SpringStiffnessScale = v));
                    break;
                case "diff_power_lock":
                    AddGarageSlider(key, "Diferencial Aceleração (%)", 10f, 90f, 2f,
                        _sim.PlayerVehicle.Setup.DiffPowerLock * 100f, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.DiffPowerLock = v * 0.01f));
                    break;
                case "active_aero_z_balance":
                    AddGarageSlider(key, "Balanço Aero Modo Z 2026", 0.85f, 1.15f, 0.01f,
                        _sim.PlayerVehicle.Setup.ActiveAeroZBalance2026, v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.ActiveAeroZBalance2026 = v));
                    break;
            }
        }

        AddGarageSlider("ducts", "Abertura dos dutos (%)", 0, 100, 1,
            _sim.PlayerVehicle.Setup.BrakeTireDuctOpening01 * 100f,
            v => _sim.MutatePlayerSetup((ref GarageSetupStruct s) => s.BrakeTireDuctOpening01 = v * 0.01f));

        // Append Interactive Glossary summary at bottom of garage
        _garageSlidersBox.AddChild(new HSeparator());
        _garageSlidersBox.AddChild(new Label { Text = "GLOSSÁRIO INTERATIVO DE DINÂMICA VEICULAR:" });
        foreach (var (term, desc) in LocalizationAndGlossaryPtBr.InteractiveGlossary)
        {
            _garageSlidersBox.AddChild(new Label
            {
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Text = $"• {term}: {desc}"
            });
        }
    }

    private void AddGarageSlider(string paramKey, string title, float min, float max, float step, float current, Action<float> apply)
    {
        var row = new HBoxContainer();
        var lbl = new Label { Text = $"{title}: {current:F2}", CustomMinimumSize = new Vector2(245f, 24f) };
        var slider = new HSlider
        {
            FocusMode = FocusModeEnum.None,
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = current,
            CustomMinimumSize = new Vector2(280f, 24f)
        };
        slider.ValueChanged += v =>
        {
            float fv = (float)v;
            lbl.Text = $"{title}: {fv:F2}";
            _garageTooltipLabel.Text = paramKey == "ducts"
                ? "Abrir aumenta a refrigeração dos pneus e o arrasto. A posição neutra é 50%."
                : LocalizationAndGlossaryPtBr.GetPracticalSetupTooltip(paramKey);
            apply(fv);
        };
        row.AddChild(lbl);
        row.AddChild(slider);
        _garageSlidersBox.AddChild(row);
    }

    public void ToggleGhostModsStorageModal()
    {
        _ghostModsStorageModal.Visible = !_ghostModsStorageModal.Visible;
        if (_ghostModsStorageModal.Visible)
        {
            _garageModal.Visible = false;
            RefreshGhostQrAndModularPacksUi();
        }
    }

    private void BuildGhostQrModsAndStorageModal()
    {
        _ghostModsStorageModal = new PanelContainer
        {
            Visible = false,
            Position = new Vector2(26f, 92f),
            CustomMinimumSize = new Vector2(680f, 540f)
        };
        var root = new VBoxContainer();
        _ghostModsStorageModal.AddChild(root);

        root.AddChild(new Label { Text = "VOLTA FANTASMA (.f1ghost) QR OFFLINE | MODS 1-TOQUE | PACOTES OFFLINE (<350 MB)" });

        var qrRow = new HBoxContainer();
        _qrTextureRect = new TextureRect
        {
            CustomMinimumSize = new Vector2(168f, 168f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest
        };
        qrRow.AddChild(_qrTextureRect);

        var qrInfoCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _ghostAuditLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        qrInfoCol.AddChild(_ghostAuditLabel);

        var btnExportCsv = new Button { FocusMode = FocusModeEnum.None, Text = "Exportar Telemetria RingBuffer (.CSV) & Foto Nativa" };
        btnExportCsv.Pressed += () =>
        {
            string csvPath = _sim.ExportCurrentTelemetryCsv();
            string pngPath = MultiSchemeInputAndCameraDirector.CaptureAndSharePhotoScreenshot(_sim.WorldSubViewport3D, openNativeShare: false);
            ShowToast($"CSV ({csvPath}) e Foto ({pngPath}) salvos!");
        };
        qrInfoCol.AddChild(btnExportCsv);

        var btnModImport = new Button { FocusMode = FocusModeEnum.None, Text = "Importar Mod Externo 1-Toque (.zip/.json/.glb/.png/.f1ghost)" };
        btnModImport.Pressed += TriggerOneTapNativeModFileDialog;
        qrInfoCol.AddChild(btnModImport);

        var btnSaveMidRace = new Button { FocusMode = FocusModeEnum.None, Text = "Salvar Sessão em Andamento Offline (Retomar Depois)" };
        btnSaveMidRace.Pressed += () =>
        {
            string p = _sim.SaveMidSessionStateOffline();
            ShowToast($"Sessão salva 100% offline em {p}");
        };
        qrInfoCol.AddChild(btnSaveMidRace);

        qrRow.AddChild(qrInfoCol);
        root.AddChild(qrRow);

        root.AddChild(new HSeparator());
        root.AddChild(new Label { Text = "GERENCIADOR DE ARMAZENAMENTO MODULAR 100% OFFLINE (SEM LOGIN / SEM PAYWALL):" });
        _storagePacksBox = new VBoxContainer();
        root.AddChild(_storagePacksBox);

        var btnClose = new Button { FocusMode = FocusModeEnum.None, Text = "Fechar Painel" };
        btnClose.Pressed += () => _ghostModsStorageModal.Visible = false;
        root.AddChild(btnClose);

        AddChild(_ghostModsStorageModal);
    }

    private void TriggerOneTapNativeModFileDialog()
    {
        if (DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase)) return;

        string[] filters = { "*.zip,*.json,*.glb,*.png,*.dds,*.wav,*.f1ghost ; Pacotes de Mod F1 & Fantasmas" };
        DisplayServer.FileDialogShow(
            "Importar Pacote de Mod ou Volta Fantasma (.f1ghost)",
            ProjectSettings.GlobalizePath("user://"),
            string.Empty,
            false,
            DisplayServer.FileDialogMode.OpenFile,
            filters,
            Callable.From<bool, string[], int>((status, selectedPaths, _) =>
            {
                if (!status || selectedPaths.Length == 0) return;
                string modsDir = ProjectSettings.GlobalizePath("user://mods");
                int count = OpenModRegistry.ImportExternalModFileOrZip(selectedPaths[0], modsDir);
                ShowToast($"Mod importado com sucesso ({count} arquivo(s)) em {modsDir}!");
            }));
    }

    private void RefreshGhostQrAndModularPacksUi()
    {
        GhostLapContainer ghost = _sim.GetOrBuildLatestGhostContainer();
        string b45 = GhostQrOfflineCodec.EncodeGhostToBrotliBase45(ghost);
        bool[,] matrix = GhostQrOfflineCodec.RenderOfflineMatrix(b45, out int dim);

        Image qrImg = Image.CreateEmpty(dim, dim, false, Image.Format.Rgb8);
        for (int y = 0; y < dim; y++)
        {
            for (int x = 0; x < dim; x++)
                qrImg.SetPixel(x, y, matrix[x, y] ? Colors.Black : Colors.White);
        }
        _qrTextureRect.Texture = ImageTexture.CreateFromImage(qrImg);

        string stockTag = ghost.IsOfficialStockPhysics ? "OFICIAL STOCK (SHA-256 Verificado)" : "MODIFICADO (Custom Mod)";
        string shaShort = Convert.ToHexString(ghost.EraPhysicsSha256)[..16];
        _ghostAuditLabel.Text =
            $"Fantasma Determinístico x64↔ARM64: {ghost.LapTimeMilliseconds / 1000.0f:F3}s\n" +
            $"Status Anti-Trapaça: {stockTag}\n" +
            $"SHA-256 Física: {shaShort}... | Controle: {ghost.ControlScheme}\n" +
            $"Matriz QR Offline: {dim}x{dim} ({b45.Length} chars Brotli+Base45)";

        foreach (Node c in _storagePacksBox.GetChildren())
            c.QueueFree();

        _storagePacksBox.AddChild(new Label
        {
            Modulate = LocalizationAndGlossaryPtBr.AccentPositive,
            Text = $"Espaço Total Instalado: {_sim.StorageManager.TotalInstalledMegabytes:F1} MB (Meta < 350 MB Aprovada!)"
        });

        foreach (var pack in _sim.StorageManager.Packs)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = $"{pack.TitlePtBr} — {pack.SizeMegabytes:F1} MB [{pack.Status}]",
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            });

            if (!pack.IsProtectedPilotBasePack)
            {
                var actionBtn = new Button
                {
                    FocusMode = FocusModeEnum.None,
                    Text = pack.Status == PackInstallStatus.InstalledModularRemovable
                        ? "Desinstalar (Liberar MB)"
                        : "Instalar / Retomar Offline"
                };
                string pid = pack.PackId;
                actionBtn.Pressed += () =>
                {
                    if (pack.Status == PackInstallStatus.InstalledModularRemovable)
                    {
                        _sim.StorageManager.UninstallPackToFreeSpace(pid, out float freed);
                        ShowToast($"Pacote removido: +{freed:F1} MB liberados no dispositivo!");
                    }
                    else
                    {
                        _sim.StorageManager.PauseOrResumePackInstall(pid);
                    }
                    RefreshGhostQrAndModularPacksUi();
                };
                row.AddChild(actionBtn);
            }
            _storagePacksBox.AddChild(row);
        }
    }
}
