# ARCHITECTURE CONTRACT — F1Sim 1950–2026 (PC & Mobile)

## 1. Identidade, Autoria e Ambientes Oficiais
- **Produtor Exclusivo (Créditos):** Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)
- **Repositório Remoto (Git + Git LFS):** `https://github.com/ytnesca/f1-game-multifator.git`
- **Repositório Local de Referência (Windows):** `C:\Users\ytnes\F1-game-Multifato`
- **Diretório Google Drive de Distribuição:** `F:\Meu Drive\Aplicativos` (sincronizado com a pasta `Aplicativos` no Google Drive)
- **Stack:** Godot 4.3+ (.NET 8 / C#), Bibliotecas C# 12 puras e determinísticas, Blender 5.x (`.glb` PBR), Git LFS (`.gitattributes`).
- **Alvos:**
  - **PC (Windows/Linux):** Instalação integral sem teto artificial de disco (`10–20 GB+` para as 77 temporadas), com streaming paginado em RAM (`PagedAssetReader`).
  - **Mobile (Android/iOS):** **Download Modular** por padrão + opção **"Baixar jogo completo"** (uso 100% offline nos modos solo), respeitando o teto absoluto de **30 GB** (`30.000.000.000` bytes) no pior cenário.

## 2. Convivência de Projetos e Propriedade por Modelo (Protocolo Multi-IA)
- **Solução e Projetos Base Existentes (Preservados 100% Verdes):**
  - `F1Simulator1950To2026.sln` — Solução central .NET 8 integrando o núcleo físico e os módulos de domínio.
  - `src/F1SimCore.Physics/` — Núcleo físico determinístico 120Hz/240Hz, colisões sólidas de 20 carros (`VehicleContacts.cs`), assistências F1 25/2009/2006 (`DrivingAssists.cs`), input mobile multi-touch (`TrackTouchInput.cs`), perfis base (`SeasonProfiles.cs`), clima LUT (`WeatherLutSystem.cs`), streaming LRU (`PagedAssetReader.cs`) e política competitiva (`CompetitionPolicy.cs`).
  - `src/F1Sim.GodotClient/` — Cliente Godot 4.3 C# (cenas 3D, pistas 1:1, overlay multi-touch `TrackTouchOverlay.cs`, menus e HUD).
  - `src/F1Sim.TelemetryCli/` — Benchmark CLI e localizador de dados.
  - `src/Physics/ApexLab/` — Laboratório complementar GDScript (`Apex 77`).
  - `tests/F1Sim.Tests/` — Suíte xUnit automatizada (39 testes base do Codex + suítes de validação das Fases 1–4) e utilitário `tests/F1Sim.Tests/MultiIA/`.
- **Divisão Estrita de Branches e Pastas Exclusivas:**
  - `feat/core-gemini` (**Gemini Carbon High / Antigravity**): `/src/Core/`, `/src/Career/`, `/src/ModularDownload/`, `/src/EconomySocial/`, `/src/Mods/`, `/src/TrophiesCollection/`, `/src/StorePremium/`, `/src/NetworkReady/`, `/data/seasons/`, `/data/calendars/`, `/data/climates.json`, `/schemas/`, `/build/`, `.gitattributes` e `SYNC_LOG.md` (com conexões estritamente aditivas e compatíveis em `F1Simulator1950To2026.sln` / testes mantendo 100% dos 39 testes do Codex verdes).
  - `feat/art-ui-claude` (**Claude High / Google Flow / Blender**): `/assets/`, `/ui/`, cenas, temas e shaders visuais em `src/F1Sim.GodotClient/`.
  - `feat/physics-codex` (**Codex Astra Ultra**): `src/F1SimCore.Physics/`, `/src/Physics/`, `/src/AI_Collision/`, `/src/Assists/`, `/src/InputMobile/`, `/src/Streaming/`, `tests/F1Sim.Tests/`.

## 3. Contratos Obrigatórios em `schemas/`
- `schemas/physics_contract.json`: estabilidade em reta/frenagem/grama/aquaplanagem, colisões sólidas dos 19 adversários, 77 temporadas (1950–2026), carros de rua (ex.: Volkswagen Golf GTI FWD), setup real, clima físico, assistências (F1 25/2009/2006) e multi-touch mobile + barra analógica.
- `schemas/economy_isolation_contract.json`: isolamento absoluto entre `CareerMoney` (salários/patrocínios) e `PremiumCurrency` (dinheiro real exclusivo via pacotes), proibição de compra direta de itens em dinheiro real ou conversão entre carteiras, bloqueio de veículos premium no Multiplayer Online e rankings segregados no Time Trial.
- `schemas/art_manifest.json`: hierarquia padronizada `.glb` PBR, orçamentos LOD/texturas PC Ultra (`10–20 GB+`) vs. Mobile Modular (`<= 30 GB`), templates UV para mods de *livery*, catálogo de capacetes históricos de lendas e veículos de coleção/exclusivos.
- `schemas/ui_screens.json`: mapeamento das 16 telas obrigatórias, Menu Principal (`Jogar / Multiplayer / Opções / Troféus e premiações / Loja / Créditos`), créditos exclusivos para **Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)**, Wizard em etapas com download paralelo e distinção visual `CareerMoney` vs. `PremiumCurrency`.
- `schemas/modular_packages_schema.json`: manifesto de pacotes modulares por temporada/circuito com URL HTTPS, tamanho exato em bytes, hash SHA-256, grafo de dependências, 4 gatilhos de download paralelo e política de remoção segura preservando histórico do piloto e Campeão Mundial.
- `schemas/mods_manifest_schema.json`: especificação de pacotes `.zip` 1-clique não destrutivos para substituição de nomes de equipes, logotipos, pinturas (*liveries*), marcas e patrocinadores históricos.
