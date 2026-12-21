# SYNC LOG — F1Sim 1950–2026

## 2026-12-21 11:38 UTC — Lote 4 de 6 • Modelos PBR e seleção por época
- Codex em `feat/art-ui-codex`, base `8753656`. Alterações em `assets/`, `src/F1Sim.GodotClient/` e neste registro. Nenhuma alteração em física, serviços, temporadas, manifesto ou suíte compartilhada.
- Blender 5.3.1 em Linux x64, modo headless. `assets/blender_pipeline/` reúne `generate_f1_cars_glb.py`, `car_catalog.py`, `mesh_builder.py`, `monocoque.py`, `cockpit.py`, `wheels.py`, `aero.py`, `collection.py`, `generate_uv_templates.py`, `verify_car_glb_manifest.py` e o guia `README.md`. Os perfis paramétricos usam as dimensões do ano de referência e os dez pivôs do contrato. Asas vazias até 1967, halo vazio até 2017, DRS a partir de 2011 e dois flaps móveis em 2026.
- Arte em `assets/models_3d/f1/` e `assets/models_3d/collection_cars/`. São 12 bases visuais, quatro portões de 2008, 2022, 2025 e 2026, dez prêmios e quatro colecionáveis com faróis e lanternas emissivos. O LOD0 tem 41.258–55.208 triângulos e `_mobile.glb` tem 10.804–15.392. Os quatro guias em `assets/mod_templates/uv_{classic,grooved,modern,2026}.png` usam UV0 real de 1955, 2008, 2025 e 2026. UV1 é independente para AO. Para uma pintura precisa em outra variante, gerar o guia específico com `--glb` e `--output`.
- Integração em `F1Sim.GodotClient.csproj`, `Scripts/SimulationBootstrap.cs`, `Scripts/ProceduralCarMeshGenerator.cs` e `Scripts/Visual/{GlbAssetVehicleLoader,VehicleAppearance,VehiclePaint,DynamicTires,VehicleVisualChecks}.cs`. O cliente incorpora somente o LOD da plataforma e mantém suporte a mods locais. A resolução tenta o carro solicitado, o portão anual e a base visual, com fallback procedural. A cache do grid compartilha as malhas sem compartilhar a pintura ou o dano por instância. O chassi se ajusta às medidas da temporada e as rodas de 2017 ganham 305/405 mm.
- Integração de arte e física — preservar os identificadores canônicos de prêmio, os nós `tire_wheel_*`, `driver_number_badge`, `halo_center`, `rear_wing_flap`, `front_wing_flap` e os materiais `livery_primary`, `livery_secondary` e `livery_accent`. As bases visuais usam anos próprios, independentes da numeração de eras do solver. Nenhuma alteração de API requerida nos demais módulos.
- Auditoria — `verify_car_glb_manifest.py` aprovou 60/60 GLBs e 4/4 PNGs 4096² com zero falhas. Total de 77.414.086 bytes. Khronos glTF Validator aprovou os 60 GLBs sem erros ou avisos. `git lfs status` confirmou 64 objetos novos, com upload concluído 64/64.
- Validação — .NET 8, solução Release e cliente ExportRelease sem erros ou avisos. Suíte Release 197/197. Godot 4.3 .NET passou `--visual-test`, `--smoke-test` e `--ui-test` no projeto e nos pacotes extraídos Linux e Windows x64 via Wine. O teste visual libera os GLBs com QueueFree após a importação. Seis capturas em OpenGL no Linux. O editor registrou EditorSettings ao exportar sem janela, com saída 0. Os executáveis passaram sem erros do renderer.
- Distribuição — conferência byte a byte dos 30 GLBs corretos em cada uma das três DLLs distribuídas. O LOD móvel também passou no teste visual com o alvo Android no Godot Linux. APK ARM64 com assinatura e alinhamento verificados, sem dispositivo ARM64 para instalação. O PC Windows local não estava conectado.

## 2026-12-21 00:05 UTC — Lote 3 de 6 • Pneus, danos, GLB e materiais de pista
- Codex em `feat/art-ui-codex`, conforme redirecionamento do produtor, base `f9a4171`. Escopo limitado a `src/F1Sim.GodotClient/`, `assets/textures/tires/` e este registro. Sem mudanças em física, serviços, dados, contratos ou testes compartilhados.
- Pneus — `Scripts/ProceduralCarMeshGenerator.cs`, `Scripts/Visual/DynamicTires.cs`, `Shaders/DynamicTires.gdshader`, `Scripts/Ui/CarSelection.cs`, `Scripts/Ui/GarageTurntable.cs` e `F1Sim.GodotClient.csproj`. A banda acompanha o composto montado, inclusive no primeiro quadro após o serviço. Os papéis Hard/Medium/Soft da etapa definem as cores de C1–C5. A marca usa BrandAccentHex e a textura usa o alfa do PNG. Condição individual por desgaste, graining e blistering.
- Arte — `assets/textures/tires/generate_sidewalls.py` e os nove arquivos `sidewall_*.png` de Avon, Bridgestone, Continental, Dunlop, Englebert, Firestone, Goodyear, Michelin e Pirelli. Máscaras 512 × 512 com Barlow, embutidas na distribuição. `git lfs status` confirmou 9 objetos LFS e o envio das imagens completou 9/9.
- Danos e rede — `Scripts/SimulationBootstrap.cs`, `Scripts/Visual/CarDamageAndVfxController.cs` e `FailureSmoke.gdshader`. Asas completas, máscaras FL/FR/RL/RR, carbono, faíscas, fumaça do motor e dos freios, luz de abandono e boxes. `ApplyRemoteSnapshot` recebe estados autoritativos na thread principal, reserva o slot 0 para o jogador, ignora ticks antigos e não escreve no solver. `ClearRemoteVisuals` devolve os carros à simulação local.
- Modelos — `Scripts/Visual/GlbAssetVehicleLoader.cs`, `VehicleAppearance.cs`, `VehiclePaint.cs` e `FormulaDetails.cs`. Busca em user://assets, junto ao executável e na raiz do projeto em desenvolvimento. Preserva mods GLB legados. Importa um GLB autocontido via PagedAssetReader e GltfDocument, confere a hierarquia do manifesto e usa geometria procedural na ausência de modelo válido. Três canais de pintura, albedo do ZIP ativo, número do piloto, carbono e verniz. A pista e a garagem compartilham a apresentação.
- Pista — `Scripts/GodotTrackAndLutBuilder3D.cs` e `Shaders/TrackWeatherLutUnified.gdshader`. A textura RGB8 de 256 setores diferencia borracha e cobertura de água na linha e fora dela. Asfalto e zebras compartilham a LUT, sem reenviar dados idênticos.
- QA — `Scripts/Ui/SplashEntry.cs`, `Scripts/Ui/GameAppState.Progress.cs`, `Scripts/Visual/VehicleVisualChecks.cs` e `GlbTestFixture.cs`. O modo `--headless -- --visual-test` cria e remove GLBs e ZIP temporários. Verifica 9 marcas, sulcos, trios, troca real de pneu, danos locais e remotos, mod, GLB incompleto e secagem da linha. Medição de 0 bytes gerenciados na thread durante 480 quadros do controlador com reciclagem de partículas.
- Validação — Linux x64, SDK .NET 8.0.428 e Godot 4.3 .NET. `dotnet build F1Simulator1950To2026.sln -c Release --nologo` e build Release direto do cliente, ambos com 0 erros e 0 avisos. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release --nologo --no-build` passou 197/197. Mesma suíte no Linux com as DLLs de cada distribuição, 197/197 por plataforma. Testes visual, fumaça e interface aprovados no projeto, ELF Linux e EXE via Wine. Seis capturas reais com OpenGL. APK ARM64 verificado por apksigner e zipalign, sem dispositivo ARM64 disponível. O editor sem janela registrou EditorSettings ao sair da exportação com código 0.
- Integração — arte pode adicionar modelos nas variantes pc/mobile do manifesto e usar materiais livery_primary, livery_secondary, livery_accent e carbon. O transporte de rede continua externo. O pacote atual omite direção e impulso de impacto e máscara de freios, portanto a réplica estima esses efeitos pelas peças perdidas, dano agregado e sinal de falha. Para reprodução exata, o núcleo de rede precisará fornecer esses campos.

## 2026-12-20 18:45 UTC — Lote 2 de 6 • Telas 09 a 16 e lobby de 20 pilotos
- Codex em `feat/art-ui-claude` sobre `a5768c8`. Apenas o cliente Godot e este registro. Preservados física, serviços de domínio, dados, esquemas e testes compartilhados.
- Garagem — inspeção 3D rotacionável, pneus do ano e da etapa, fabricante, parâmetros térmicos e `BrakeTireDuctOpening01` de 0 a 100%. Seleções disponíveis na pista e nos boxes. Carros de coleção e exclusivos em Time Trial.
- Carreira — data de nascimento antes das demais escolhas, 17 atributos, dificuldade fixa no save, capacete progressivo, roupas, contratos, empresários, P&D, feed local, concessionária e oito componentes. A penalidade de grid persiste se o piloto sair sem salvar e é baixada ao classificar a prova. A retomada preserva estado dos carros, regras, clima, pneus, dutos e ordem de pit.
- Coleção e loja — troféus e dez carros-prêmio com elegibilidade por equipe e ano. CR$ da carreira e PM da loja separados. Capacetes, comemorações e veículos exclusivos com restrição competitiva. Recargas de teste pelo gateway sandbox, sem cobrança.
- Opções e sessão — assistências, controles, pacotes móveis, importação e restauração de mods ZIP, quatro etapas de preparação, bloqueio de chuva em pistas secas e lobby com validação de classe e de origem dos carros. A largada consulta a disponibilidade dos pacotes independentemente do percentual arredondado.
- Arquivos em `src/F1Sim.GodotClient/` (49 arquivos criados ou alterados)
- `Scripts/` — `DualHudAndModalsPtBr.Driving.cs`, `MultiSchemeInputAndCameraDirector.cs`, `SimulationBootstrap.Seasons.cs`, `SimulationBootstrap.Session.cs`, `SimulationBootstrap.cs`.
- `Scripts/Ui/` — `AssistPanel.cs`, `CarSelection.cs`, `CareerHub.Engineering.cs`, `CareerHub.Paddock.cs`, `CareerHub.cs`, `CharacterAndHelmetEditor.cs`, `CharacterCreationDobFirst.cs`, `DriverSelection.cs`, `GameAppState.Progress.cs`, `GameAppState.cs`, `GarageTurntable.cs`, `LocalModLibrary.cs`, `MainMenu.cs`, `MultiplayerLobby.cs`, `PackageProgress.cs`, `PauseMenu.cs`, `PilotPortrait.cs`, `PilotProfile.cs`, `PilotStudio.cs`, `PremiumStore.cs`, `RaceHud.cs`, `ScreenRouter.cs`, `SelectionPage.cs`, `SessionFields.cs`, `SessionStepWizard.cs`, `SettingsAndPackages.cs`, `SplashEntry.cs`, `StudioPage.cs`, `TeamSelection.cs`, `TrophyAndVehicleCollection.cs`, `TrophyPreview.cs`, `UiFlowCheck.Packages.cs`, `UiFlowCheck.Paddock.cs`, `UiFlowCheck.cs`, `VehicleCatalog.cs`.
- `ui/screens/` — `CarSelection.tscn`, `CareerHub.tscn`, `CharacterAndHelmetEditor.tscn`, `CharacterCreationDobFirst.tscn`, `MultiplayerLobby.tscn`, `PremiumStore.tscn`, `SessionStepWizard.tscn`, `SettingsAndPackages.tscn`, `TrophyAndVehicleCollection.tscn`.
- Validação em Linux — .NET 8.0.428, Godot 4.3 .NET. `dotnet build F1Simulator1950To2026.sln -c Release --nologo` e build Release direto do cliente com 0 erros e 0 avisos. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release --nologo --no-build` aprovou 197/197. A suíte em Linux também aprovou 197/197 com as DLLs de cada pacote Linux, Windows e Android.
- Cliente — `--smoke-test`, `--ui-test` e `--ui-test --mobile-packages` aprovados no projeto, ELF Linux x64 e EXE Windows x64 via Wine. A partir da abertura, 16 telas, lobby 20/20 sem Premium, 77 temporadas, 78 circuitos, três HUDs, mods, carreiras, recarga isolada e gravação/retomada. Capturas com OpenGL a 1440 × 810. Após uma falha intermitente de encerramento no Godot, o teste libera a cena e aguarda finalizadores antes de sair. As execuções finais terminaram normalmente.
- Distribuição — APK ARM64 verificado com `apksigner` (v1/v2/v3) e `zipalign`. Sem aparelho ARM64 para execução. Na saída do editor sem janela, Godot registrou uma condição de EditorSettings com código de processo 0. Exportações verificadas separadamente.
- Integração — Gemini precisa de infraestrutura real de transporte, pagamentos e CDN para operação online. Lobby e feed locais, fila modular simulada até 30 GB. Claude pode substituir os modelos procedurais por GLB. Codex deve prever migração dos snapshots de `user://paddock-v1.json` ao alterar o layout binário das estruturas da simulação.

