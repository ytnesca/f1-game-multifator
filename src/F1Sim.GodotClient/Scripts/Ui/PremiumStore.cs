using System;
using System.Globalization;
using System.Linq;
using F1Sim.ModularDownload;
using F1Sim.StorePremium;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class PremiumStore : StudioPage
{
    private enum Department { Recharge, Helmets, Celebrations, Cars }
    private Department _department;
    private PremiumCurrencyRechargePack? _pack;
    private PremiumStoreCatalogItem? _item;
    private string _notice = "";
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Color Premium = new("F1C40F");

    protected override string Title => "Loja Premium";
    private static string Price(long amount) => $"PM {amount.ToString("N0", Brazil)}";
    private static string Fiat(decimal amount) => $"R$ {amount.ToString("N2", Brazil)}";

    protected override void Build()
    {
        var summary = Broadcast.HBox(16);
        Body.AddChild(summary);
        var balance = Txt($"Créditos Premium    /    {Price(App.Store.Vault.Balance)}", 32, Premium, true);
        balance.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        summary.AddChild(balance);
        summary.AddChild(Broadcast.Text("LOJA DE TESTE    •    SEM COBRANÇA REAL", 21, Broadcast.Muted, true));
        Status.Text = _notice.Length > 0 ? _notice : "Créditos obtidos por pacotes de recarga. O saldo da carreira é independente.";
        if (_pack != null || _item != null)
        {
            Confirmation();
            return;
        }

        var tabs = Broadcast.HBox();
        Body.AddChild(tabs);
        void Tab(Department target, string text)
        {
            var button = Btn($"Store{target}", text, () =>
            {
                _department = target;
                _notice = "";
                Rebuild();
            }, target == _department);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tabs.AddChild(button);
        }
        Tab(Department.Recharge, "Recarga");
        Tab(Department.Helmets, "Capacetes históricos");
        Tab(Department.Celebrations, "Comemorações");
        Tab(Department.Cars, "Veículos exclusivos");
        if (_department == Department.Recharge) Packs();
        else Items();
    }

    private void Packs()
    {
        Body.AddChild(Txt("Escolha um pacote para simular a recarga. Os valores em reais são ilustrativos.", 23, Broadcast.Muted));
        var row = Broadcast.HBox(16);
        Body.AddChild(row);
        int level = 0;
        foreach (var pack in PremiumCurrencyVault.RechargePacks)
        {
            var card = Card(row);
            card.AddChild(new StoreEmblem { Level = ++level, CustomMinimumSize = new Vector2(0, 150) });
            var amount = Txt(Price(pack.GrantedPremiumCurrency), 42, Premium, true);
            amount.HorizontalAlignment = HorizontalAlignment.Center;
            card.AddChild(amount);
            var price = Txt(Fiat(pack.FiatPriceBrl), 27, Broadcast.White, true);
            price.HorizontalAlignment = HorizontalAlignment.Center;
            card.AddChild(price);
            card.AddChild(Btn($"Pack_{pack.PackId}", "Simular recarga", () =>
            {
                _notice = "";
                _pack = pack;
                Rebuild();
            }));
        }
    }

    private void Items()
    {
        var category = _department switch
        {
            Department.Helmets => PremiumStoreCategory.HistoricalLegendHelmetReplica,
            Department.Celebrations => PremiumStoreCategory.SpecialPodiumCelebration,
            _ => PremiumStoreCategory.ExclusiveTimeTrialVehicle
        };
        var products = EthicalPremiumStoreService.Catalog.Where(item => item.Category == category).ToArray();
        int perRow = _department == Department.Helmets ? 3 : 2;
        HBoxContainer? row = null;
        for (int index = 0; index < products.Length; index++)
        {
            if (index % perRow == 0)
            {
                row = Broadcast.HBox(16);
                Body.AddChild(row);
            }
            var product = products[index];
            var card = Card(row!);
            bool owned = App.Store.OwnedItemIds.Contains(product.ItemId);
            bool affordable = App.Store.Vault.Balance >= product.PricePremiumCurrency;
            bool car = category == PremiumStoreCategory.ExclusiveTimeTrialVehicle;
            if (car)
            {
                var preview = new GarageTurntable { CustomMinimumSize = new(0, 218) };
                card.AddChild(preview);
                preview.Display(VehicleCatalog.Resolve(App, product.ItemId), product.ItemId);
            }

            var header = Broadcast.HBox(15);
            card.AddChild(header);
            if (!car)
                header.AddChild(new StoreEmblem
                {
                    Helmet = _department == Department.Helmets, Index = index,
                    CustomMinimumSize = new Vector2(94, 94)
                });
            var names = Broadcast.VBox(5);
            names.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            header.AddChild(names);
            string title = category switch
            {
                PremiumStoreCategory.HistoricalLegendHelmetReplica => product.InspiredLegendOrTag,
                PremiumStoreCategory.SpecialPodiumCelebration => product.DisplayNamePtBr.Split(" — ")[^1],
                _ => product.DisplayNamePtBr
            };
            names.AddChild(Txt(title, 26, Broadcast.White, true));
            names.AddChild(Txt(Price(product.PricePremiumCurrency), 24, Premium, true));
            card.AddChild(Txt(product.UiComplianceBadgePtBr, 19, car ? Premium : Broadcast.Muted, true));
            var actions = Broadcast.HBox();
            card.AddChild(actions);
            if (car)
            {
                var inspect = Btn($"Inspect_{product.ItemId}", "Inspecionar", () =>
                {
                    App.Mode = SessionGameMode.TimeTrial;
                    App.VehicleId = product.ItemId;
                    App.GarageReturn = "PremiumStore";
                    Go("CarSelection");
                });
                inspect.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                actions.AddChild(inspect);
            }

            var buy = Btn($"Buy_{product.ItemId}", owned ? "Adquirido" : affordable ? "Comprar" : "Saldo insuficiente", () =>
            {
                _item = product;
                _notice = "";
                Rebuild();
            }, affordable && !owned);
            buy.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            buy.Disabled = owned || !affordable;
            actions.AddChild(buy);
        }
        int emptyCards = (perRow - products.Length % perRow) % perRow;
        for (int i = 0; i < emptyCards; i++) row!.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
    }

    private void Confirmation()
    {
        var pane = Card(Body);
        long before = App.Store.Vault.Balance;
        pane.AddChild(Txt(_pack != null ? "Confirmar recarga de teste" : "Confirmar compra", 37, Broadcast.White, true));
        if (_pack != null)
        {
            pane.AddChild(Txt(_pack.TitlePtBr, 29, Premium, true));
            pane.AddChild(Txt($"Referência de preço    /    {Fiat(_pack.FiatPriceBrl)}", 25, Broadcast.Muted));
            pane.AddChild(Txt("Esta simulação valida um recibo de teste. Nenhum pagamento será solicitado.", 23));
        }
        else if (_item != null)
        {
            pane.AddChild(Txt(_item.DisplayNamePtBr, 29, Broadcast.White, true));
            pane.AddChild(Txt(_item.UiComplianceBadgePtBr, 23, Broadcast.Muted));
            pane.AddChild(Txt($"Preço    /    {Price(_item.PricePremiumCurrency)}", 24, Premium, true));
        }
        long delta = _pack?.GrantedPremiumCurrency ?? -_item!.PricePremiumCurrency;
        pane.AddChild(new HSeparator());
        pane.AddChild(Txt($"Saldo após confirmação    /    {Price(before + delta)}", 30, Premium, true));
        var actions = Broadcast.HBox(16);
        pane.AddChild(actions);
        actions.AddChild(Btn("CancelPurchase", "Cancelar", Cancel));
        actions.AddChild(Btn(_pack != null ? "ConfirmRecharge" : "ConfirmPurchase",
            _pack != null ? "Confirmar simulação" : "Confirmar compra", Confirm, true));
    }

    private void Confirm()
    {
        var pack = _pack;
        var item = _item;
        _pack = null;
        _item = null;
        try
        {
            if (pack != null)
            {
                App.Recharge(pack.PackId);
                _notice = $"Recarga de teste concluída. Você recebeu {Price(pack.GrantedPremiumCurrency)}.";
            }
            else if (item != null)
            {
                App.PurchasePremium(item.ItemId);
                _notice = $"Compra concluída    /    {item.DisplayNamePtBr}";
            }
        }
        catch (InvalidOperationException e)
        {
            _notice = e.Message;
        }
        Rebuild();
    }

    private void Cancel()
    {
        _pack = null;
        _item = null;
        _notice = "Operação cancelada. Seu saldo permanece igual.";
        Rebuild();
    }

    protected override void Back()
    {
        if (_item != null || _pack != null) Cancel();
        else base.Back();
    }
}

