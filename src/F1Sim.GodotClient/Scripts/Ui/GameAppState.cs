using System;
using System.IO;
using F1Sim.Core;
using F1Sim.Mods;
using F1Sim.ModularDownload;
using F1Sim.NetworkReady;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

/// <summary>Session services and the pending grid selection survive Godot scene changes.</summary>
public sealed partial class GameAppState
{
    private static GameAppState? _current;
    public static GameAppState Current => _current ??= new GameAppState();
    public static bool HasRaceSelection => _current?.Racing == true;

    public int Year { get; set; } = 2026;
    public int RoundIndex { get; set; }
    public int TeamIndex { get; set; }
    public string DriverName { get; set; } = "Piloto local";
    public int DriverNumber { get; set; } = 1;
    public WeatherCondition Weather { get; set; }
    public bool Racing { get; set; }

    public string DataDirectory => Repository.DataDirectory;
    public HistoricalSeasonRepository Repository { get; }
    public EthicalPremiumStoreService Store { get; private set; }
    public TrophiesAndTeamGiftCollectionService Trophies { get; private set; }
    public MobileModularDownloadManager Downloads { get; }
    public ModManagerService Mods { get; }
    private SessionLobbyService? _lobby;
    public SessionLobbyService Lobby
    {
        get
        {
            string circuit = Repository.GetCalendar(Year).Rounds[RoundIndex].CircuitId;
            if (_lobby == null || _lobby.SeasonYear != Year || _lobby.CircuitId != circuit)
                _lobby = new SessionLobbyService("local", Year, circuit, OnlineLobbyVehicleClass.HistoricalOrModernF1Grid);
            return _lobby;
        }
        set => _lobby = value;
    }

    private GameAppState(bool reloadTest = false)
    {
        bool mobile = OS.GetName() is "Android" or "iOS" || OS.HasFeature("mobile") ||
            (Testing && ScreenRouter.HasArg("--mobile-packages"));
        Repository = new HistoricalSeasonRepository(ExtractCatalog(), maxCachedSeasonsInRam: mobile ? 2 : 4,
            isMobileBudget: mobile);
        Store = new EthicalPremiumStoreService(new PremiumCurrencyVault());
        Trophies = new TrophiesAndTeamGiftCollectionService(Repository);
        Downloads = new MobileModularDownloadManager(mobile ? PlatformDistributionKind.MobileModular
            : PlatformDistributionKind.PcFullInstallation, Repository);
        Mods = new ModManagerService(ProjectSettings.GlobalizePath(Testing ? "user://qa-mods" : "user://mods"));
        SettingsAndPackages.Restore(Mods, Downloads);
        if (!Testing || reloadTest) LoadSave();
        _ = Lobby;
    }

    public bool IsSeasonInstalled(int year)
    {
        foreach (var pack in Downloads.Packages)
            if (pack.SeasonYear == year)
                return pack.State == ModularPackState.InstalledVerified;
        return false;
    }

    // Core reads ordinary paths. Extract once per build, outside res:// and the simulation tick.
    // Atomic replacement keeps an interrupted first launch from leaving a partial JSON in the cache.
    private static string ExtractCatalog()
    {
        const string prefix = "Catalog/";
        var assembly = typeof(GameAppState).Assembly;
        string directory = ProjectSettings.GlobalizePath($"user://catalog/{assembly.ManifestModule.ModuleVersionId:N}");
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(prefix, StringComparison.Ordinal)) continue;
            string relative = resource[prefix.Length..].Replace('\\', '/');
            string path = Path.Combine(directory, relative);
            using Stream input = assembly.GetManifestResourceStream(resource)
                ?? throw new FileNotFoundException($"Recurso ausente: {resource}");
            var file = new FileInfo(path);
            if (file.Exists && file.Length == input.Length) continue;
            Directory.CreateDirectory(file.DirectoryName!);
            string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                using (var output = File.Create(temporary)) input.CopyTo(output);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        if (!File.Exists(Path.Combine(directory, "climates.json")))
            throw new FileNotFoundException("Catálogo de temporadas ausente no pacote do jogo.");
        return directory;
    }
}