## 2026-12-20 02:12 UTC — Lote 1 de 6 • Cliente Godot, telas 01 a 08 e HUD por temporada
- Responsável — Codex em `feat/art-ui-claude`, base `15a316a`. Alterações exclusivas em `src/F1Sim.GodotClient/` e neste registro. Preservados física, módulos, dados, esquemas, testes compartilhados e `TrackTouchOverlay.cs`.
- Integração — `F1Sim.GodotClient.csproj`, `project.godot`, `export_presets.cfg`, `Scripts/SimulationBootstrap{,.Seasons}.cs` e `Scripts/DualHudAndModalsPtBr{,.Driving}.cs`. O catálogo JSON embutido é extraído para `user://catalog/<MVID>/`. A corrida rápida usa a etapa, clima, equipes e piloto selecionados. O atalho `--smoke-test` preserva o acesso direto à simulação.
- Telas — Criação de `ui/screens/{SplashEntry,MainMenu,PauseMenu,SeasonSelection,TrackSelection,TeamSelection,DriverSelection}.tscn`, `ui/hud/RaceHud.tscn` e respectivos scripts C# em `Scripts/Ui/`. Tema `ui/themes/Broadcast.tres`, arte original `FormulaHero.svg`, fontes Barlow, licença OFL e metadados de importação. Apoio em `Scripts/Ui/{GameAppState,ScreenRouter,Broadcast,BroadcastBackdrop,MenuIcon,AssistPanel,SelectionPage,CircuitPreview,UiFlowCheck}.cs`.
- Validação — SDK .NET 8.0.428. `dotnet build F1Simulator1950To2026.sln -c Release --nologo` e compilação Release direta do cliente concluídas com 0 erros e 0 avisos. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release --nologo --no-build` aprovou 197/197. Mesma suíte em Linux com as DLLs extraídas de cada pacote, 197/197 por alvo. Git LFS íntegro.
- Godot 4.3 .NET — `--headless -- --smoke-test` e `--headless -- --ui-test` aprovados no projeto, no ELF Linux x64 e no EXE Windows x64 via Wine. O fluxo verifica 77 temporadas, 78 traçados e climas, seis ações do menu, créditos, pistas secas, perfil inválido, assistências, pedidos de pit e reinício em 1950, 2004 e 2026. Capturas reais via `-- --ui-test --capture` a 1440×810 e 1280×720 com OpenGL. APK ARM64 de teste assinado, verificado e alinhado, sem dispositivo ARM64 conectado. O editor em modo headless registrou uma condição de EditorSettings ao encerrar a importação e as exportações. Os processos terminaram com sucesso e os pacotes de PC passaram em execução.
- Dependências para Gemini — Manter os 8 projetos referenciados, os caminhos relativos de `data/`, `HistoricalSeasonRepository`, `OfficialCreditsMetadata` e os contratos de pacotes, sala e loja. Sala local e catálogo de consulta. Distribuição remota de arte, compras e servidor online ficam fora deste lote.
- Dependências para Claude — Preservar os IDs das cenas, a área segura e o tema sem foco de botões. `RaceHud` usa instrumentos analógicos até 1980, LED até 2008 e OLED desde 2009. `user://player.cfg` e `user://driving.cfg` guardam perfil e assistências. Rodar `--ui-test` após trocar telas e arte.
- Dependências para Codex — `PauseMenu` e `TryOrderPit` passam pela validação histórica e por `PitStopExecutionSystem.TryRequestStop`. A escala de asa 0,70–1,35 é convertida em delta por serviço. HUD lê `PitStop`, danos, motor e as quatro rodas incluindo `Graining01` e `Blistering01`, com cores distintas de fornecedor e composto.

