using System;
using System.Globalization;
using F1Sim.Career;
using F1SimCore.Physics.Streaming;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public partial class CharacterCreationDobFirst : PilotStudio
{
    protected override string Title => "Criar piloto";
    private int _step;
    private bool _features;
    private CareerDifficultyLevel _difficulty = CareerDifficultyLevel.Medium;
    private DriverContractRole _role;

    protected override void Build()
    {
        switch (_step)
        {
            case 0: Birth(); break;
            case 1: Appearance(); break;
            case 2: Rules(); break;
        }
    }

    protected override void Back()
    {
        if (_step == 0) { base.Back(); return; }
        _step--;
        Rebuild();
    }

    private void Birth()
    {
        var row = Row(Body);
        row.CustomMinimumSize = new(0, 456);
        var intro = Card(row, .86f);
        intro.AddChild(Txt("CARREIRA    /    01 DE 03", 20, Broadcast.Red, true));
        var dates = Txt("1950 – 2026", 66, Broadcast.White, true);
        dates.AddThemeFontOverride("font", Broadcast.Display);
        intro.AddChild(dates);
        intro.AddChild(new PilotPortrait { Pilot = Draft, Helmet = true });
        var form = Card(row, 1.34f);
        form.AddChild(Txt("Data de nascimento", 42, Broadcast.White, true));
        form.AddChild(Txt("O ano de estreia será sorteado entre os 18 e os 23 anos, dentro das 77 temporadas disponíveis.", 25, Broadcast.Muted));
        var entry = Entry("BirthDate", Draft.BirthDate == default ? "" : Draft.BirthDate.ToString("dd/MM/yyyy", Br), 10);
        entry.PlaceholderText = "DD/MM/AAAA";
        Cell(form, "Dia, mês e ano", entry);
        form.AddChild(Txt("Use uma data válida de 1927 a 2008. Você também pode digitar apenas os oito números.", 21, Broadcast.Muted));
        var feedback = Txt("", 21, Broadcast.Red, true);
        form.AddChild(feedback);
        void Confirm()
        {
            string[] formats = ["dd/MM/yyyy", "ddMMyyyy", "yyyy-MM-dd"];
            if (!DateOnly.TryParseExact(entry.Text.Trim(), formats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date) || CompetitionPolicy.DebutSeason(date, 0) == null)
            {
                feedback.Text = "Data inválida. Confira o dia e o mês e use um ano entre 1927 e 2008.";
                return;
            }
            if (date != Draft.BirthDate) Draft.DebutDraw = GD.Randi();
            Draft.BirthDate = date;
            var builder = new PilotCreationBuilder(App.Downloads);
            builder.Step1SubmitBirthDate(date, Draft.DebutDraw);
            _step = 1;
            Rebuild();
        }
        entry.TextSubmitted += _ => Confirm();
        form.AddChild(Btn("ConfirmBirth", "Continuar", Confirm, true));
    }

    private void Appearance()
    {
        var tabs = Row(Body);
        tabs.AddChild(Btn("Identity", "Identidade", () => { _features = false; Rebuild(); }, !_features));
        tabs.AddChild(Btn("Features", "Aparência", () => { _features = true; Rebuild(); }, _features));
        var form = Layout("02    /    Perfil do piloto");
        if (_features) Features(form);
        else Identity(form, false);
        Body.AddChild(Btn("ContinueProfile", "Capacete e dificuldade", () =>
        {
            if (!HasName()) return;
            _step = 2;
            Rebuild();
        }, true));
    }

    private void Rules()
    {
        var column = Layout("03    /    Escolhas da carreira", true);
        SelectField(column, "HelmetPreset", "Pintura inicial", ["Velocidade", "Horizonte", "Aurora"],
            Draft.CustomHelmetPreset, preset =>
            {
                Draft.CustomHelmetPreset = preset;
                Draft.Palette = preset switch
                {
                    "Horizonte" => ["265EE0", "6EE2FF", "E7F5FF"],
                    "Aurora" => ["682BA7", "FFD621", "FF9F2E"],
                    _ => ["E91B3A", "F8FAFF", "182338"]
                };
            });
        var row = Row(column);
        Pick(row, "Difficulty", "Dificuldade", ["Fácil", "Médio", "Difícil"], (int)_difficulty, i => _difficulty = (CareerDifficultyLevel)i);
        Pick(row, "ContractRole", "Papel de estreia", ["Titular", "Testes", "Reserva"], (int)_role, i => _role = (DriverContractRole)i);
        column.AddChild(Txt("A dificuldade fica travada permanentemente neste save.", 23, new Color("FFBE64"), true));
        column.AddChild(Txt("Você pode mudar todas as assistências de pilotagem a qualquer momento, inclusive na pausa.", 22, Broadcast.Muted));
        if (App.Career != null)
            column.AddChild(Txt("Ao confirmar, você substituirá a carreira atual.", 23, Broadcast.Red, true));
        column.AddChild(Btn("CreateCareer", App.Career == null ? "Iniciar carreira" : "Substituir carreira e iniciar", () =>
        {
            App.CreateCareer(Draft, _difficulty, _role);
            Go("CareerHub");
        }, true));
    }
}
