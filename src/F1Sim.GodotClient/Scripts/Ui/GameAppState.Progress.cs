using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using F1Sim.Career;
using F1Sim.EconomySocial;
using F1Sim.ModularDownload;
using F1Sim.StorePremium;
using F1Sim.TrophiesCollection;
using F1SimCore.Physics.Config;
using F1SimCore.Physics.Physics;
using F1SimCore.Physics.Streaming;
using F1SimCore.Physics.Weather;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public sealed partial class GameAppState
{
    public SessionGameMode Mode { get; set; }
    public string Difficulty { get; set; } = "Médio";
    public int Laps { get; set; } = 3;
    public DamageSimulationMode DamageMode { get; set; } = DamageSimulationMode.Simulation;
    public string VehicleId { get; set; } = "formula";
    public string GarageReturn { get; set; } = "SessionStepWizard";
    public float DuctOpening { get; set; } = 0.5f;
    public TireCompoundType? SelectedCompound { get; set; }
    public DeepCareerSimulation? Career { get; private set; }
    public PilotProfile Profile { get; set; } = new();
    public IReadOnlyList<CareerContractProposal> Offers { get; set; } = Array.Empty<CareerContractProposal>();
    public bool CareerRace { get; private set; }
    public bool Resuming { get; private set; }
    public bool HasCareerSession => _data.Snapshot != null;
    public int SeasonInterviews => _data.CareerHistory.AsEnumerable().Reverse()
        .TakeWhile(op => op.Action != "advance").Count(op => op.Action == "interview");
    internal RaceCheckpoint? Checkpoint => _data.Snapshot;
    public SegregatedTimeTrialLeaderboardService Trials { get; } = new();
    internal static bool Testing { get; } = ScreenRouter.HasArg("--ui-test") || ScreenRouter.HasArg("--visual-test");
    private static string SavePath => ProjectSettings.GlobalizePath(Testing ? "user://qa-paddock.json" : "user://paddock-v1.json");
    private ProgressData _data = new();

    // Reconstruct through the original service APIs. No external setter for CR$, PM or difficulty.
    private sealed record Change(string Action, string Arg, int Number, string Caption);
    private sealed record Transaction(string Item, string? SandboxReceipt);
    private sealed record TeamRecord(int Seasons, int Wins);
    private sealed class ProgressData
    {
        public int Version { get; set; } = 1;
        public PilotProfile? Pilot { get; set; }
        public uint TeamSeed { get; set; }
        public DriverContractRole InitialRole { get; set; }
        public CareerDifficultyLevel Difficulty { get; set; }
        public List<Change> CareerHistory { get; set; } = new();
        public List<Transaction> Shop { get; set; } = new();
        public List<HistoricalTrophyAward> GrandPrixAwards { get; set; } = new();
        public List<TimeTrialLapRecord> Times { get; set; } = new();
        public float CareerDuct { get; set; } = 0.5f;
        public TireCompoundType? CareerTire { get; set; }
        public RaceCheckpoint? Snapshot { get; set; }
    }

    internal sealed record RaceCheckpoint(int Year, int Round, int Count, float Seconds, byte[] Cars,
        byte[] Rules, byte[] Weather, int Penalty, int CompletedLaps);

    private readonly Dictionary<string, TeamRecord> _teamHistory = new();

    public bool CanDrive(string id) => id == "formula" ||
        Career?.LifeAndEconomy.OwnedSalaryVehicles.ContainsKey(id) == true ||
        Trophies.GiftedF1Collection.ContainsKey(id) ||
        (Store.OwnedItemIds.Contains(id) && Store.GetOwnedVehicleOrigin(id) == VehicleOrigin.PremiumCurrency);

    public void ResetSelection()
    {
        LeaveRace();
        VehicleId = "formula";
        GarageReturn = "SessionStepWizard";
        DuctOpening = 0.5f;
        SelectedCompound = null;
        Mode = SessionGameMode.QuickRace;
        Difficulty = "Médio";
        Laps = 3;
        DamageMode = DamageSimulationMode.Simulation;
    }

    public void LeaveRace()
    {
        if (CareerRace || GarageReturn == "CareerHub") GarageReturn = "SessionStepWizard";
        Resuming = Racing = CareerRace = false;
    }

    public void Recharge(string packId)
    {
        // This build is a local sandbox. Never send these test receipts to a real payment provider.
        string token = $"{SandboxSignedReceiptBillingGateway.RequiredReceiptPrefix}{packId}_{Guid.NewGuid():N}";
        Store.Vault.RechargeViaVerifiedRealMoneyPack(packId, token);
        _data.Shop.Add(new(packId, token));
        Save();
    }

    public void PurchasePremium(string itemId)
    {
        Store.PurchaseItemWithPremiumCurrencyOnly(itemId);
        _data.Shop.Add(new(itemId, null));
        Save();
    }

    public void CreateCareer(PilotProfile profile, CareerDifficultyLevel difficulty, DriverContractRole role)
    {
        var next = new ProgressData
        {
            Pilot = profile, Difficulty = difficulty, InitialRole = role, TeamSeed = GD.Randi(),
            Shop = _data.Shop, GrandPrixAwards = _data.GrandPrixAwards, Times = _data.Times
        };
        Career = Start(next);
        Profile = profile;
        _data = next;
        _teamHistory.Clear();
        Offers = Array.Empty<CareerContractProposal>();
        GarageReturn = "SessionStepWizard";
        Trophies = new TrophiesAndTeamGiftCollectionService(Repository);
        LoadGrandPrixAwards();
        Save();
    }

    private DeepCareerSimulation Start(ProgressData data) =>
        DeepCareerSimulation.StartNewCareer(Repository, data.Pilot!.Build(Downloads), data.Difficulty,
            AssistPanel.Load(DrivingAssists.Defaults(Downloads.IsModularDownloadActive)),
            data.TeamSeed, Downloads, data.InitialRole);

    public void Record(string action, string arg = "", int number = 0, string caption = "")
    {
        _data.CareerHistory.Add(new(action, arg, number, caption));
        Save();
    }

    public void Save()
    {
        if (Career != null) _data.Pilot = Profile;
        string path = SavePath;
        string tmp = path + ".tmp";
        try
        {
            using (var file = File.Create(tmp)) JsonSerializer.Serialize(file, _data);
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static void ReloadForCheck()
    {
        if (!Testing) throw new InvalidOperationException("Releitura reservada ao teste de interface.");
        _current = new GameAppState(reloadTest: true);
    }

    private void LoadGrandPrixAwards()
    {
        foreach (var earned in _data.GrandPrixAwards)
            Trophies.AwardGrandPrixTrophy(earned.SeasonYear, earned.CircuitId, earned.FinishingPosition, earned.EarnedInMode);
    }

    private void LoadSave()
    {
        if (!File.Exists(SavePath)) return;
        try
        {
            using var file = File.OpenRead(SavePath);
            _data = JsonSerializer.Deserialize<ProgressData>(file) ?? throw new InvalidDataException("Save vazio.");
            if (_data.Version != 1) throw new InvalidDataException("Versão de save incompatível.");
            foreach (var op in _data.Shop)
            {
                if (op.SandboxReceipt != null) Store.Vault.RechargeViaVerifiedRealMoneyPack(op.Item, op.SandboxReceipt);
                else Store.PurchaseItemWithPremiumCurrencyOnly(op.Item);
            }
            LoadGrandPrixAwards();
            if (_data.Pilot != null)
            {
                Profile = _data.Pilot;
                Career = Start(_data);
                foreach (var op in _data.CareerHistory) Replay(op);
                if (_data.Snapshot is { } saved)
                {
                    var car = ReadCar(saved.Cars);
                    Career.CaptureSessionReliabilitySnapshot(in car);
                }
            }
            foreach (var lap in _data.Times)
            {
                bool official = lap.LeaderboardPool.StartsWith(SegregatedTimeTrialLeaderboardService.OfficialF1PoolPrefix,
                    StringComparison.Ordinal);
                int? year = official ? int.Parse(lap.LeaderboardPool[^4..]) : null;
                var origin = lap.LeaderboardPool == CompetitionPolicy.TimeTrialPool(VehicleOrigin.PremiumCurrency)
                    ? VehicleOrigin.PremiumCurrency : VehicleOrigin.CareerMoney;
                Trials.SubmitTimeTrialLap(lap.PlayerName, lap.VehicleId, lap.CircuitId, lap.LapTimeMilliseconds, origin, year);
            }
        }
        catch (Exception ex) when (!Testing && ex is not OutOfMemoryException)
        {
            string backup = SavePath + "." + DateTime.UtcNow.Ticks + ".bak";
            File.Move(SavePath, backup);
            GD.PushWarning($"Save incompatível preservado em {backup}. {ex.Message}");
            _data = new ProgressData();
            Career = null;
            _teamHistory.Clear();
            Profile = new PilotProfile();
            Offers = Array.Empty<CareerContractProposal>();
            Trophies = new TrophiesAndTeamGiftCollectionService(Repository);
            Store = new EthicalPremiumStoreService(new PremiumCurrencyVault());
        }
    }

    private void Replay(Change op)
    {
        var c = Career!;
        var life = c.LifeAndEconomy;
        switch (op.Action)
        {
            case "car": life.PurchaseDrivableCollectionVehicle(op.Arg); break;
            case "manager": life.HireSpecializedManager(op.Arg, c.CurrentCareerYearNumber); break;
            case "phone": life.PurchaseSmartphone(op.Arg); break;
            case "post": life.PublishSocialMediaPost((SocialPostType)op.Number, op.Caption); break;
            case "followers": life.BuyFollowersPackage(op.Number, long.Parse(op.Arg)); break;
            case "clothing": life.PurchaseAndEquipClothing(op.Arg); break;
            case "helmet": life.UpgradeHelmetEditorNextTier(); break;
            case "replace": c.ReplacePowertrainComponent((PowertrainPoolComponentKind)op.Number); break;
            case "interview": c.CompleteFreePracticeTechnicalInterview(1, (FreePracticeTechnicalTopic)op.Number, op.Arg == "1"); break;
            case "program": c.CompleteTestDriverProgramSession(op.Number / 3f); break;
            case "sign": c.SignContractProposal(Offers[op.Number]); Offers = Array.Empty<CareerContractProposal>(); break;
            case "advance": RollOver(uint.Parse(op.Arg)); break;
            case "race":
                var car = ReadCar(Convert.FromBase64String(op.Arg));
                var start = car;
                c.ApplyPersistedComponentsToCar(ref start);
                Classify(in car, op.Number);
                break;
            default: throw new InvalidDataException("Operação desconhecida no save.");
        }
    }

    private static VehiclePhysicsState ReadCar(byte[] bytes) => MemoryMarshal.Read<VehiclePhysicsState>(bytes);

    public void PrepareCareerGarage()
    {
        var c = Career!;
        Year = c.CurrentSeasonYear;
        var teams = Repository.GetSeason(Year).Constructors;
        TeamIndex = teams.ToList().FindIndex(t => t.ConstructorId == c.CurrentConstructorId);
        if (TeamIndex < 0) throw new InvalidOperationException("Equipe sem inscrição para esta temporada.");
        RoundIndex = c.CurrentSeasonFinishPositions.Count + c.CurrentSeasonDnfs;
        DriverName = Profile.FullName;
        DriverNumber = c.ActiveCarNumber;
        Weather = WeatherCondition.Dry;
        GarageReturn = "CareerHub";
        VehicleId = "formula";
        Mode = SessionGameMode.GrandPrix;
        Laps = 3;
        DuctOpening = _data.CareerDuct;
        SelectedCompound = _data.CareerTire;
        DamageMode = DamageSimulationMode.Simulation;
        Difficulty = c.LockedDifficulty switch
        {
            CareerDifficultyLevel.Easy => "Fácil", CareerDifficultyLevel.Hard => "Difícil", _ => "Médio"
        };
    }

    public void SaveCareerGarage()
    {
        _data.CareerDuct = DuctOpening;
        _data.CareerTire = SelectedCompound;
        Save();
    }

    public void StartCareerRace(Node source, bool resume)
    {
        if (Career == null || Career.IsCareerEnded || Career.CurrentRole != DriverContractRole.Titular ||
            Offers.Count != 0 || resume != HasCareerSession) return;
        PrepareCareerGarage();
        if (RoundIndex >= Repository.GetCalendar(Year).Rounds.Count) return;
        CareerRace = true;
        Resuming = resume;
        ScreenRouter.Race(source);
    }

    internal void SaveSession(RaceCheckpoint checkpoint, in VehiclePhysicsState car)
    {
        Career!.CaptureSessionReliabilitySnapshot(in car);
        _data.Snapshot = checkpoint;
        Save();
    }

    internal void FinishRace(in VehiclePhysicsState car, int position)
    {
        string circuit = Repository.GetCalendar(Year).Rounds[RoundIndex].CircuitId;
        if (CareerRace)
        {
            Classify(in car, position);
            _data.Snapshot = null;
            _data.CareerTire = null;
            Record("race", Convert.ToBase64String(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in car, 1))), position);
        }
        else if (Mode == SessionGameMode.GrandPrix && !car.IsRetiredDnf && position <= 3)
        {
            _data.GrandPrixAwards.Add(Trophies.AwardGrandPrixTrophy(Year, circuit, position, TrophySourceMode.GrandPrixMode));
            Save();
        }
        else if (Mode == SessionGameMode.TimeTrial && car.BestLapTimeSec > 0)
        {
            var origin = Store.OwnedItemIds.Contains(VehicleId) ? VehicleOrigin.PremiumCurrency : VehicleOrigin.CareerMoney;
            string id = VehicleId == "formula" ? Repository.GetSeason(Year).Constructors[TeamIndex].ConstructorId : VehicleId;
            _data.Times.Add(Trials.SubmitTimeTrialLap(DriverName, id, circuit,
                (int)MathF.Round(car.BestLapTimeSec * 1000), origin, VehicleId == "formula" ? Year : null));
            Save();
        }
    }

    private void Classify(in VehiclePhysicsState car, int position)
    {
        var c = Career!;
        // Only commit the grid penalty with the race result, so a discarded start can be retried.
        c.PowertrainPool.ConsumePendingGridPenaltyForRaceStart();
        var rounds = Repository.GetCalendar(c.CurrentSeasonYear).Rounds;
        int index = c.CurrentSeasonFinishPositions.Count + c.CurrentSeasonDnfs;
        string? trophy = null;
        if (!car.IsRetiredDnf && position <= 3)
            trophy = Trophies.AwardGrandPrixTrophy(c.CurrentSeasonYear, rounds[index].CircuitId,
                position, TrophySourceMode.CareerMode).TrophyId;
        c.RecordGrandPrixClassification(position, rounds.Count - index - 1, in car, trophy);
    }

    internal bool HasProjectedMerit()
    {
        if (Career is not { IsCareerEnded: false, CurrentRole: DriverContractRole.Titular } driver || Offers.Count > 0) return false;
        var past = _teamHistory.GetValueOrDefault(driver.CurrentConstructorId, new TeamRecord(0, 0));
        int wins = past.Wins + driver.CurrentSeasonWins;
        return wins >= 3 || (past.Seasons >= 1 && wins >= 1)
            || driver.CurrentSeasonPoints > Repository.GetSeason(driver.CurrentSeasonYear).WorldDriversChampion.Points;
    }

    public void AdvanceSeason()
    {
        if (HasCareerSession || Offers.Count != 0) return;
        uint seed = GD.Randi();
        RollOver(seed);
        _data.CareerTire = null;
        Record("advance", seed.ToString());
    }

    private void RollOver(uint seed)
    {
        var c = Career!;
        int year = c.CurrentSeasonYear;
        string constructor = c.CurrentConstructorId;
        int wins = c.CurrentSeasonWins;
        bool titular = c.CurrentRole == DriverContractRole.Titular;
        bool title = titular && c.CurrentSeasonPoints > Repository.GetSeason(year).WorldDriversChampion.Points;
        bool dismissed = titular && c.CurrentCareerYearNumber == 1 && c.CurrentSeasonFinishPositions.Count >= 5
            && c.CurrentSeasonPoints <= 0 && c.CurrentSeasonFinishPositions.Average() >= 19.5;
        if (c.CurrentRole == DriverContractRole.ReserveDriver)
        {
            c.SkipReserveSeasonDirectlyToNextYear(seed, out var reserveOffers);
            Offers = reserveOffers;
        }
        else
        {
            c.ConcludeSeasonAndNegotiate(title, seed, out var contracts);
            Offers = contracts;
        }
        if (!titular) return;
        var history = _teamHistory.GetValueOrDefault(constructor, new TeamRecord(0, 0));
        var merit = new TeamRecord(history.Seasons + 1, history.Wins + wins);
        _teamHistory[constructor] = merit;
        foreach (var gift in TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog)
            if (gift.RequiredConstructorId == constructor && !Trophies.GiftedF1Collection.ContainsKey(gift.GiftCarId))
                Trophies.TryEvaluateAndGrantTeamGiftCar(gift.GiftCarId, constructor, year, dismissed,
                    merit.Seasons, merit.Wins, title, out _, out _);
    }
}