## 2026-12-18 17:41 UTC — Fornecedores de pneus e comportamento térmico por chassi e eixo
- Testes — Base `f5c43b1`. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 174/174 casos (148 anteriores e 26 novos), além de quatro repetições completas. Variações intermitentes nos contadores de alocação de diferentes testes em paralelo levaram à execução sequencial pelo xUnit, sem modificar os 148 testes ou as tolerâncias. A 120 e 240 Hz foram medidos 0 bytes em duas sequências idênticas de 4.096 passos completos por frequência. Integração isolada com `feat/core-gemini` em `7ade4cd` passou em 191/191. `dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c Release` concluiu com 0 erros e 0 avisos. Fumaça aprovada no Linux e via Wine. APK ARM64 assinado e alinhado, sem aparelho conectado. No Linux, 174/174 testes passaram com cada DLL extraída (PC e Android). Perfil neutro idêntico à base nos 345.600 passos de roda, 17.280 passos completos e 240 amostras aerodinâmicas comparados.
- Dependências para Gemini — Use `SeasonProfiles.Formula(basis, year, team, upgrades)` para gerar o perfil. Os IDs de `TireSupplierType : byte` (0 a 9) são estáveis. O catálogo bruto mantém `Generic` com multiplicadores unitários. Preserve `TireSupplier`, `TireHeatGenerationScale` (0,80–1,22), `FrontRearThermalBias` (−0,35 a +0,35) e `TireCoolingDuctEfficiency` (0,82–1,18) nos perfis personalizados e `BrakeTireDuctOpening01` no setup. O hash físico inclui os parâmetros não neutros. Equipes são índices simulados, com referência térmica 1/0/1 na equipe 1. Em 2001–2006, índices ímpares usam Bridgestone e pares Michelin. Coeficientes e associações são estimativas.
- Dependências para Claude — Para o HUD e a garagem use `TireSupplierSpec.Get(era.TireSupplier).BrandAccentHex` (0xRRGGBB) separado da faixa do composto. Mostre `TireHeatGenerationScale` como geração de calor, `FrontRearThermalBias` positivo para dianteira e negativo para traseira e `TireCoolingDuctEfficiency` para dissipação. A abertura `GarageSetupStruct.BrakeTireDuctOpening01` vai de 0 a 1, neutra em 0,50. Abrir aumenta resfriamento e arrasto. Consulte `SurfaceTempC`, `CarcassTempC`, `Graining01` e `Blistering01` por roda. Nenhuma alteração no cliente visual.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/F1SimCore.Physics/Config/EraPhysicsConfig.cs`
  - Alterado — `src/F1SimCore.Physics/Config/SeasonProfiles.cs`
  - Alterado — `src/F1SimCore.Physics/Config/TireCompoundSpec.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/ZeroAllocVehicleSolvers.cs`
  - Criado — `tests/F1Sim.Tests/AssemblyInfo.cs`
  - Criado — `tests/F1Sim.Tests/TireSupplierAndChassisThermalTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 dbb4ba621dbd1d72c8617939fbdcc8164aced87b12cfcf6be0a601ddbd202c13 -->

## 2026-12-18 13:36 UTC — Pneus históricos de 1950 a 2026, trios C1–C5 e trocas nos boxes
- Testes — Base `97c9b17`. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 148/148 casos (115 anteriores e 33 novos). Integração isolada com `feat/core-gemini` em `7ade4cd` passou em 165/165. `dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c Release` concluiu com 0 erros e 0 avisos. Conferidos os 77 anos, 16 trocas em Brianza e os IDs 0–19. Após aquecimento, `GC.GetAllocatedBytesForCurrentThread()` mediu 0 bytes em 5.632 passos por frequência (120 e 240 Hz) com os 11 novos compostos, consultas e trios. Uma execução do teste anterior de parada a 240 Hz indicou 6.056 bytes, sem reprodução em três repetições completas, na execução final ou nas DLLs dos pacotes (35/35 testes em cada, em Linux x64). Testes de fumaça aprovados no Linux e no Windows via Wine. APK ARM64 assinado e alinhado, sem aparelho conectado.
- Dependências para Gemini — Gere `SeasonProfiles.Formula(basis, year, team, upgrades)` antes de montar o seletor com `AllowedTireCompounds`. Valide `PitStopOrderStruct.NextCompound` por `EraBakedConfig.AllowsCompound`. Em 1998–2008 o padrão legado `Grooved1998_2008` (2) continua aceito além das quatro opções da máscara. Em 2019–2026 o padrão segue `Soft` pela calibração. Para nomear o trio use `TireCompoundSpec.ResolvePirelliWeekendTriad(trackAbrasion01, out hard, out medium, out soft)`. Os cortes em 1/3 e 2/3 levam de C3/C4/C5 a C2/C3/C4 e C1/C2/C3. IDs 0–8 e JSON original preservados. As curvas novas são estimativas de simulação.
- Dependências para Claude — Em `ProceduralCarMeshGenerator.cs` substitua a comparação fixa com `Grooved1998_2008` por `TireCompoundSpec.Get(car.Setup.Compound).GrooveCount > 0` usando o pneu montado, inclusive após a troca. Os IDs 2, 9 e 10 têm quatro ranhuras. Use `IsWetWeather` para a banda de chuva e `SidewallColorHex` (0xRRGGBB) para a faixa. No trio de fim de semana aplique as cores de Hard, Medium e Soft conforme a função. Mantas dos secos desde 1985 até 90 °C, limitadas a 70 °C desde 2022 e ao mínimo da janela ideal. Chuva e GTI começam à temperatura ambiente. Seletor, HUD e malhas permanecem fora deste marco.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/F1SimCore.Physics/Config/EraPhysicsConfig.cs`
  - Alterado — `src/F1SimCore.Physics/Config/SeasonProfiles.cs`
  - Alterado — `src/F1SimCore.Physics/Config/TireCompoundSpec.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/PitStopExecutionSystem.cs`
  - Criado — `tests/F1Sim.Tests/HistoricalTireCompoundsTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 317518fbd690806cd3181f59436d61bccc5dce7d42c2d890559fc4af8010e5e7 -->

## 2026-12-18 12:31 UTC — Paradas na pista, reparo de asa, reabastecimento por temporada e degradação de pneus
- Testes — Base `cd3b43c`. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 115/115 casos (89 anteriores e 26 novos). Integração isolada com `feat/core-gemini` em `e779da1` passou em 132/132. `dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c Release` concluiu com 0 erros e 0 avisos. O teste de fumaça no Godot 4.3 passou. Após o aquecimento, `GC.GetAllocatedBytesForCurrentThread` mediu 0 bytes durante a visita completa a 120 Hz (7.521 passos) e 240 Hz (15.044), além de 0 bytes em 8.192 passos de pneu por frequência. Com semente 42, os serviços básicos de 1955, 1996 e 2026 duraram 29,446 s, 9,827 s e 2,752 s. Cobertura de Brianza, Monte Carlo, Interlagos e duas paradas em corredor sem cruzar a linha de chegada.
- Dependências para Gemini — Use o perfil anual para separar 2009 de 2010–13. `PitStopExecutionSystem.TryRequestStop` valida `PitStopOrderStruct.NextCompound` pela máscara de `EraBakedConfig` e enfileira uma ordem por carro. O alvo `RefuelTargetKg` é o total desejado, limitado ao tanque e usado apenas em 1994–2009. Para repetir a sessão preserve `VehiclePhysicsState.PitStop`, a semente, a ordem, o relógio e as condições de cada pneu. O desgaste total dispara o bit de furo no mesmo passo. O limite `TireCompoundSpec.CliffStart01` começa em 0,78.
- Dependências para Claude — Para o HUD leia `VehiclePhysicsState.PitStop` (`PitStopRuntimeState`) com `Phase` (None, EnteringLane, StoppingInBox, Servicing, ExitingLane), `Order`, `RemainingStationarySec`, `LastResult` e `PitStopsCompleted`. Exiba `LastResult.HadWheelGunDelay` e `HumanCrewErrorDelaySec`. Por roda use `Wear01`, `Graining01` (reversível na janela ideal) e `Blistering01` (até a troca). O limitador ativo no lado dos boxes antes da vaga solicita o serviço padrão. Para escolher outro composto ou ajuste, envie a ordem antes da entrada. `FrontWingAngleDelta` altera a escala de garagem entre 0,70 e 1,35. Sem vagas individuais no mapa, a trajetória é guiada, com vagas estimadas ao redor do meio e contatos isolados até a saída. Sem alterações no cliente visual.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/F1SimCore.Physics/Config/EraPhysicsConfig.cs`
  - Alterado — `src/F1SimCore.Physics/Config/TireCompoundSpec.cs`
  - Alterado — `src/F1SimCore.Physics/Contracts/Sprint3To5AndRoadmapContracts.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/DrivingAssists.cs`
  - Criado — `src/F1SimCore.Physics/Physics/PitStopExecutionSystem.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/VehicleContacts.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/ZeroAllocSimulationWorld.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/ZeroAllocVehicleSolvers.cs`
  - Criado — `tests/F1Sim.Tests/PitStopAndTireDegradationTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 ebd2a1449f82db9f2981acfff4fd1c5adc6b961422fff6a6a2ddfa392977a89c -->

