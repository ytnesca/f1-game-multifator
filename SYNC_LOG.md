# SYNC LOG — F1Sim 1950–2026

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
