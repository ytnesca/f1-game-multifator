using System;
using System.Linq;
using F1Sim.Career;
using F1Sim.EconomySocial;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class CareerHub
{
    private void DrawManagers()
    {
        bool unlocked = Driver.CurrentCareerYearNumber >= 2 && !Driver.IsCareerEnded;
        Heading("Empresários", unlocked
            ? "Compare benefícios e honorários anuais. Uma nova contratação substitui o empresário atual."
            : Driver.IsCareerEnded ? "Carreira encerrada." : "A contratação fica disponível no segundo ano de carreira.");
        foreach (var manager in CareerLifeAndEconomyHub.ManagersCatalog)
        {
            bool active = Economy.ActiveManager?.ManagerId == manager.ManagerId;
            var card = Card(_body);
            var row = Broadcast.HBox();
            card.AddChild(row);
            row.AddChild(Flow(manager.FullName, 26, Broadcast.White, true));
            var button = BuyButton("Hire_" + manager.ManagerId, manager.AnnualFeeCareerMoney, () =>
            {
                Economy.HireSpecializedManager(manager.ManagerId, Driver.CurrentCareerYearNumber);
                App.Record("manager", manager.ManagerId);
                return $"{manager.FullName} representa você a partir de agora.";
            }, active ? "Contratado" : !unlocked ? "Indisponível" : null);
            row.AddChild(button);
            card.AddChild(Flow(manager.DescriptionPtBr, 21, Broadcast.Muted));
            if (active && Year < 2026 && manager.Specialization == ManagerSpecialization.CompetitivenessIntelligence)
            {
                var next = App.Repository.GetSeason(Year + 1);
                float roll = ((App.Profile.DebutDraw ^ ((uint)Year * 2654435761u)) & 0xFFFFu) / 65536f;
                string predicted = Economy.PredictNextSeasonDominantConstructor(next, roll);
                var team = next.Constructors.FirstOrDefault(c => c.ConstructorId == predicted);
                if (team != null)
                    card.AddChild(Flow($"Favorita para {Year + 1}    /    {team.ConstructorName}", 22, Broadcast.Green, true));
            }
        }
    }

    private void DrawDealership()
    {
        Heading("Concessionária", "Carros da coleção podem correr no Time Trial e em salas de veículos de rua.");
        foreach (var car in CareerLifeAndEconomyHub.SalaryVehicleDealership)
        {
            var spec = car.BuildPhysicsSpec();
            var panel = Card(_body);
            var row = Broadcast.HBox();
            panel.AddChild(row);
            row.AddChild(Flow(car.DisplayName, 28, Broadcast.White, true));
            bool owned = Economy.OwnedSalaryVehicles.ContainsKey(car.VehicleId);
            row.AddChild(BuyButton("Buy_" + car.VehicleId, car.PriceCareerMoney, () =>
            {
                Economy.PurchaseDrivableCollectionVehicle(car.VehicleId);
                App.Record("car", car.VehicleId);
                return $"{car.DisplayName} adicionado à garagem.";
            }, owned ? "Na garagem" : null));
            panel.AddChild(Flow($"{(spec.FrontWheelDrive ? "Tração dianteira" : "Tração traseira")}    /    " +
                $"{spec.EngineCylinderCount} cilindros    /    {spec.DryMassKg:0} kg    /    {spec.MaxRpm:0} rpm", 22, Broadcast.Muted));
        }
    }

    private static readonly string[] PostLabels = ["Foto do paddock", "Estilo de vida", "Ensaio fotográfico"];
    private const int PostsPerPage = 6;
    private int _postsShown = PostsPerPage;

    private void DrawSocial()
    {
        Heading("Rede social", $"{Number(Economy.FollowersCount)} seguidores    /    {Economy.EquippedSmartphone.ModelNamePtBr}");
        var card = Card(_body);
        var compose = Broadcast.HBox(14);
        card.AddChild(compose);
        var category = new OptionButton { Name = "PostCategory", FocusMode = FocusModeEnum.None };
        foreach (string text in PostLabels) category.AddItem(text);
        compose.AddChild(category);
        var caption = new LineEdit
        {
            Name = "PostCaption", PlaceholderText = "Como foi o dia na pista?", MaxLength = 240,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, VirtualKeyboardEnabled = true
        };
        compose.AddChild(caption);
        compose.AddChild(Act("Publish", "Publicar", () => Commit(() =>
        {
            if (string.IsNullOrWhiteSpace(caption.Text)) throw new InvalidOperationException("Escreva uma legenda para publicar.");
            var post = Economy.PublishSocialMediaPost((SocialPostType)category.Selected, caption.Text);
            App.Record("post", number: category.Selected, caption: caption.Text);
            _postsShown = PostsPerPage;
            return $"Publicação #{post.PostId}    •    +{Number(post.NewFollowersGained)} seguidores.";
        }), true));
        card.AddChild(Flow("Seu celular e a roupa equipada influenciam o alcance das postagens na carreira.", 19, Broadcast.Muted));
        if (Economy.SocialFeed.Count == 0)
            _body.AddChild(Flow("Suas primeiras publicações aparecerão aqui.", 22, Broadcast.Muted));
        foreach (var post in Economy.SocialFeed.Reverse().Take(_postsShown))
        {
            var tile = Card(_body);
            var row = Broadcast.HBox(18);
            tile.AddChild(row);
            var portrait = new PilotPortrait { Pilot = App.Profile, Outfit = Economy.EquippedCasualClothingId,
                Helmet = post.PostType == SocialPostType.PaddockPhoto };
            row.AddChild(portrait);
            portrait.CustomMinimumSize = new(162, 150);
            var entry = Broadcast.VBox(8);
            entry.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(entry);
            entry.AddChild(Flow($"{App.Profile.FullName}    /    {PostLabels[(int)post.PostType]}    /    #{post.PostId}",
                20, Broadcast.Muted, true));
            entry.AddChild(Flow(post.CaptionPtBr, 25, Broadcast.White));
            entry.AddChild(Flow($"Qualidade da foto    {post.PhotoQualityScore.ToString("N0", Locale)}", 18, Broadcast.Muted));
            entry.AddChild(Flow($"{Number(post.LikesReceived)} curtidas     •     +{Number(post.NewFollowersGained)} seguidores",
                20, Broadcast.Green, true));
        }
        if (_postsShown < Economy.SocialFeed.Count)
            _body.AddChild(Act("MorePosts", "Ver mais publicações", () => { _postsShown += PostsPerPage; Rebuild(); }));
    }

    private void DrawPhoneStore()
    {
        Heading("Celulares e seguidores", "Seu celular melhora a qualidade das fotos e o engajamento das publicações.");
        var phones = Card(_body);
        foreach (var phone in CareerLifeAndEconomyHub.SmartphoneCatalog)
        {
            var row = Broadcast.HBox(16);
            phones.AddChild(row);
            row.AddChild(Flow(phone.ModelNamePtBr, 22, Broadcast.White, true));
            row.AddChild(Broadcast.Text("Engajamento  ×" + phone.EngagementMultiplier.ToString("0.00", Locale), 19, Broadcast.Muted));
            var current = Economy.EquippedSmartphone.Tier;
            row.AddChild(BuyButton("Buy_" + phone.PhoneId, phone.PriceCareerMoney, () =>
            {
                Economy.PurchaseSmartphone(phone.PhoneId);
                App.Record("phone", phone.PhoneId);
                return "Celular equipado.";
            }, current == phone.Tier ? "Equipado" : current > phone.Tier ? "Modelo anterior" : null));
        }
        var followers = Card(_body);
        followers.AddChild(Flow($"{Number(Economy.FollowersCount)} seguidores na carreira", 23, Broadcast.White, true));
        var packs = Broadcast.HBox(14);
        followers.AddChild(packs);
        foreach (var (amount, cost) in new[] { (1_000, 750), (5_000, 3_000), (10_000, 5_500) })
        {
            var pack = BuyButton("Followers" + amount, cost, () =>
            {
                Economy.BuyFollowersPackage(amount, cost);
                App.Record("followers", cost.ToString(System.Globalization.CultureInfo.InvariantCulture), amount);
                return $"+{Number(amount)} seguidores na rede da carreira.";
            });
            pack.Text = $"+{Number(amount)}  •  {Coins(cost)}";
            pack.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            packs.AddChild(pack);
        }
    }

    private Button BuyButton(string id, long price, Func<string> buy, string? blocked = null)
    {
        var button = Act(id, blocked ?? Coins(price), () => Commit(buy));
        bool expensive = price > Economy.Wallet.Balance;
        button.CustomMinimumSize = new Vector2(235, 58);
        button.Disabled = blocked != null || expensive;
        button.AddThemeColorOverride("font_color", Cash);
        if (expensive && blocked == null) button.TooltipText = "Saldo da carreira insuficiente.";
        if (blocked != null && price > 0) button.TooltipText = Coins(price);
        return button;
    }
}