/// <summary>Vector icons for the pack denominations and cosmetic catalogue.</summary>
internal partial class StoreEmblem : Control
{
    public int Level { get; init; }
    public bool Helmet { get; init; }
    public int Index { get; init; }
    private static readonly Color Gold = new("F1C40F");
    private static readonly string[] Paint = ["F4CD35", "EB3A3C", "359CFF", "AF76EE", "F4F8FF", "E64567", "306AFF", "63CBCE", "EC5A31", "298FEF"];

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        DrawSetTransform(Size * 0.5f, 0, Vector2.One * (Math.Min(Size.X, Size.Y) / 106));
        DrawCircle(Vector2.Zero, 51, new Color("1B2A42"), true, -1, true);
        if (Level > 0)
        {
            for (int i = 0; i < Level; i++)
            {
                float x = (i - (Level - 1) / 2f) * 15;
                Vector2 center = new(x, -x * .45f);
                DrawCircle(center + new Vector2(0, 4), 26, new Color("9B5A12"), true, -1, true);
                DrawCircle(center, 26, Gold, true, -1, true);
                DrawCircle(center, 21, new Color("9B5A12"), false, 2, true);
                DrawString(Broadcast.Display, center + new Vector2(-15, 6), "PM", fontSize: 18, modulate: Broadcast.Ink);
            }
        }
        else if (Helmet)
        {
            Color paint = new(Paint[Index % Paint.Length]);
            DrawCircle(new(-6, -5), 34, paint, true, -1, true);
            DrawColoredPolygon([new(-39, -6), new(26, -9), new(42, 25), new(-12, 31), new(-34, 19)], paint);
            DrawColoredPolygon([new(-40, -3), new(27, -10), new(38, 16), new(-33, 19)], paint.Darkened(.29f));
            DrawColoredPolygon([new(-5, -15), new(28, -14), new(35, 6), new(4, 5), new(-10, -4)], Broadcast.Ink);
            DrawLine(new(2, -10), new(25, -9), new Color("8EC6E4"), 3, true);
            DrawCircle(new(-13, -8), 4, Broadcast.White);
            DrawLine(new(-30, 17), new(38, 15), Broadcast.White, 4, true);
        }
        else
        {
            for (int i = 0; i < 11; i++)
            {
                var d = Vector2.Up.Rotated(i * Mathf.Tau / 11);
                DrawLine(19 * d, (i % 2 == 0 ? 42 : 32) * d, i % 2 == 0 ? Gold : Broadcast.Red, 5, true);
            }
            DrawCircle(Vector2.Zero, 10, Gold);
        }
    }
}