## 2026-12-17 11:50 UTC — Danos localizados, aquecimento no vácuo e falhas por componente
- Testes — Base `37a67c9`. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 89/89 casos (68 anteriores e 21 novos). Integrações isoladas com Gemini em `701f073` e `74db920` passaram em 103/103 cada. A 120 e 240 Hz, `GC.GetAllocatedBytesForCurrentThread` mediu 0 bytes em 4.096 passos e 8.192 impactos por frequência. Mesma semente reproduziu dano, temperaturas e falhas bit a bit. A 216 km/h e 24 °C, seguir a 0,45 s com alinhamento 0,95 reduziu a potência do motor a combustão de 410 para 313 kW, recuperada em ar limpo. `dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c Release` concluiu com 0 avisos e 0 erros. Teste de fumaça aprovado no Linux e via Wine. APK ARM64 assinado e alinhado, sem teste em aparelho. Os 21 testes novos passaram em .NET 8 no Linux com as bibliotecas extraídas dos pacotes de PC e Android.
- Dependências para Gemini — Na Carreira, persista `VehiclePhysicsState.Components` (`ComponentHealthState` com desgaste de 0 novo a 1 crítico), `FailureSeed`, `CarId` e `FailureTick` (unidades de 1/240 s). Leia `ActiveFailureFlags`, `FailureSeverity01` e `IsRetiredDnf`. Para retomar uma sessão, preserve também `Damage` e `Powertrain`. O modo inicial `DamageMode` é `Simulation`. `Off` impede novos danos e desgaste físico, `Reduced` aplica 40% e os impulsos são mantidos. Temperaturas, desgaste e limites de ruptura são estimativas de engenharia.
- Dependências para Claude — Em `VehiclePhysicsState.Damage` (`VehicleDamageState`), observe mudanças em `DebrisBurstCounter` e consulte `FrontWingDetached`, `RearWingDetached`, `WheelDetachedMask`, `LastImpactLocalDir` e `LastImpactImpulseNs`. Bits 0–3 de rodas, furos e freios seguem FL, FR, RL, RR. Use `Components.ActiveFailureFlags` para fumaça e `Powertrain.CoolantTempC`, `OilTempC`, `IntakeAirTempC`, `ErsTempC`, `DirtyAirHeatFactor01`, `CoolingEfficiency01` e `ThermalPowerScale01` no HUD. Posicione muros por `SplineBakedPoint.BarrierOffsetLeftM` e `BarrierOffsetRightM` em ±RightVec, com escape estimado de 0,65 m urbano ou 5,5 m permanente além da zebra de 1,15 m. Malhas e interface permanecem sob sua responsabilidade.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/F1SimCore.Physics/Physics/VehicleContacts.cs`
  - Criado — `src/F1SimCore.Physics/Physics/VehicleDamageAndFailures.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/ZeroAllocSimulationWorld.cs`
  - Alterado — `src/F1SimCore.Physics/Physics/ZeroAllocVehicleSolvers.cs`
  - Alterado — `src/F1SimCore.Physics/Track/TrackSpline1To1.cs`
  - Criado — `tests/F1Sim.Tests/DamageThermalAndFailuresTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 04d9adab167bd94b22223eac316f74ba4d8ef1560f187159c66095fb6c6c859a -->

## 2026-12-15 13:13 UTC — Clima offline de Las Vegas, Phoenix e Baku
- Testes — Os três novos casos falharam com os dados antigos e passaram após a correção. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 68/68 casos. Cliente Godot .NET compilado em Release sem avisos ou erros. ApexLab passou em 38/38. No Godot, validei os oito campos de cada perfil, chuva, poças e secagem durante 60 segundos. Os outros 12 perfis foram preservados.
- Dependências para Gemini — Valores canônicos fornecidos pelo usuário para o perfil offline. Umidade e pico em mm/h são 26% e 8 em vegas, 24% e 9 em phoenix, 50% e 14 em baku. O arquivo central data/climates.json em 701f073 ainda contém os valores antigos e permanece sob responsabilidade do Gemini.
- Dependências para Claude — Sem mudanças na interface. A chuva continua habilitada nos três circuitos.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/Physics/ApexLab/data/climates.json`
  - Alterado — `tests/F1Sim.Tests/SeasonProfileTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 c30af282caaa7ce1516a5c557d0aa6ab1f88341b067af18751c3cede0c83d5aa -->

## 2026-12-15 12:54 UTC — Auditoria de clima, dez carros-prêmio e protocolo multi-IA
- Testes — Base 263e6dc. `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` passou em 65/65 casos (39 originais e 26 novos) e em 79/79 junto a 701f073. Parâmetros climáticos e consultas após a carga inicial alocaram 0 bytes. `dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c Release` terminou sem avisos ou erros. Em `tests/F1Sim.Tests/MultiIA/`, `go vet ./...` e `go test -count=1 ./...` passaram com 30 casos. ApexLab passou em 38/38. Jogo exportado verificado no Linux e via Wine. APK ARM64 assinado e alinhado, sem ensaio em aparelho físico.
- Dependências para Gemini — Use `WeatherTrackLutState.ApplyClimateParameters` para transmitir o clima e `CompetitionPolicy.CanClaimTeamGiftCar` para os dez registros `meritGiftCar`. Em 701f073 o serviço de troféus lista seis carros e só delega o W11. Os perfis embutidos corrigem as altitudes de Baku, Las Vegas, Phoenix, Miami, Albert Park e Zandvoort. Alinhar futuramente em `data/climates.json`.
- Dependências para Claude — Nos circuitos `losail` e `yas_marina`, mostre a condição seca resolvida pela física. Consulte os caminhos dos scripts, das cenas e dos shaders em `tests/F1Sim.Tests/MultiIA/README.md`.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Alterado — `src/F1SimCore.Physics/Streaming/CompetitionPolicy.cs`
  - Alterado — `src/F1SimCore.Physics/Weather/WeatherLutSystem.cs`
  - Alterado — `src/Physics/ApexLab/data/climates.json`
  - Alterado — `tests/F1Sim.Tests/MultiIA/README.md`
  - Alterado — `tests/F1Sim.Tests/MultiIA/cli_test.go`
  - Alterado — `tests/F1Sim.Tests/MultiIA/main.go`
  - Alterado — `tests/F1Sim.Tests/MultiIA/scope.go`
  - Alterado — `tests/F1Sim.Tests/SeasonProfileTests.cs`
  - Alterado — `tests/F1Sim.Tests/StreamingAndEconomyTests.cs`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 01adef106277f1fe937b529cc4bacefc10a571889a992c5353475705728b01cb -->

## 2026-12-12 — Bootstrap do Repositório e Contratos Iniciais
- **Origem copiada:** `F1Sim1950To2026-SourceAndData` (Godot .NET + `F1SimCore.Physics` + `F1Sim.Tests` + `data/`).
- **Arquivos criados:**
  - `ARCHITECTURE_CONTRACT.md`
  - `SYNC_LOG.md`
  - `schemas/physics_contract.json`
  - `schemas/economy_isolation_contract.json`
- **Branches publicadas:** `main` e `feat/physics-codex`.
- **Próximo passo ativo:** Codex Astra Ultra executar a refatoração de física, colisões dos 19 adversários, assistências opcionais, controles mobile multi-touch + barra analógica e testes automatizados na branch `feat/physics-codex`.

## 2026-12-14 — Física e controles em feat/physics-codex

- O núcleo .NET ganhou correções de estabilidade, tração dianteira, contatos de corpos rígidos, resposta da IA, assistências e leitura dos 77 perfis. A relação final de 1950–1957 passou de 3,52 para 4,35 para conservar o alvo de velocidade após a correção da cambagem.
- O cliente principal ganhou seleção de temporada, equipe e veículo, assistências no início e na pausa e comandos simultâneos por índice de toque. A barra analógica é opcional no celular.
- [Apex 77](src/Physics/ApexLab/) contém o projeto jogável em GDScript e os dados compartilhados. Os modelos anuais e climáticos são estimativas de engenharia.
- Em Linux com .NET 8.0.428 passaram 39 testes xUnit. O Godot 4.3 .NET validou os menus de assistências e os três toques com arraste em modo headless. No Apex 77 passaram 38 casos e a validação HTTPS local.
- O cache limita páginas de arquivos. O teste com 30 GiB usa dados esparsos ou virtuais. Ainda faltam medições com bibliotecas reais desse porte em hardware móvel. A auditoria de economia cobre contratos e regras locais. A entrega não inclui um servidor multijogador ou loja.

### Verificação gráfica e mapa de alterações

Em 14/12/2026, a execução do cliente exportado no Linux revelou que as faces da pista ficavam ocultas acima do piso. O eixo Z já era invertido durante a conversão para Godot. A malha agora preserva a ordem dos índices na pista e na colisão, com o traçado ideal voltado para a câmera. Testei a correção com o piloto em movimento. O modo de compatibilidade também passa a usar escala bilinear.

