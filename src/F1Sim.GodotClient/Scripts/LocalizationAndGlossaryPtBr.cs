using System;
using System.Collections.Generic;
using Godot;

namespace F1Sim.GodotClient.Scripts;

public enum UiLanguage : byte
{
    PtBr = 0,
    En = 1
}

public sealed record HistoricalChallengeSpec(
    string ChallengeId,
    int EraIndex,
    int TrackIndex,
    string TitlePtBr,
    string NarrativePtBr,
    float TargetLapSec);

public sealed record MicroTutorialSpec(
    string TutorialId,
    string TitlePtBr,
    string ObjectivePtBr,
    float DurationSec);

/// <summary>
/// Native PT-BR (+ EN toggle) Localization, Practical Garage Tooltips, Interactive Engineering Glossary,
/// Colorblind-Safe Palette (Okabe-Ito), Historical Challenges (1950–2026), and 60s Micro-Tutorials.
/// </summary>
public static class LocalizationAndGlossaryPtBr
{
    public static UiLanguage CurrentLanguage { get; set; } = UiLanguage.PtBr;
    public static bool ColorblindPaletteEnabled { get; set; }

    public static string Tr(string ptBr, string en) =>
        CurrentLanguage == UiLanguage.PtBr ? ptBr : en;

    /// <summary>
    /// Returns high-contrast thermally mapped color (Cold / Optimal / Hot / Critical) with Okabe-Ito colorblind safety.
    /// </summary>
    public static Color EvaluateThermalColor(float currentC, float optMinC, float optMaxC)
    {
        if (currentC < optMinC - 12f)
            return ColorblindPaletteEnabled ? new Color(0.34f, 0.71f, 0.91f) : new Color(0.24f, 0.65f, 1.0f);
        if (currentC <= optMaxC + 4f)
            return ColorblindPaletteEnabled ? new Color(0.00f, 0.62f, 0.45f) : new Color(0.18f, 0.90f, 0.44f);
        if (currentC <= optMaxC + 22f)
            return ColorblindPaletteEnabled ? new Color(0.90f, 0.62f, 0.00f) : new Color(0.98f, 0.76f, 0.16f);
        return ColorblindPaletteEnabled ? new Color(0.84f, 0.37f, 0.00f) : new Color(0.96f, 0.24f, 0.22f);
    }

    public static Color AccentPositive => ColorblindPaletteEnabled ? new Color(0.00f, 0.62f, 0.45f) : new Color(0.18f, 0.90f, 0.44f);
    public static Color AccentWarning => ColorblindPaletteEnabled ? new Color(0.90f, 0.62f, 0.00f) : new Color(0.98f, 0.76f, 0.16f);
    public static Color AccentAlert => ColorblindPaletteEnabled ? new Color(0.84f, 0.37f, 0.00f) : new Color(0.96f, 0.24f, 0.22f);

    public static string GetPracticalSetupTooltip(string paramKey) => paramKey switch
    {
        "front_wing_angle" => Tr(
            "Asa Dianteira: +Ângulo cola a frente na entrada de curva (reduz saídas de frente), mas tira 3–6 km/h de velocidade final na reta.",
            "Front Wing: +Angle plants the nose on turn-in (reduces understeer) at the cost of 3–6 km/h top speed."),
        "rear_wing_angle" => Tr(
            "Asa Traseira: +Ângulo estabiliza a traseira em curvas de alta e frenagens, porém aumenta o arrasto aerodinâmico nas retas.",
            "Rear Wing: +Angle stabilizes the rear in fast corners and braking, increasing straight-line drag."),
        "ride_height_front_mm" => Tr(
            "Altura Dianteira (mm): Mais baixa amplifica a sucção do assoalho, mas raspa a prancha nas zebras.",
            "Front Ride Height (mm): Lower increases underfloor suction, but risks bottoming the plank on kerbs."),
        "ride_height_rear_mm" => Tr(
            "Altura Traseira (mm): Crítica no efeito solo (1978 e 2022–2025)! Abaixo de ~35 mm em alta velocidade causa estol do difusor e porpoising.",
            "Rear Ride Height (mm): Critical in ground-effect eras! Setting below ~35 mm causes diffuser choke and porpoising."),
        "turbo_boost_bar" => Tr(
            "Pressão do Turbo (bar): 4,6 bar entrega ~1.280 cv explosivos acima de 7.600 RPM para classificação, mas consome combustível rápido e aquece o motor.",
            "Turbo Boost (bar): 4.6 bar unleashes ~1,280 hp above 7,600 RPM for qualifying, burning fuel rapidly."),
        "brake_bias_front" => Tr(
            "Balanço de Freio Dianteiro (%): Mais à frente evita rodar na entrada de curva; mais atrás ajuda a apontar o bico, mas pode travar as rodas traseiras.",
            "Front Brake Bias (%): Forward prevents rear spin on entry; rearward rotates the car quicker."),
        "final_drive_scale" => Tr(
            "Relação Final de Câmbio: Mais curta acelera forte em Monte Carlo; mais longa alcança 350+ km/h nas retas de Brianza.",
            "Final Drive Ratio: Shorter accelerates harder in Monte Carlo; taller reaches 350+ km/h at Brianza."),
        "spring_stiffness_scale" => Tr(
            "Rigidez de Molas: Molas firmes seguram a plataforma aerodinâmica; molas macias absorvem melhor zebras salsicha e chuva.",
            "Spring Stiffness: Stiffer springs stabilize aero ride height; softer springs absorb sausage kerbs and rain."),
        "diff_power_lock" => Tr(
            "Diferencial (Aceleração): Mais bloqueio traciona forte em linha reta, mas pode destracionar de vez na saída de curva lenta.",
            "Diff Power Lock: Higher lock boosts straight traction, but increases snap oversteer exiting slow hairpins."),
        "ers_mode" => Tr(
            "Mapa Híbrido ERS: Recarga poupa bateria; Ultrapassagem/Volta Rápida despeja potência elétrica máxima do MGU-K.",
            "ERS Hybrid Map: Recharge harvests battery; Overtake/Hotlap deploys peak MGU-K electric power."),
        "active_aero_z_balance" => Tr(
            "Balanço Modo Z (2026): Ajusta a carga dianteira com asas fechadas nas curvas sem afetar o Modo X aberto nas retas.",
            "2026 Mode Z Balance: Tunes front downforce in corners while keeping Mode X ultra-low drag on straights."),
        _ => Tr(
            "Ajuste mecânico fiel ao regulamento histórico da década selecionada.",
            "Mechanical setup parameter authentic to the selected historical regulation.")
    };

