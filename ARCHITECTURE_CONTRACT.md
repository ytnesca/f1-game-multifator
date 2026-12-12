# ARCHITECTURE CONTRACT — F1Sim 1950–2026 (PC & Mobile)

## 1. Identidade e Autoria
- **Produtor Exclusivo (Créditos):** Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)
- **Repositório:** `https://github.com/ytnesca/f1-game-multifator.git`
- **Stack:** Godot 4.3+ (.NET 8 / C#), Blender 5.x (`.glb` PBR), Git LFS.
- **Alvos:** PC (Windows/Linux — instalação integral, sem teto artificial de disco, 10–20 GB+) e Mobile (Android/iOS — Download Modular padrão + opção "Baixar jogo completo", teto absoluto de 30 GB no pior cenário).

## 2. Estrutura Atual e Propriedade por Modelo (Multi-IA)
- **Base existente:**
  - `F1Simulator1950To2026.sln`
  - `src/F1SimCore.Physics/` (núcleo físico C#)
  - `src/F1Sim.GodotClient/` (cliente Godot C#, cenas, HUD, input mobile)
  - `src/F1Sim.TelemetryCli/` (CLI de telemetria)
  - `data/` (`eras/`, `tracks/`, e expansão para `seasons/1950.json..2026.json`)
  - `tests/F1Sim.Tests/` (suíte xUnit/NUnit de validação)
- **Divisão de Branches e Pastas:**
  - `feat/core-gemini` (Gemini Carbon High / Antigravity): `/src/Core/`, `/src/Career/`, `/src/ModularDownload/`, `/src/EconomySocial/`, `/src/Mods/`, `/src/TrophiesCollection/`, `/src/StorePremium/`, `/src/NetworkReady/`, `/data/seasons/`, `/data/calendars/`, `/build/`
  - `feat/art-ui-claude` (Claude High / Google Flow / Blender): `/assets/`, `/ui/`, cenas e shaders visuais em `src/F1Sim.GodotClient/`
  - `feat/physics-codex` (Codex Astra Ultra): `src/F1SimCore.Physics/`, `/src/Physics/`, `/src/AI_Collision/`, `/src/Assists/`, `/src/InputMobile/`, `/src/Streaming/`, `tests/F1Sim.Tests/`

## 3. Contratos Obrigatórios em `schemas/`
- `schemas/physics_contract.json`: regras de estabilidade em reta/frenagem, colisões sólidas dos 19 adversários, suporte a 77 temporadas (1950–2026) e carros de rua (ex.: Volkswagen Golf GTI FWD), setup real, clima físico, assistências (F1 25/2009/2006) e multi-touch mobile + barra analógica.
- `schemas/economy_isolation_contract.json`: isolamento absoluto entre `CareerMoney` (salários) e `PremiumCurrency` (dinheiro real exclusivo), proibição de compra direta em dinheiro real ou conversão entre carteiras, bloqueio de veículos premium no Multiplayer Online e rankings segregados no Time Trial.