| ID | Comportamento | Arquivo e identificador | Verificação |
| --- | --- | --- | --- |
| FIS-01 | Aceleração e frenagem progressivas em reta, grama e água | [ZeroAllocSimulationWorld.cs](src/F1SimCore.Physics/Physics/ZeroAllocSimulationWorld.cs) · `StepSingleVehicleZeroAlloc`, [solvers](src/F1SimCore.Physics/Physics/ZeroAllocVehicleSolvers.cs) | `DirectionalStabilityTests` e testes originais |
| FIS-02 | 77 temporadas, equipe, P&D, Golf de tração dianteira | [SeasonProfiles.cs](src/F1SimCore.Physics/Config/SeasonProfiles.cs) · `Formula`, `TeamCount`, `GolfGti`. Os JSON em [seasons](src/Physics/ApexLab/data/seasons) são incorporados ao compilar a biblioteca. | `SeasonProfileTests` |
| FIS-03 | Água na pista, temperatura e passagem dos carros | [WeatherLutSystem.cs](src/F1SimCore.Physics/Weather/WeatherLutSystem.cs) · `ApplyCircuitClimate`, [climates.json](src/Physics/ApexLab/data/climates.json) | `SeasonProfileTests` |
| FIS-04 | Contatos no grid, dano e reação da IA | [VehicleContacts.cs](src/F1SimCore.Physics/Physics/VehicleContacts.cs) · `ResolveGrid`, `Restitution`, `Friction`. As caixas orientadas representam a carroceria inteira a 120 Hz. | `VehicleContactTests` |
| UI-01 | Assistências no início e na pausa | [DrivingAssists.cs](src/F1SimCore.Physics/Physics/DrivingAssists.cs) · `Apply`. [Menu](src/F1Sim.GodotClient/Scripts/DualHudAndModalsPtBr.Driving.cs) · `BuildDrivingMenus` e `user://driving.cfg` | `DrivingAssistsTests` e `CheckAssistNavigation` |
| UI-02 | Toques simultâneos e barra lateral | [TrackTouchInput.cs](src/F1SimCore.Physics/InputMobile/TrackTouchInput.cs) · `Press`, `Drag`, `Release`, `Layout`. [Overlay](src/F1Sim.GodotClient/Scripts/TrackTouchOverlay.cs) · `VerifyTouchOverlay` | `TouchInputTests`, arrastar enquanto troca marcha |
| VIS-01 | Asfalto, zebras e orientação de faces | [GodotTrackAndLutBuilder3D.cs](src/F1Sim.GodotClient/Scripts/GodotTrackAndLutBuilder3D.cs) · `AddIndexedSurface` e `BuildDynamicRacingLine3D` | Entrar em Brianza com a câmera do piloto |
| MEM-01 | Cache de páginas, orçamento e verificação de módulos | [PagedAssetReader.cs](src/F1SimCore.Physics/Streaming/PagedAssetReader.cs) · `PageBytes`, `CanStageModule`, `VerifyModule` | `StreamingAndEconomyTests` |
| ECO-01 | Critérios de admissão e segregação de tempos, estreia e W11 | [CompetitionPolicy.cs](src/F1SimCore.Physics/Streaming/CompetitionPolicy.cs) · `CanEnterOnline`, `TimeTrialPool`, `DebutSeason`, `CanClaimW11`. [Carreira local no Apex 77](src/Physics/ApexLab/docs/REGRAS.md) | `StreamingAndEconomyTests` e `test_rules.gd` |
| BUILD-01 | Plataformas e pacote móvel | [Presets do cliente](src/F1Sim.GodotClient/export_presets.cfg) · `binary_format/architecture`, `architectures/arm64-v8a`, `package/unique_name`. [Presets do Apex](src/Physics/ApexLab/export_presets.cfg) · `permissions/internet` para módulos HTTPS | Exportar, validar a assinatura e abrir o pacote |

### Reproduzir no cliente C#

Com Godot 4.3 .NET, .NET 8 e os modelos de exportação instalados, execute na raiz do repositório. Use o caminho do editor .NET em `GODOT_BIN`. Para Android, configure JDK 17, SDK e assinatura de teste localmente. Os salvos ficam no diretório de dados de cada jogo.

```bash
dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release
dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj
"$GODOT_BIN" --headless --path src/F1Sim.GodotClient --editor --import
"$GODOT_BIN" --headless --path src/F1Sim.GodotClient -- --smoke-test
mkdir -p dist/pc-linux dist/pc-windows dist/android
"$GODOT_BIN" --headless --path src/F1Sim.GodotClient --export-release "Linux Desktop" "$PWD/dist/pc-linux/F1Sim.x86_64"
"$GODOT_BIN" --headless --path src/F1Sim.GodotClient --export-release "Windows Desktop" "$PWD/dist/pc-windows/F1Sim.exe"
"$GODOT_BIN" --headless --path src/F1Sim.GodotClient --export-release Android "$PWD/dist/android/F1Sim.apk"
```

No computador, mantenha o executável, o PCK e o diretório de dados .NET juntos. Abra **Opções → Assistências de pilotagem**, depois selecione ano, veículo e equipe. Use **Aplicar e reiniciar** antes de **Ir para a pista**. Use Esc para conferir as mesmas assistências na pausa.


## 2026-12-14 13:12 UTC — Protocolo multi-IA para as três branches do F1Sim
- Testes — Passaram 22 casos de integração do protocolo, incluindo ponteiro Git LFS e restauração do patch, e 39 testes xUnit do jogo. Go vet e builds x64 passaram. Executei o kit no Linux e o EXE no Wine com Git para Windows. Testei a pasta de destino localmente, sem sincronização remota do Drive.
- Dependências para Gemini — Sem alteração no núcleo. Para gerar o registro em feat/core-gemini, use --codex e --claude. Os testes cobrem os limites de 1950 a 2026.
- Dependências para Claude — Sem alteração em assets ou UI. Em feat/art-ui-claude, use --codex e --gemini. A transferência de mídia depende das regras de atributos e dos objetos no Git LFS.
- Responsável — Codex Astra Ultra em `feat/physics-codex`
- Arquivos do marco
  - Criado — `tests/F1Sim.Tests/MultiIA/Iniciar.cmd`
  - Criado — `tests/F1Sim.Tests/MultiIA/README.md`
  - Criado — `tests/F1Sim.Tests/MultiIA/cli_test.go`
  - Criado — `tests/F1Sim.Tests/MultiIA/go.mod`
  - Criado — `tests/F1Sim.Tests/MultiIA/log.go`
  - Criado — `tests/F1Sim.Tests/MultiIA/main.go`
  - Criado — `tests/F1Sim.Tests/MultiIA/package.go`
  - Criado — `tests/F1Sim.Tests/MultiIA/package_test.go`
  - Criado — `tests/F1Sim.Tests/MultiIA/scope.go`
  - Atualizado — `SYNC_LOG.md`

<!-- multi-ia sha256 289c146b5d58e6057bb03bacad331ed28fbea9ce4a206f548eac00f6d15b4f82 -->


## 2026-12-15 11:55 UTC — FASE 0: Preparação da branch feat/core-gemini, Git LFS e 4 contratos faltantes em schemas/
- Testes — 39/39 testes xUnit do Codex aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`) e 6/6 contratos JSON em `schemas/` validados sintaticamente.
- Dependências para Claude — Destravada a produção em `feat/art-ui-claude` com `schemas/art_manifest.json` (hierarquia `.glb`, LODs PC Ultra 10–20 GB+ vs. Mobile ≤ 30 GB, UVs de mods, capacetes históricos e veículos) e `schemas/ui_screens.json` (16 telas obrigatórias, Menu Principal, Créditos exclusivos de Ruan Matheus Gleydson Correia de Moraes / Ruan Moraes e separação visual `CareerMoney` vs. `PremiumCurrency`).
- Dependências para Codex — Nenhuma quebra em `src/F1SimCore.Physics/` ou `tests/F1Sim.Tests/`; `schemas/modular_packages_schema.json` e `schemas/mods_manifest_schema.json` publicados alinhados a `PagedAssetReader` e `CompetitionPolicy`.
- Auditoria de ferramentas/MCPs — Repositório `https://github.com/ytnesca/f1-game-multifator.git` (`gh` + Git LFS 3.4.1), `.NET 8.0`, `Godot 4.3 Mono`, `gdrive` CLI (pasta `Aplicativos`) e acesso HTTP direto à API Jolpica-F1 (`https://api.jolpi.ca/ergast/f1/`) ativos e verificados. Sessão executada na VM Linux remota do Antigravity (sem MCP Desktop Remote Windows direto para `C:\Users\ytnes\F1-game-Multifato`; sincronização integral via branch remota `origin/feat/core-gemini` e Google Drive).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `.gitattributes`
  - Criado — `schemas/art_manifest.json`
  - Criado — `schemas/ui_screens.json`
  - Criado — `schemas/modular_packages_schema.json`
  - Criado — `schemas/mods_manifest_schema.json`
  - Alterado — `ARCHITECTURE_CONTRACT.md`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 12:00 UTC — FASE 1: Banco histórico real das 77 temporadas (1950–2026), calendários exatos e clima geográfico
