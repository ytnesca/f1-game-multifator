using System;
using F1Sim.Career;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class CareerHub
{
    private int _answers;
    private int _correct;
    private FreePracticeTechnicalTopic _lastTopic;

    private void DrawComponents()
    {
        var pool = Driver.PowertrainPool;
        Heading($"Componentes   /   {Year}     •     Grid   +{pool.PendingNextRaceGridPenaltyPositions}",
            App.HasCareerSession ? "Retome e conclua a sessão antes de trocar peças." :
            "Unidades usadas / cota anual. A última coluna prevê a penalidade da próxima troca.");
        var components = pool.Components;
        var card = Card(_body);
        void Line(PowertrainPoolComponentKind kind, string label, float wear)
        {
            float level = Math.Clamp(wear, 0f, 1f);
            int quota = CareerPowertrainPoolState.GetAnnualFreeQuota(Year, kind);
            int used = pool.UnitsUsedThisSeason[kind];
            int penalty = used < quota ? 0 : used == quota && kind <= PowertrainPoolComponentKind.EnergyStoreBattery ? 10 : 5;
            var row = Broadcast.HBox(16);
            card.AddChild(row);
            row.AddChild(Flow(label, 22, Broadcast.White, true));
            Color accent = level >= 0.85f ? Broadcast.Red : level >= 0.6f ? new Color("FFB85C") : Broadcast.Green;
            var gauge = new ProgressBar
            {
                Name = "Wear" + kind, ShowPercentage = false, MinValue = 0, MaxValue = 1, Value = level,
                Step = 0.0001, SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new(190, 15)
            };
            gauge.AddThemeStyleboxOverride("background", Broadcast.Box(Broadcast.Line, 0, 5));
            gauge.AddThemeStyleboxOverride("fill", Broadcast.Box(accent, 0, 5));
            row.AddChild(gauge);
            var value = Broadcast.Text(level.ToString("0%", Locale), 21, accent, true);
            value.CustomMinimumSize = new(74, 0);
            row.AddChild(value);
            string limit = quota == int.MaxValue ? "livre" : quota.ToString(Locale);
            var quotaText = Broadcast.Text($"{used} / {limit}", 21, Broadcast.Muted);
            quotaText.CustomMinimumSize = new(112, 0);
            row.AddChild(quotaText);
            var replace = Act("Replace" + kind, $"Trocar   •   +{penalty}", () => Commit(() =>
            {
                var result = Driver.ReplacePowertrainComponent(kind);
                App.Record("replace", number: (int)kind);
                return $"{label}   /   Unidade {result.NewUnitNumberUsed}   /   +{result.GridPenaltyPositions} posições no grid.";
            }));
            replace.CustomMinimumSize = new(206, 50);
            replace.Disabled = !InSeason || App.HasCareerSession;
            if (penalty > 0) replace.AddThemeColorOverride("font_color", new Color("FFB85C"));
            row.AddChild(replace);
        }

        Line(PowertrainPoolComponentKind.Ice, "Motor a combustão", components.IceWear01);
        Line(PowertrainPoolComponentKind.Turbocharger, "Turbocompressor", components.TurboWear01);
        Line(PowertrainPoolComponentKind.MguK, "MGU-K", components.MguKWear01);
        Line(PowertrainPoolComponentKind.MguH, "MGU-H", components.MguHWear01);
        Line(PowertrainPoolComponentKind.EnergyStoreBattery, "Bateria", components.BatteryWear01);
        Line(PowertrainPoolComponentKind.Gearbox, "Câmbio", components.GearboxWear01);
        Line(PowertrainPoolComponentKind.Hydraulics, "Sistema hidráulico", components.HydraulicsWear01);
        Line(PowertrainPoolComponentKind.Radiator, "Radiador", components.RadiatorWear01);
    }

    private sealed record Exercise(string Sector, string Observation, string[] Answers, int Expected,
        FreePracticeTechnicalTopic Topic);

    private static readonly Exercise[] Practice =
    [
        new("01    /    Entrada de curva", "Você vira mais o volante, mas o carro abre a trajetória. O eixo dianteiro desliza antes do traseiro. Qual é o sintoma?",
            ["Subesterço", "Sobresterço", "Falha no câmbio"], 0, FreePracticeTechnicalTopic.Understeer),
        new("02    /    Saída de curva", "Ao acelerar, a traseira escapa e você precisa virar o volante no sentido oposto. O que deve relatar?",
            ["Subesterço", "Sobresterço", "Desgaste dos freios"], 1, FreePracticeTechnicalTopic.Oversteer),
        new("03    /    Reta dos boxes", "A temperatura da água sobe com a perda de líquido pelo radiador e a potência cai. O que a equipe deve investigar?",
            ["Ajuste da asa", "Balanço de freio", "Falha mecânica"], 2, FreePracticeTechnicalTopic.SpecificMechanicalFailure)
    ];

    private void DrawResearch()
    {
        Heading("Treino técnico   /   Pesquisa e desenvolvimento",
            $"Ganho de desempenho na temporada    +{Driver.CurrentSeasonRdPerformanceBonus.ToString("0.00%", Locale)}");
        if (!InSeason || App.HasCareerSession || Driver.CurrentRole == DriverContractRole.ReserveDriver)
        {
            _body.AddChild(Txt(App.HasCareerSession ? "Termine o GP salvo antes do treino." :
                "O treino exige um contrato ativo de titular ou de piloto de testes."));
            return;
        }

        bool test = Driver.CurrentRole == DriverContractRole.TestDriver;
        int rounds = App.Repository.GetCalendar(Year).Rounds.Count;
        if (!test && App.SeasonInterviews > Completed)
        {
            _body.AddChild(Txt("Diagnóstico desta etapa concluído. O próximo questionário abre após o GP."));
            return;
        }
        if ((test ? Driver.TestDriverProgramsCompletedThisSeason : Completed) >= rounds)
        {
            _body.AddChild(Txt("Programa da temporada concluído. Avance para o próximo ano na aba Minha temporada."));
            return;
        }

        var card = Card(_body);
        var line = Broadcast.HBox(10);
        card.AddChild(line);
        for (int i = 0; i < Practice.Length; i++)
            line.AddChild(new ColorRect
            {
                Color = i < _answers ? Broadcast.Green : i == _answers ? Broadcast.Red : Broadcast.Line,
                CustomMinimumSize = new(0, 6), SizeFlagsHorizontal = SizeFlags.ExpandFill
            });
        card.AddChild(Flow($"TREINOS LIVRES    /    {_answers} DE {Practice.Length} EXERCÍCIOS", 20, Broadcast.Muted, true));
        if (_answers == Practice.Length)
        {
            card.AddChild(Flow($"Entrevista técnica    /    {_correct} diagnósticos corretos", 28, Broadcast.White, true));
            card.AddChild(Txt("Qual área você recomenda priorizar no desenvolvimento do carro?"));
            string[] labels = ["Sobresterço", "Subesterço", "Instabilidade traseira", "Instabilidade dianteira", "Equilíbrio geral", "Falha mecânica"];
            var topic = new OptionButton { Name = "CareerTopic", FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new(0, 62) };
            foreach (string label in labels) topic.AddItem(label);
            topic.Selected = (int)_lastTopic;
            card.AddChild(topic);
            card.AddChild(Act("Report", "Enviar diagnóstico à engenharia", () => Commit(() =>
            {
                bool accurate = _correct == Practice.Length;
                var selected = (FreePracticeTechnicalTopic)topic.Selected;
                var result = Driver.CompleteFreePracticeTechnicalInterview((float)_answers / Practice.Length, selected, accurate);
                App.Record("interview", accurate ? "1" : "0", (int)selected);
                long balance = Economy.Wallet.Balance;
                if (test)
                {
                    Driver.CompleteTestDriverProgramSession((float)_correct / Practice.Length);
                    App.Record("program", number: _correct);
                }
                string gain = result.UpgradeGainPerformanceIndex.ToString("0.00%", Locale);
                string payment = test ? $"    •    +{Coins(Economy.Wallet.Balance - balance)}" : "";
                _answers = _correct = 0;
                return $"P&D   +{gain}    •    Posição estimada da equipe   P{result.EstimatedNewGridRank}{payment}";
            }), true));
            return;
        }

        var exercise = Practice[_answers];
        card.AddChild(Flow(exercise.Sector, 29, Broadcast.White, true));
        card.AddChild(Flow(exercise.Observation, 23, Broadcast.White));
        for (int i = 0; i < exercise.Answers.Length; i++)
        {
            int chosen = i;
            card.AddChild(Act("Answer" + chosen, exercise.Answers[chosen], () =>
            {
                bool right = chosen == exercise.Expected;
                if (right) _correct++;
                _lastTopic = exercise.Topic;
                _answers++;
                Rebuild();
                Status.Text = (right ? "Correto" : "Diagnóstico esperado") + "    •    " + exercise.Answers[exercise.Expected];
            }));
        }
    }
}
