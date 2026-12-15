using System.Security.Cryptography;
using System.Text.Json;
using F1Sim.TelemetryCli;
using F1SimCore.Physics.Contracts;
using F1SimCore.Physics.Streaming;
using Xunit;

namespace F1Sim.Tests;

public sealed class StreamingAndEconomyTests
{
    private const int Page = PagedAssetReader.PageBytes;
    private const long GiB = 1L << 30;

    // Virtual source exercises large seeks on all platforms without reserving
    // tens of gigabytes or assuming that the filesystem supports sparse files.
    private sealed class VirtualPack : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => 30 * GiB + 7;
        public override long Position { get; set; }
        public int Reads { get; private set; }
        public bool FailRead { get; set; }

        public override int Read(Span<byte> destination)
        {
            if (FailRead)
            {
                destination.Clear();
                throw new IOException("Interrupted pack read.");
            }
            int count = (int)System.Math.Min(destination.Length, Length - Position);
            Assert.InRange(count, 1, Page);
            destination[..count].Fill((byte)(Position / Page % 251));
            Position += count;
            Reads++;
            return count;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override long Seek(long offset, SeekOrigin origin) => Position = offset + (origin switch
        {
            SeekOrigin.Begin => 0,
            SeekOrigin.Current => Position,
            SeekOrigin.End => Length,
            _ => throw new ArgumentOutOfRangeException(nameof(origin))
        });
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public void Library30GiB_UsesBoundedLruAcrossBoundaries_AndReleasesPages()
    {
        using var pack = new VirtualPack();
        using var reader = new PagedAssetReader(pack, 2 * Page + 100, leaveOpen: true);
        Assert.Equal(524_288, reader.ReservedPageBytes);
        Span<byte> result = stackalloc byte[2];
        foreach (long offset in new[] { 10 * GiB, 20 * GiB, 10 * GiB, 30 * GiB, 10 * GiB })
        {
            reader.ReadExactly(offset, result);
            Assert.Equal((byte)(offset / Page % 251), result[0]);
        }
        Assert.Equal(3, pack.Reads); // 20 GiB evicted, 10 GiB reused twice.
        reader.ReadExactly(30 * GiB - 1, result);
        Assert.Equal((byte)((30 * GiB / Page - 1) % 251), result[0]);
        Assert.Equal((byte)(30 * GiB / Page % 251), result[1]);
        reader.ReadExactly(pack.Length - 2, result);
        reader.ReadExactly(pack.Length, Span<byte>.Empty);
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ReadExactly(long.MaxValue, new byte[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ReadExactly(-1, new byte[2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.ReadExactly(pack.Length - 1, new byte[2]));
        reader.Dispose();
        Assert.Equal(0, reader.ReservedPageBytes);
        Assert.Throws<ObjectDisposedException>(() => reader.ReadExactly(0, new byte[1]));
    }

    [Fact]
    public void InterruptedPack_DoesNotExposePartialData_AndWarmHitsAllocateNothing()
    {
        using var pack = new VirtualPack();
        using var reader = new PagedAssetReader(pack, Page);
        byte[] result = new byte[8];
        reader.ReadExactly(Page, result);
        pack.FailRead = true;
        Assert.Throws<IOException>(() => reader.ReadExactly(0, result));
        pack.FailRead = false;
        reader.ReadExactly(Page, result);
        Assert.Equal(1, result[0]);
        Assert.Equal(2, pack.Reads);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) reader.ReadExactly(Page + i, result);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(0L, allocated);
        Assert.Equal(2, pack.Reads);
    }

    [Fact]
    public void MobileDiskQuota_AppliesToWholeLibrary_WithoutCappingDesktop()
    {
        using var contract = LoadContract("physics");
        var streaming = contract.RootElement.GetProperty("streaming_and_multiplayer_ready");
        long mobileLimit = streaming.GetProperty("mobile_max_storage_gb").GetInt64() * 1_000_000_000L;
        Assert.Equal(PagedAssetReader.MobileStorageBytes, mobileLimit);
        Assert.Equal(JsonValueKind.Null, streaming.GetProperty("pc_storage_limit_gb").ValueKind);
        Assert.True(PagedAssetReader.CanStageModule(mobileLimit - 12, 12, mobile: true));
        Assert.False(PagedAssetReader.CanStageModule(mobileLimit - 12, 13, mobile: true));
        Assert.True(PagedAssetReader.CanStageModule(30 * GiB, GiB, mobile: false));
        Assert.False(PagedAssetReader.CanStageModule(1, long.MaxValue, mobile: false));
        Assert.False(PagedAssetReader.CanStageModule(-1, 10, mobile: true));
        Assert.False(PagedAssetReader.CanStageModule(1, -1, mobile: true));
    }

    [Fact]
    public void ModularDownload_VerifiesLengthAndHash_ProtectsBaseAndKeepsOtherPacks()
    {
        byte[] module = "season-2026"u8.ToArray();
        byte[] hash = SHA256.HashData(module);
        using var stage = new MemoryStream(module);
        stage.Position = 4;
        Assert.True(PagedAssetReader.VerifyModule(stage, module.Length, hash));
        Assert.Equal(4, stage.Position);
        Assert.False(PagedAssetReader.VerifyModule(stage, module.Length + 1, hash));
        module[0] ^= 1;
        Assert.False(PagedAssetReader.VerifyModule(stage, module.Length, hash));

        var manager = new ModularStoragePackManager();
        string baseId = manager.Packs.Single(p => p.IsProtectedPilotBasePack).PackId;
        var removable = manager.Packs.First(p => p.Status == PackInstallStatus.InstalledModularRemovable);
        float before = manager.TotalInstalledMegabytes;
        Assert.False(manager.UninstallPackToFreeSpace(baseId, out _));
        Assert.True(manager.UninstallPackToFreeSpace(removable.PackId, out float freed));
        Assert.Equal(before - freed, manager.TotalInstalledMegabytes, 3);
        Assert.False(manager.UninstallPackToFreeSpace(removable.PackId, out _));
        manager.PauseOrResumePackInstall(removable.PackId);
        Assert.Equal(PackInstallStatus.DownloadPaused, removable.Status);
        manager.PauseOrResumePackInstall(removable.PackId);
        Assert.Equal(PackInstallStatus.InstalledModularRemovable, removable.Status);
        Assert.Equal(before, manager.TotalInstalledMegabytes);
    }

    private static JsonDocument LoadContract(string name)
    {
        string root = Path.GetFullPath(Path.Combine(Program.LocateDataDirectory(), ".."));
        using var file = File.OpenRead(Path.Combine(root, "schemas", name + "_contract.json"));
        using var reader = new PagedAssetReader(file);
        Assert.InRange(reader.Length, 1, Page);
        Assert.Equal(reader.Length, reader.ReservedPageBytes);
        byte[] data = new byte[reader.Length];
        reader.ReadExactly(0, data);
        return JsonDocument.Parse(data);
    }

    [Fact]
    public void RepositoryContracts_IsolateWalletsAndOnlineAdmission()
    {
        using var contract = LoadContract("economy_isolation");
        var wallets = contract.RootElement.GetProperty("wallets");
        var career = wallets.GetProperty("CareerMoney");
        var premium = wallets.GetProperty("PremiumCurrency");
        Assert.False(career.GetProperty("convertible_to_premium_currency").GetBoolean());
        Assert.False(career.GetProperty("purchasable_with_real_money").GetBoolean());
        Assert.False(premium.GetProperty("convertible_to_career_money").GetBoolean());
        Assert.False(premium.GetProperty("earned_via_gameplay").GetBoolean());
        Assert.False(premium.GetProperty("earned_via_salary_or_rewards").GetBoolean());
        Assert.True(premium.GetProperty("purchasable_exclusively_with_real_money").GetBoolean());
        Assert.True(premium.GetProperty("direct_real_money_item_purchase_forbidden").GetBoolean());
        Assert.Contains("driver_salary", career.GetProperty("earned_via").EnumerateArray().Select(e => e.GetString()));
        var audit = contract.RootElement.GetProperty("qa_audit_assertions");
        foreach (string key in new[] { "zero_conversion_routes_between_wallets",
            "zero_gameplay_sources_of_premium_currency", "zero_direct_fiat_item_endpoints",
            "premium_vehicles_rejected_in_multiplayer_lobby", "time_trial_leaderboards_strictly_partitioned" })
            Assert.True(audit.GetProperty(key).GetBoolean());

        var groups = contract.RootElement.GetProperty("competitive_segregation");
        var salaryCar = groups.GetProperty("career_salary_vehicles");
        var premiumCar = groups.GetProperty("premium_currency_vehicles");
        using var physics = LoadContract("physics");
        var reference = physics.RootElement.GetProperty("seasons_and_vehicle_classes")
            .GetProperty("non_f1_collection_vehicles").GetProperty("reference_vehicle");
        Assert.Equal(reference.GetProperty("id").GetString(), salaryCar.GetProperty("example").GetString());
        Assert.True(salaryCar.GetProperty("allowed_in_multiplayer_online").GetBoolean());
        Assert.False(premiumCar.GetProperty("allowed_in_multiplayer_online").GetBoolean());
        Assert.False(premiumCar.GetProperty("mix_with_career_vehicle_leaderboards").GetBoolean());
        Assert.True(CompetitionPolicy.CanEnterOnline(VehicleOrigin.CareerMoney));
        Assert.False(CompetitionPolicy.CanEnterOnline(VehicleOrigin.PremiumCurrency));
        Assert.False(CompetitionPolicy.CanEnterOnline((VehicleOrigin)255));
        Assert.Null(CompetitionPolicy.TimeTrialPool(VehicleOrigin.Unknown));
        Assert.True(salaryCar.GetProperty("allowed_in_time_trial").GetBoolean());
        Assert.True(premiumCar.GetProperty("allowed_in_time_trial").GetBoolean());
        string? salaryPool = CompetitionPolicy.TimeTrialPool(VehicleOrigin.CareerMoney);
        string? premiumPool = CompetitionPolicy.TimeTrialPool(VehicleOrigin.PremiumCurrency);
        Assert.Equal(salaryCar.GetProperty("leaderboard_pool").GetString(), salaryPool);
        Assert.Equal(premiumCar.GetProperty("leaderboard_pool").GetString(), premiumPool);
        Assert.NotEqual(salaryPool, premiumPool);
    }

    [Fact]
    public void Career_ClampsEligibleSeasonsAndRequiresMeritForMercedesReward()
    {
        using var contract = LoadContract("economy_isolation");
        var rules = contract.RootElement.GetProperty("career_and_historical_rules");
        int example = rules.GetProperty("example_dob_2008_01_29_debut_season").GetInt32();
        var ages = rules.GetProperty("debut_age_range");
        var limits = rules.GetProperty("season_clamp");
        Assert.Equal(2026, example);
        for (uint draw = 0; draw <= 23; draw++)
        {
            Assert.Equal(example, CompetitionPolicy.DebutSeason(new DateOnly(2008, 1, 29), draw));
            for (int year = 1927; year <= 2008; year++)
            {
                int? season = CompetitionPolicy.DebutSeason(new DateOnly(year, 1, 1), draw);
                Assert.NotNull(season);
                Assert.InRange(season.Value, limits[0].GetInt32(), limits[1].GetInt32());
                Assert.InRange(season.Value - year, ages[0].GetInt32(), ages[1].GetInt32());
            }
        }
        Assert.Null(CompetitionPolicy.DebutSeason(new DateOnly(2009, 1, 1), 0));
        Assert.Null(CompetitionPolicy.DebutSeason(new DateOnly(1926, 1, 1), 0));
        Assert.True(rules.GetProperty("world_champion_number_1_lottery").GetBoolean());
        Assert.NotEqual(CompetitionPolicy.ChampionUsesNumberOne(0), CompetitionPolicy.ChampionUsesNumberOne(1));
        var reward = rules.GetProperty("team_reward_car_exclusivity");
        string team = reward.GetProperty("required_team").GetString()!;
        int referenceYear = reward.GetProperty("min_season").GetInt32();
        Assert.True(reward.GetProperty("requires_merit").GetBoolean());
        Assert.False(CompetitionPolicy.CanClaimW11(team, referenceYear, true));
        Assert.False(CompetitionPolicy.CanClaimW11("Other", referenceYear + 1, true));
        Assert.False(CompetitionPolicy.CanClaimW11(team, referenceYear + 1, false));
        Assert.True(CompetitionPolicy.CanClaimW11(team, referenceYear + 1, true));
    }

    // Canonical IDs and constructor keys for the ten meritGiftCar season records.
    [Theory]
    [InlineData("alfa_158_1950", "alfa", 1950)]
    [InlineData("lotus_79_1978", "team_lotus", 1978)]
    [InlineData("mclaren_mp4_4_1988", "mclaren", 1988)]
    [InlineData("williams_fw14b_1992", "williams", 1992)]
    [InlineData("benetton_b195_1995", "benetton", 1995)]
    [InlineData("ferrari_f2004_2004", "ferrari", 2004)]
    [InlineData("renault_r25_2005", "renault", 2005)]
    [InlineData("brawn_bgp001_2009", "brawn", 2009)]
    [InlineData("mercedes_w11_2020", "mercedes", 2020)]
    [InlineData("red_bull_rb19_2023", "red_bull", 2023)]
    public void TeamGift_RequiresMeritMatchingConstructorAndLaterSeason(string modelId, string constructor, int origin)
    {
        Assert.EndsWith($"_{origin}", modelId);
        int firstEligible = origin + 1;
        string other = constructor == "ferrari" ? "mercedes" : "ferrari";
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(constructor, constructor, origin, origin - 1, true));
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(constructor, constructor, origin, origin, true));
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(constructor, other, origin, firstEligible, true));
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(constructor, constructor, origin, firstEligible, false));
        Assert.True(CompetitionPolicy.CanClaimTeamGiftCar(constructor, constructor, origin, firstEligible, true));
        Assert.True(CompetitionPolicy.CanClaimTeamGiftCar(constructor, constructor.ToUpperInvariant(), origin, 2026, true));
    }

    [Fact]
    public void TeamGift_RejectsMissingIdsAndRespectsHistoricalBounds()
    {
        foreach (string? invalid in new[] { null, "", "  " })
        {
            Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(invalid!, "alfa", 1950, 1951, true));
            Assert.False(CompetitionPolicy.CanClaimTeamGiftCar("alfa", invalid!, 1950, 1951, true));
            Assert.False(CompetitionPolicy.CanClaimTeamGiftCar(invalid!, invalid!, 1950, 1951, true));
        }
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar("alfa", "alfa", 1949, 1951, true));
        Assert.False(CompetitionPolicy.CanClaimTeamGiftCar("alfa", "alfa", 1950, 2027, true));
        Assert.True(CompetitionPolicy.CanClaimTeamGiftCar("mclaren", "McLaren", 2025, 2026, true));
        Assert.True(CompetitionPolicy.CanClaimW11("MERCEDES", 2021, true));
        Assert.False(CompetitionPolicy.CanClaimW11("mercedes", 2027, true));
    }
}