- Testes — 43/43 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`, mantendo 100% dos 39 testes do Codex verdes + 4 testes de integridade histórica, rankings proporcionais, eliminação de anacronismos e meteorologia geográfica).
- Dependências para Claude — Disponibilizados `data/seasons/1950.json`..`2026.json` (77 temporadas com construtoras reais, distinção construtora vs. fornecedora de motor, cores hex, arquétipos 3D anuais e grid oficial de 11 equipes em 2026 incluindo Cadillac e Audi) e `data/calendars/1950.json`..`2026.json` (1.172 GPs reais, sem Interlagos em 1950 e sem Madrid em 2025) para alimentar as telas 05–08 e o pipeline de ativos 3D.
- Dependências para Codex — `HistoricalSeasonRepository` em `src/Core/HistoricalDatabaseService.cs` conectado diretamente a `PagedAssetReader`, `SeasonProfiles.Formula` e `WeatherTrackLutState` com `data/climates.json` cobrindo 78 circuitos históricos (+ aliases 1:1, bloqueio de chuva em Catar/Abu Dhabi e alta probabilidade em Interlagos).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `build/generate_f1_historical_db.py`
  - Criado — `data/seasons/1950.json` .. `data/seasons/2026.json` (77 arquivos)
  - Criado — `data/calendars/1950.json` .. `data/calendars/2026.json` (77 arquivos)
  - Criado — `data/climates.json`
  - Criado — `src/Core/F1Sim.Core.csproj`
  - Criado — `src/Core/HistoricalDatabaseService.cs`
  - Criado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `F1Simulator1950To2026.sln`
  - Alterado — `tests/F1Sim.Tests/F1Sim.Tests.csproj`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 12:02 UTC — FASE 2: Motor de Download Modular exclusivo Mobile e Wizard em etapas integrados ao PagedAssetReader
- Testes — 46/46 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`, 39 testes do Codex + 4 da Fase 1 + 3 testes completos da Fase 2 cobrindo teto 30 GB mobile, opção "Baixar jogo completo", 4 fluxos paralelos, preservação do Campeão Mundial/histórico do piloto e Wizard em etapas).
- Dependências para Claude — `MobileModularDownloadManager` e `ModularSessionStepWizard` prontos para vinculação nas telas 10 (`CharacterCreationDobFirst`), 12 (`CareerHub`), 14 (`SettingsAndPackages` com botão `"Baixar jogo completo"`) e 15 (`SessionStepWizard`).
- Dependências para Codex — Integração 100% nativa com `PagedAssetReader` (`MobileStorageBytes = 30_000_000_000`, `MobileBudgetBytes = 2 MiB`, `DesktopBudgetBytes = 8 MiB`, `CanStageModule`, `VerifyModule`) e `CompetitionPolicy.DebutSeason`, sem alterar uma linha de `src/F1SimCore.Physics/`.
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `src/ModularDownload/F1Sim.ModularDownload.csproj`
  - Criado — `src/ModularDownload/MobileModularDownloadEngine.cs`
  - Criado — `build/Tests/Fase2ModularDownloadTests.cs`
  - Alterado — `F1Simulator1950To2026.sln`
  - Alterado — `tests/F1Sim.Tests/F1Sim.Tests.csproj`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 12:06 UTC — FASE 3: Modo Carreira profundo (17 campos c/ Data de Nascimento 1º), papéis, empresários, P&D realista e economia salarial
- Testes — 49/49 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`, 39 testes do Codex + 4 Fase 1 + 3 Fase 2 + 3 testes integrados da Fase 3).
- Dependências para Claude — `PilotCreationBuilder` (17 campos iniciando obrigatoriamente pela Data de Nascimento), `DeepCareerSimulation` (papéis Titular, Testes e Reserva c/ pulo de temporada, entrevista técnica de Treinos Livres, sorteio do nº 1 e longevidade Barrichello ~20/30 temporadas) e `CareerLifeAndEconomyHub` (Editor Progressivo de Capacetes, Empresários a partir do 2º ano, vestuário, Rede Social estilo BitLife/Instagram + celulares e concessionária `CareerMoney` com Volkswagen Golf GTI) prontos para as telas 10, 11 e 12.
- Dependências para Codex — `DeepCareerSimulation` consome diretamente `DrivingAssists` (100% livres mesmo com dificuldade travada por save), `SeasonProfiles.GolfGti` (FWD) e `CompetitionPolicy` (`DebutSeason`, `ChampionUsesNumberOne`, `CanEnterOnline`, `TimeTrialPool`).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `src/EconomySocial/F1Sim.EconomySocial.csproj`
  - Criado — `src/EconomySocial/CareerSalaryEconomyAndSocialService.cs`
  - Criado — `src/Career/F1Sim.Career.csproj`
  - Criado — `src/Career/DeepCareerEngineService.cs`
  - Criado — `build/Tests/Fase3CareerAndSalaryEconomyTests.cs`
  - Alterado — `F1Simulator1950To2026.sln`
  - Alterado — `tests/F1Sim.Tests/F1Sim.Tests.csproj`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 12:09 UTC — FASE 4: Economia Dual isolada, Loja Ética Premium, Galeria de Troféus/W11, Mods 1-clique, Multiplayer-Ready 20p e Créditos Exclusivos
- Testes — 53/53 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`: 39 testes do Codex 100% preservados + 14 testes cobrindo Fases 1 a 4), 6/6 schemas JSON validados por `CreditsAndSchemaContractVerifier` e build `.NET 8` limpo nos 11 projetos da solução.
- Dependências para Claude — Prontos para ligação direta na UI (`feat/art-ui-claude`): `EthicalPremiumStoreService` (pacotes de recarga, capacetes históricos de Senna, Schumacher, Alonso, Hamilton, Räikkönen, Leclerc, Prost, Fangio, Lauda e Piquet, comemorações e selo `"Apenas Time Trial Exclusivo — Bloqueado no Multiplayer"`), `TrophiesAndTeamGiftCollectionService` (Tela 13), `ModManagerService` (importação `.zip` 1-clique na Tela 14), `SessionLobbyService` (lobby de 20 jogadores) e `OfficialCreditsMetadata` (Tela de Créditos exibindo exclusivamente **Ruan Matheus Gleydson Correia de Moraes (Ruan Moraes)** como Produtor).
- Dependências para Codex — Isolamento econômico auditado via reflexão sem qualquer rota de conversão entre `CareerMoneyWallet` e `PremiumCurrencyVault`, `SegregatedTimeTrialLeaderboardService` e `SessionLobbyService` acoplados diretamente a `CompetitionPolicy` (`CanEnterOnline`, `TimeTrialPool`, `CanClaimW11`), e `NetworkInputPacket` (12 bytes) / `RaceStateSnapshot` compatíveis com `DriverCommandStruct` e `VehiclePhysicsState` a 120 Hz.
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `src/StorePremium/F1Sim.StorePremium.csproj`
  - Criado — `src/StorePremium/DualEconomyAndEthicalStoreService.cs`
  - Criado — `src/TrophiesCollection/F1Sim.TrophiesCollection.csproj`
  - Criado — `src/TrophiesCollection/TrophiesAndTeamGiftCollectionService.cs`
  - Criado — `src/Mods/F1Sim.Mods.csproj`
  - Criado — `src/Mods/ModManagerService.cs`
  - Criado — `src/NetworkReady/F1Sim.NetworkReady.csproj`
  - Criado — `src/NetworkReady/MultiplayerContractsAndLobbyService.cs`
  - Criado — `src/Core/CreditsAndSchemaContractVerifier.cs`
  - Criado — `build/Tests/Fase4DualEconomyModsTrophiesAndNetworkTests.cs`
  - Criado — `build/verify_core_gemini_pipeline.sh`
  - Alterado — `F1Simulator1950To2026.sln`
  - Alterado — `tests/F1Sim.Tests/F1Sim.Tests.csproj`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 16:59 UTC — LOTE 1: Portabilidade Windows/Linux do gerador histórico, correção de acentos/typos em schemas e calibração climática/altimétrica real
- Testes — 53/53 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`), validando ausência de caminhos Linux hardcoded em `build/generate_f1_historical_db.py`, correções em `schemas/ui_screens.json` e `schemas/art_manifest.json` e calibração topográfica/meteorológica dos 15 circuitos do Lote 1.
- Dependências para Claude — Corrigidos `"Créditos Premium"` e acentuação pt-BR integral em `schemas/ui_screens.json` e `"present as empty locator"` em `schemas/art_manifest.json`.
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/MultiIA/`; `data/climates.json` e `data/calendars/*.json` calibrados com altitudes e tetos reais de chuva (`vegas`/`las_vegas`/`caesars_palace` 610 m <= 0.035, `phoenix` 331 m <= 0.035, `baku` -28 m <= 0.065, `miami` 2 m 0.28, `albert_park` 10 m 0.24, `zandvoort` 3 m 0.36, `marina_bay` 5 m, `imola` 37 m, `villeneuve` 15 m, `catalunya` 120 m, `hungaroring` 210 m, `red_bull_ring` 677 m, `americas` 161 m, `kyalami` 1500 m, `rodriguez` 2240 m, `losail`/`yas_marina` `rain_disabled: true`).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `build/generate_f1_historical_db.py`
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `schemas/ui_screens.json`
  - Alterado — `schemas/art_manifest.json`
  - Alterado — `src/Core/CreditsAndSchemaContractVerifier.cs`
  - Alterado — `data/climates.json`
  - Alterado — `data/calendars/1951.json` .. `data/calendars/2026.json`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 22:25 UTC — LOTE 2: Números anuais reais (0 duplicatas), fornecedores de motor (102 não-fábrica corrigidas), vitórias 1950–1957 sem placeholders e calendário oficial 2026 + target3DTrackAssetId