    public static readonly IReadOnlyList<(string TermPtBr, string ExplanationPtBr)> InteractiveGlossary = new List<(string, string)>
    {
        ("Pacejka Magic Formula", "Equação empírica não-linear que calcula aderência longitudinal (Fx), lateral (Fy) e torque auto-alinhante do volante (Mz) combinados numa elipse de atrito."),
        ("Efeito Solo & Estol (Venturi)", "Túneis sob o carro aceleram o ar criando sucção. Se as saias (1978) perderem contato na zebra ou o difusor encostar no chão, a sucção colapsa subitamente."),
        ("Porpoising (2022–2025)", "Oscilação vertical de 3 a 6 Hz em retas acima de 250 km/h causada por estol e recolamento cíclico do difusor quando a traseira está muito baixa."),
        ("Aerodinâmica Ativa Modo X / Z (2026)", "Substitui o DRS em 2026: Modo Z mantém asas dianteira e traseira fechadas nas curvas; Modo X abre ambas nas retas para mínimo arrasto."),
        ("Manual Override Mode — MOM (2026)", "Quando a menos de 1,0 s do carro à frente, mantém os 350 kW elétricos do MGU-K ativos até 337 km/h para facilitar ultrapassagens."),
        ("Ponto de Mordida (Bite Point)", "Faixa de 42% a 58% da embreagem manual na largada onde as placas transferem torque máximo sem destracionar nem acionar o anti-stall."),
        ("Trilho Seco via LUT (Clima)", "Conforme os 20 carros passam na chuva, os pneus drenam água da linha ideal formando um trilho mais aderente, enquanto fora da linha há aquaplanagem.")
    };

    public static readonly IReadOnlyList<HistoricalChallengeSpec> HistoricalChallenges = new List<HistoricalChallengeSpec>
    {
        new("chal_1955_brianza", 0, 0,
            "1955 — Domando os Pneus Diagonais em Brianza",
            "Sem asas e com motor dianteiro 52/48, contorne a Parabólica em leve contra-esterço cuidando dos freios a tambor.",
            116.5f),
        new("chal_1978_venturi", 3, 1,
            "1978 — A Revolução das Saias Venturi em Interlagos",
            "Mantenha as saias laterais seladas no S do Senna; atacar as zebras salsicha altas rompe o vácuo do assoalho!",
            82.5f),
        new("chal_1986_boost", 4, 0,
            "1986 — Volta de Classificação a 4,6 Bar (1.280 cv)",
            "Antecipe o acelerador antes do vértice para vencer o turbo lag do 1.5L Biturbo e segure a explosão de torque.",
            85.0f),
        new("chal_2004_screamer", 7, 1,
            "2004 — Sinfonia V10 a 19.200 RPM na Subida dos Boxes",
            "Explore os pneus sulcados e o pacote extremo de bargeboards do Maranello V10-04 no relevo real de Interlagos.",
            71.8f),
        new("chal_2026_active_xz", 11, 2,
            "2026 — Precisão Milimétrica Modo X/Z em Monte Carlo",
            "Alterne entre Modo Z nos guard-rails estreitos e Modo X + Manual Override 350 kW na saída do túnel.",
            73.2f)
    };

    public static readonly IReadOnlyList<MicroTutorialSpec> MicroTutorials60s = new List<MicroTutorialSpec>
    {
        new("tut_braking", "Micro-Tutorial 1 (60s): Frenagem Progressiva & Trail-Braking",
            " pise 100% na placa de 150 m aproveitando o downforce e alivie o pedal gradualmente ao virar o volante para não travar a roda interna.", 60f),
        new("tut_clutch", "Micro-Tutorial 2 (60s): Largada Manual no Ponto de Mordida",
            "Segure a barra de embreagem na zona verde (42%–58%) com giro a 65% enquanto as 5 luzes vermelhas acendem; solte progressivamente ao apagarem!", 60f),
        new("tut_pit_flags", "Micro-Tutorial 3 (60s): Limites de Pista, Bandeiras & Pit-Lane 80 km/h",
            "Mantenha ao menos 2 rodas dentro da linha branca (saídas por toque/aquaplanagem são isentas) e ative o limitador de 80 km/h na entrada dos boxes.", 60f)
    };
}
