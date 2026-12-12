# F1 Simulador Histórico & Moderno (1950–2026) — Arquitetura Zero-Allocation 120Hz/240Hz

Simulador realista multiplataforma de Fórmula 1 (**Windows x64**, **Linux x86_64** e **Android arm64-v8a / iOS**) construído em **Godot 4.3+ (.NET 8 / C# 12)** com núcleo físico 100% desacoplado (`F1SimCore.Physics`), **0 bytes alocados no Heap** durante o loop físico de 240 Hz, nomenclatura livre de direitos autorais (IP-Safe) + sistema aberto de Mods, 12 gerações históricas calibradas (1950–2026) e 3 circuitos em escala métrica real 1:1.

## Destaques Técnicos Auditados
- **Zero-Allocation 120 Hz / 240 Hz (`F1SimCore.Physics`)**: Exclusivamente `struct`, `Span<T>`, `[InlineArray]` (C# 12), `MathF` determinístico (x64 ↔ ARM64 sem `fast-math`) e `StaticReplayRingBuffer` fixo de `648.000` ticks (90 min = 7,78 MB fixos, `GC.GetAllocatedBytesForCurrentThread() == 0 bytes`).
- **Física Veicular Completa (Sem Arcade)**:
  - Suspensão raycast multi-ponto com cambagem dinâmica sob rolagem, anti-dive/anti-squat e elastômero progressivo anti-decolagem em zebras salsicha.
  - Pneus **Pacejka '96 Magic Formula** (`Fx`, `Fy`, `Mz` para Force Feedback) + modelo térmico de 2 camadas (superfície vs. carcaça) e 8 compostos históricos/modernos.
  - Aerodinâmica dinâmica por era (estol de saias deslizantes 1978, histerese de difusor Venturi + detector matemático de *porpoising* 2022–2025, DRS 2011–2025 e **Aerodinâmica Ativa Dupla Modo Z / Modo X + Manual Override 350 kW até 337 km/h em 2026**) + LUT climática 256x1 em shader unificado Vulkan 1.1 / OpenGL ES 3.2 (0 draw calls extras).
- **Adaptive Frame Governor com Histerese & SubViewport 3D Isolado**: Escala apenas o `SubViewport` 3D (65%–100% após 15 frames > 16,6 ms; restaura após 90 frames < 13,5 ms), mantendo o **HUD Dual PT-BR em 100% da resolução nativa**, incluindo perfil **Ultra-Leve 2 GB RAM (30 FPS / 65% / 1–6 carros)**.
- **Volta Fantasma Determinística (`.f1ghost`) com SHA-256 & QR Code 2D 100% Offline**: Compressão Brotli + RFC 9285 Base45 renderizada diretamente em matriz óptica 2D na interface para transferência tela-câmera sem servidor.

## Comandos Exatos de Testes e Build (PC Windows/Linux e Mobile Android APK/AAB)

```bash
# 1. Portão de Qualidade Etapa 1B (xUnit: 12 eras +-2% Vmax / +-3% frenagem 300-0m, Porpoising e 0 Bytes Heap)
dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release

# 2. Relatório completo de telemetria no terminal
dotnet run --project src/F1Sim.TelemetryCli/F1Sim.TelemetryCli.csproj -c Release

# 3. Pipeline completo automatizado (Bloqueia compilação se qualquer teste falhar!)
chmod +x build_all.sh
./build_all.sh

# 4. Exportação Android App Bundle (.AAB) para Google Play Store (requer Android Gradle habilitado):
# Em src/F1Sim.GodotClient/export_presets.cfg [preset.2.options]:
#   gradle_build/use_gradle_build=true
#   gradle_build/export_format=1
# E executar:
godot --headless --path src/F1Sim.GodotClient --export-release "Android" dist/android/F1Sim1950To2026.aab
```