- Testes — 53/53 testes xUnit aprovados (`dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`), validando 0 duplicatas de `carNumber` nas 77 temporadas (ex.: 2022 Verstappen #1, Norris #4, Ricciardo #3; 2004 M. Schumacher #1, Barrichello #2, Alonso #8, Button #9, R. Schumacher #4, Massa #12), 0 equipes não-fábrica repetindo o próprio nome como `engineSupplier` (102 equipes corrigidas via F1DB), vitórias reais em 1950–1957 (sem `0` para campeões), 0 placeholders `"* Driver #*"` / `"*_reserve_*"` (197 removidos), calendário oficial FIA 2026 de 24 etapas (removido `"Bahrain Grand Prix in Malaysia"` / `sepang`, sincronizado `totalRounds: 24`) e `target3DTrackAssetId == circuitId` em todas as etapas dos 77 calendários mantendo `mapped3DTrackProfileId`.
- Dependências para Claude — `data/calendars/1950.json` .. `2026.json` agora expõem `target3DTrackAssetId` (`== circuitId`) ao lado de `mapped3DTrackProfileId` para mapear diretamente os circuitos 3D reais (`madring`, `bahrain`, `jeddah`, `interlagos`, `monza`, `monaco`, etc.), e `data/seasons/1950.json` .. `2026.json` trazem numeração anual fiel e `engineSupplier` corretos sem entidades HTML (`Lotus-Pratt & Whitney`).
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/MultiIA/`; `CalendarRoundDto` em `src/Core/HistoricalDatabaseService.cs` ganhou `Target3DTrackAssetId` compatível retroativamente com todos os 39 testes do Codex.
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `build/generate_f1_historical_db.py`
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `data/seasons/1950.json` .. `data/seasons/2026.json` (77 arquivos)
  - Alterado — `data/calendars/1950.json` .. `data/calendars/2026.json` (77 arquivos)
  - Atualizado — `SYNC_LOG.md`


## 2026-12-15 22:31 UTC — LOTE 3 (Fechamento `feat/core-gemini`): Paridade 10/10 dos carros-prêmio sem prefixo `gift_`, suíte xUnit ampliada e build Release limpo (0 avisos/erros)
- Testes — `dotnet build F1Simulator1950To2026.sln -c Release` aprovado nos 12 projetos com **0 Warning(s) e 0 Error(s)**; `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` aprovado com **53/53 testes verdes** (`Failed: 0, Skipped: 0`), cobrindo: 0 `carNumber` duplicados nas 77 temporadas, motores reais (2004/2022/2025 e 102 equipes não-fábrica corrigidas), `seasonWins > 0` exatos em 1950–1957, 0 `"Driver #"` / `"_reserve_"`, climas/altitudes calibrados (`vegas`/`phoenix`/`baku`/`miami`/`albert_park`/`zandvoort` + demais 9 circuitos), paridade 10/10 dos carros-prêmio em `data/seasons/*.json`, `schemas/art_manifest.json` e `OfficialConstructorGiftCatalog` (`meritGiftCar: null` sempre que `seasonYear <= modelOriginYear`), e ausência dos typos em `schemas/ui_screens.json` e `schemas/art_manifest.json`.
- Dependências para Claude — `schemas/art_manifest.json` (`team_merit_reward_vehicles`) agora lista os 10 veículos canônicos sem prefixo `gift_` (`alfa_158_1950`, `lotus_79_1978`, `mclaren_mp4_4_1988`, `williams_fw14b_1992`, `benetton_b195_1995`, `ferrari_f2004_2004`, `renault_r25_2005`, `brawn_bgp001_2009`, `mercedes_w11_2020`, `red_bull_rb19_2023`) com `required_constructor_id`, `model_origin_year`, `min_award_season` e `asset_path` padronizados para a Tela 13 (`TrophyGalleryAndCollection`).
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/MultiIA/`; `TrophiesAndTeamGiftCollectionService.OfficialConstructorGiftCatalog` expõe os 10 `ConstructorGiftCarSpec` alinhados a `CompetitionPolicy.CanClaimW11`, e todos os 39 testes do Codex seguem 100% verdes. Branch `feat/core-gemini` finalizada e sincronizada no bundle `f1-game-multifator-feat-core-gemini.bundle` em Google Drive (`Aplicativos`).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `build/generate_f1_historical_db.py`
  - Alterado — `schemas/art_manifest.json`
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `src/TrophiesCollection/TrophiesAndTeamGiftCollectionService.cs`
  - Alterado — `data/seasons/1950.json` .. `data/seasons/2026.json` (53 arquivos com `meritGiftCar` padronizado)
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `build/Tests/Fase4DualEconomyModsTrophiesAndNetworkTests.cs`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-17 13:20 UTC — Integração direta dos 5 contratos do Codex (`cd3b43c`) em `feat/core-gemini`: Carreira (pool/DNF), Clima (`ApplyClimateParameters`), 10 carros-prêmio (`CanClaimTeamGiftCar`), Snapshot Multiplayer e paridade Vegas/Phoenix/Baku
- Testes — `dotnet build F1Simulator1950To2026.sln -c Release` aprovado nos 12 projetos com **0 Warning(s) e 0 Error(s)**; `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` aprovado com **106/106 testes verdes** (`Failed: 0, Skipped: 0`: todos os 103 testes existentes 100% preservados + 3 novas suítes cobrindo as 5 integrações diretas).
- Dependências para Claude — `ReplicatedVehiclePose` (em `src/NetworkReady/MultiplayerContractsAndLobbyService.cs`) passa a replicar `CollisionDamage01`, `BrokenPartsFlags` (asa dianteira/traseira e 4 rodas soltas), `ActiveFailureFlags`, `IsRetiredDnf` e `DebrisBurstCounter` para sincronização visual/HUD/partículas no Multiplayer, e `CareerPowertrainPoolState` expõe desgaste dos 8 componentes, cotas anuais por era e punições de grid pendentes (`+10`/`+5`/`0`) para a Central do Modo Carreira (Tela 12).
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/`. Conectados diretamente aos novos contratos de `cd3b43c`: `WeatherTrackLutState.ApplyClimateParameters` (em `HistoricalSeasonRepository.SampleGeographicWeatherForGrandPrix` e `ApplyCircuitClimateToPhysics`), `CompetitionPolicy.CanClaimTeamGiftCar` (unificado para todos os 10 carros-prêmio em `TrophiesAndTeamGiftCollectionService`), `ComponentHealthState`/`VehicleDamageState`/`PowertrainRuntimeStruct`/`FailureSeed`/`FailureTick` (em `DeepCareerSimulation` + `CareerPowertrainPoolState`), e alinhamento exato de `vegas`/`las_vegas`/`caesars_palace`, `phoenix` e `baku` em `data/climates.json` e `build/generate_f1_historical_db.py` com `src/Physics/ApexLab/data/climates.json`.
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `src/Career/DeepCareerEngineService.cs`
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `src/TrophiesCollection/TrophiesAndTeamGiftCollectionService.cs`
  - Alterado — `src/NetworkReady/MultiplayerContractsAndLobbyService.cs`
  - Alterado — `data/climates.json`
  - Alterado — `build/generate_f1_historical_db.py`
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `build/Tests/Fase3CareerAndSalaryEconomyTests.cs`
  - Alterado — `build/Tests/Fase4DualEconomyModsTrophiesAndNetworkTests.cs`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-18 14:17 UTC — Integração dos 5 contratos de Pit Stop, Degradação Térmica e Marcas de Pneus 1950–2026 (`7ade4cd` / Codex `97c9b17`) em `feat/core-gemini`
- Testes — `dotnet build F1Simulator1950To2026.sln -c Release` aprovado nos 12 projetos com **0 Warning(s) e 0 Error(s)**; `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` aprovado com **136/136 testes verdes** (`Failed: 0, Skipped: 0`: todos os 132 testes existentes 100% preservados + 4 novas suítes validando: `TryBuildValidatedPitStopOrder` com reabastecimento permitido em `1994–2009` e bloqueado/zerado em `2010–2013`/`2014–2026` + rejeição de compostos ilegais; retomada de sessão na Carreira restaurando `PitStop`, `Compound`, `FuelLoadKg` e as 4 rodas `Wear01`/`FlatSpot01`/`Marbles01`/`Graining01`/`Blistering01`/`SurfaceTempC`/`CarcassTempC` + reset de `car.PitStop` em novo GP + `TryRequestCareerPitStop` determinístico; replicação de `PitStopPhase`, `ActiveTireCompound` e `PitStopsCompleted` em `RaceStateSnapshot`; e 995 construtores das 77 temporadas com `tireSupplier` canônico F1DB + perfil térmico dentro das faixas contratuais).
- Dependências para Claude — `schemas/art_manifest.json` (`tire_sidewall_brand_catalog`) e `schemas/physics_contract.json` (`tire_supplier_and_thermal_profile_contract`) documentam as 9 marcas canônicas de parede lateral (`Goodyear`, `Pirelli`, `Bridgestone`, `Michelin`, `Dunlop`, `Firestone`, `Englebert`, `Continental`, `Avon`) e o perfil térmico por construtor (`tireHeatGenerationScale` `[0.84..1.18]`, `frontRearThermalBias` `[-0.30..+0.30]`, `tireCoolingDuctEfficiency` `[0.88..1.12]`), alimentados diretamente por `data/seasons/1950.json`..`2026.json` para pintura fiel dos pneus 3D por equipe e temporada (ex.: McLaren 1988 = `Goodyear`; guerra de pneus 2004 `Bridgestone` vs. `Michelin`; 2007–2010 = `Bridgestone`; 2011–2026 = `Pirelli`). `ReplicatedVehiclePose` também expõe `PitStopPhase`, `ActiveTireCompound` e `PitStopsCompleted` para HUD/animações de pit lane no Multiplayer.
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/`, `tests/F1Sim.Tests/`, `data/calendars/` ou `data/climates.json`. Conectados diretamente aos novos contratos de `97c9b17`: `PitStopExecutionSystem.TryRequestStop` (em `DeepCareerSimulation.TryRequestCareerPitStop`), `PitStopRuntimeState`/`PitStopPhase`/`PitStopOrderStruct` e estado térmico/degradação de 4 rodas (`Graining01`/`Blistering01`/`Wear01`/`FlatSpot01`/`Marbles01`/`SurfaceTempC`/`CarcassTempC`) em `CareerPowertrainPoolState` e `HistoricalSeasonRepository.TryBuildValidatedPitStopOrder` usando `EraBakedConfig.AllowsCompound`.
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `src/Career/DeepCareerEngineService.cs`
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `src/NetworkReady/MultiplayerContractsAndLobbyService.cs`
  - Alterado — `schemas/physics_contract.json`
  - Alterado — `schemas/art_manifest.json`
  - Alterado — `build/generate_f1_historical_db.py`
  - Alterado — `data/seasons/1950.json` .. `data/seasons/2026.json` (77 arquivos)
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `build/Tests/Fase3CareerAndSalaryEconomyTests.cs`
  - Alterado — `build/Tests/Fase4DualEconomyModsTrophiesAndNetworkTests.cs`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-18 17:51 UTC — Ligação final C# com Codex (`f5c43b1` + `858f3aa`): `TireSupplierType`, perfil térmico real por construtor, seletor de compostos/trios C1–C5 e `TireSupplier` no snapshot Multiplayer
- Testes — Base integrada `aec1011` (`ed13c53` + `origin/feat/physics-codex` `858f3aa`). `dotnet build F1Simulator1950To2026.sln -c Release` aprovado nos 12 projetos com **0 Warning(s) e 0 Error(s)**; `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` aprovado com **196/196 testes verdes** (`Failed: 0, Skipped: 0`: todos os 174 testes do Codex + 22 testes `CoreGemini` 100% aprovados). Validados: `BuildAnnualProportionalCarConfig(1988, "mclaren") == Goodyear`, `(2004, "ferrari") == Bridgestone`, `(2004, "mclaren") == Michelin`, `(2025, "mclaren") == Pirelli`, preservação exata de `TireHeatGenerationScale`/`FrontRearThermalBias`/`TireCoolingDuctEfficiency` no `EraBakedConfig`, 7 compostos em `2016`, `GroovedSoft`/`GroovedHard` em `2004`, trio `ResolvePirelliWeekendTriad` em `2019–2026` (Silverstone `C1/C2/C3`, Interlagos `C2/C3/C4`, Mônaco `C3/C4/C5`), persistência de `BrakeTireDuctOpening01` na retomada da Carreira e replicação de `ReplicatedVehiclePose.TireSupplier` (`byte`) por `EraBakedConfig[]` e `SessionLobbyService`.
- Dependências para Claude — Menu de garagem e estrategista de corrida podem consumir diretamente `HistoricalSeasonRepository.GetSeasonTireAllocation(year, trackAbrasion01)` / `GetWeekendTireAllocation(year, circuitId)` / `GetAllowedTireCompoundsForSeason(...)` para listar os compostos permitidos da temporada (ex.: 7 em 2016, `GroovedSoft`/`GroovedHard` em 2004 e o trio `C1–C5` por abrasividade em 2019–2026) e ler `ReplicatedVehiclePose.TireSupplier` (`TireSupplierType`) em rede para pintar a marca visual correta (`TireSupplierSpec.Get(...)`) nos pneus 3D de cada adversário.
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/`. Conectados diretamente aos novos contratos de `f5c43b1` e `858f3aa`: `EraPhysicsConfig.TireSupplier` (`TireSupplierType`), `TireHeatGenerationScale`, `FrontRearThermalBias`, `TireCoolingDuctEfficiency`, `TireCompoundSpec.ResolvePirelliWeekendTriad` e `GarageSetupStruct.BrakeTireDuctOpening01` (preservado no snapshot de retomada da Carreira).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `src/NetworkReady/MultiplayerContractsAndLobbyService.cs`
  - Alterado — `src/Career/DeepCareerEngineService.cs`
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Alterado — `build/Tests/Fase3CareerAndSalaryEconomyTests.cs`
  - Alterado — `build/Tests/Fase4DualEconomyModsTrophiesAndNetworkTests.cs`
  - Atualizado — `SYNC_LOG.md`


## 2026-12-18 18:40 UTC — Biblioteca completa de 78/78 traçados 1:1 em `data/tracks/` (75 novos + 3 originais intactos), validador `build/validate_all_tracks.py` e teste C# `TrackSplineCompiler.Compile1To1`
- Testes — `python3 build/validate_all_tracks.py` aprovado em **78/78 circuitos únicos** (erro máximo de comprimento compilado = **0,0004%** dentro de `±1%`, **0 auto-interseções ilegais** em 77 traçados, viaduto figura-8 de `suzuka_1_1.json` validado com `|ΔY| = 6,74 m >= 5,5 m`, e todos os 21 circuitos urbanos acionando `BarrierOffset` estreito via `"Urbano"` em `profileCategoryPtBr`). `dotnet build F1Simulator1950To2026.sln -c Release` aprovado nos 12 projetos com **0 Warning(s) e 0 Error(s)**; `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release` aprovado com **197/197 testes verdes** (`Failed: 0, Skipped: 0`, incluindo `All78Tracks_CompileWithTrackSplineCompiler_MatchLengthWithin1Pct_AndZeroIllegalCrossings` passando cada um dos 78 arquivos por `TrackSplineCompiler.Compile1To1` e `BuildSeparatedCollisionAndVisualMeshes`).
- Dependências para Claude — Todos os **24/24 circuitos de 2026** (incluindo `madring_1_1.json` com La Monumental inclinada, `vegas_1_1.json`, `miami_1_1.json`, `jeddah_1_1.json`, `suzuka_1_1.json`, `spa_1_1.json` 98 m desnível, `americas_1_1.json` T1 41 m, `red_bull_ring_1_1.json` 65 m, `zandvoort_1_1.json` banking 18°) e todos os **54 clássicos históricos** (`nurburgring`, `hockenheimring`, `imola`, `kyalami`, `galvez`, `watkins_glen`, `ricard`, `sepang`, `estoril`, `jacarepagua`, `fuji`, `brands_hatch`, `adelaide`, `magny_cours`, `indianapolis`, `portimao`, `mugello`, `istanbul`, `avus`, `pescara`, etc.) estão prontos em `data/tracks/{circuitId}_1_1.json` para renderização 3D e minimapas, mantendo `brianza_1_1.json`, `interlagos_1_1.json` e `monte_carlo_1_1.json` 100% intactos. Use `HistoricalSeasonRepository.ResolveTrackDefinitionPath(circuitId)` para resolver qualquer um dos 78 IDs históricos.
- Dependências para Codex — Nenhuma alteração em `src/F1SimCore.Physics/`, `src/F1Sim.GodotClient/` ou `tests/F1Sim.Tests/`. Todos os 75 novos JSONs seguem estritamente `TrackDefinitionDto` (`widthM` em `[10..15]`, `controlNodes` entre 28 e 64 nós sem auto-interseção, `brakingZones`, `activeAeroZones` DRS/Modo-X e `pitLane` compatível com `PitStopExecutionSystem`).
- Responsável — Gemini Carbon High (Antigravity) em `feat/core-gemini`
- Arquivos do marco
  - Criado — `data/tracks/{circuitId}_1_1.json` (75 novos arquivos cobrindo 78/78 circuitos únicos com os 3 base intactos)
  - Criado — `build/generate_75_tracks_1_1.py`
  - Criado — `build/validate_all_tracks.py`
  - Alterado — `src/Core/HistoricalDatabaseService.cs`
  - Alterado — `build/Tests/Fase1HistoricalDatabaseTests.cs`
  - Atualizado — `SYNC_LOG.md`



