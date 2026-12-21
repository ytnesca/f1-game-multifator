# Modelos de veículos • Lote 4

O catálogo contém 12 bases visuais, quatro variantes anuais, dez carros-prêmio e quatro carros de coleção. Os desenhos são interpretações paramétricas originais em escala métrica. Os anos de referência das bases ficam em `car_catalog.py`. As medidas de cada monoposto vêm de `annualRegulationSpec` e da era física correspondente, que pode ter limites de anos diferentes dos períodos visuais.

## Usar a partir de um clone

Execute na raiz do repositório com Git LFS instalado. Faça o download dos binários antes de compilar. O projeto incorpora um conjunto de 30 carros por plataforma na DLL do cliente. Não depende de pastas externas ao lado do jogo exportado.

```powershell
git lfs pull
python -B assets/blender_pipeline/verify_car_glb_manifest.py
dotnet build F1Simulator1950To2026.sln -c Release --nologo
dotnet build src/F1Sim.GodotClient/F1Sim.GodotClient.csproj -c ExportRelease --nologo
dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release --nologo --no-build
```

Use o Godot 4.3 .NET com `--path src/F1Sim.GodotClient` e execute uma verificação por vez. Em um pacote de PC, execute o binário diretamente com os mesmos argumentos, sem a opção de caminho.

```powershell
.\F1Sim.exe --headless -- --visual-test
.\F1Sim.exe --headless -- --smoke-test
.\F1Sim.exe --headless -- --ui-test
```

## Regenerar os modelos e os guias

Use Blender 5.3.x, Python 3.10+ e Pillow 10+ para os PNGs. A auditoria requer apenas a biblioteca padrão do Python. A geração substitui os arquivos de saída. Para exportar um modelo por vez, acrescente `-- --only f1_2026_active_aero_xz --lod pc` ao comando do Blender. Os valores de `--lod` são `pc`, `mobile` e `both`.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --factory-startup --python-exit-code 2 --python assets/blender_pipeline/generate_f1_cars_glb.py
python -B assets/blender_pipeline/generate_uv_templates.py
python -B assets/blender_pipeline/verify_car_glb_manifest.py --json "$env:TEMP\auditoria-carros.json"
git lfs status
```

No Linux, use o executável `blender` da mesma versão. O gerador transforma as coordenadas de pista em coordenadas do Blender antes de exportar para glTF 2.0. O resultado tem +Y para cima, −Z para a frente e origem no centro de gravidade. A posição das rodas é relativa ao chassi. Os materiais com verniz usam `KHR_materials_clearcoat`.

## Ajustar a arte

| Arquivo | Responsabilidade |
| --- | --- |
| `car_catalog.py` | Caminhos do manifesto, dimensões, anos e larguras dos pneus |
| `monocoque.py` | Estrutura principal, suspensão, entradas de ar, assoalho e tratamentos por época |
| `cockpit.py`, `aero.py` | Pivôs, banco, direção, proteção do cockpit, halo, asas, DRS e aero ativa |
| `wheels.py`, `collection.py` | Pneus, aros, freios, carrocerias fechadas e luzes emissivas |
| `mesh_builder.py` | Seções paramétricas, ilhas UV0 e UV1 e margens entre ilhas |
| `generate_f1_cars_glb.py` | Paleta de estúdio, superfícies PBR e exportação em dois níveis |
| `generate_uv_templates.py` | Guias de pintura 4096 × 4096, em coordenadas UV0 do GLB |
| `verify_car_glb_manifest.py` | Verificação binária, hierarquia, articulações, dimensões, UVs e orçamentos |

Os 10 nós de `glb_hierarchy_standard` permanecem disponíveis para o jogo, inclusive as asas vazias antes de 1968 e o halo vazio antes de 2018. O pivô `rear_wing_flap` controla DRS e o elemento traseiro de 2026. O pivô `front_wing_flap` controla o elemento dianteiro de 2026. Os materiais `livery_primary`, `livery_secondary` e `livery_accent` recebem as cores da equipe ou a imagem do mod. A borracha dinâmica substitui apenas a camada `tire_wheel_*` dos monopostos.

## Pintar uma variante

Os quatro guias em `assets/mod_templates/` representam os modelos LOD0 de 1955, 2008, 2025 e 2026. As seis zonas seguem a ordem de `livery_uv_mod_templates.standardized_zones`, da esquerda para a direita e de cima para baixo. A faixa inferior é reservada para componentes sem pintura. Peças ausentes em uma época deixam áreas vazias. Desenhe em uma camada separada, oculte o guia e exporte o albedo da pintura. UV1 tem empacotamento independente para oclusão ambiente.

Para alinhar detalhes finos de outra carroceria ou do LOD móvel, gere o traçado exato da variante. As zonas são estáveis, mas as ilhas de cada peça podem variar com a topologia.

```powershell
python -B assets/blender_pipeline/generate_uv_templates.py --glb assets/models_3d/f1/2004/ferrari_f2004_reward_mobile.glb --output "$env:TEMP\guia-2004-mobile.png"
```

## Resolução no jogo

O cliente aceita substituições explícitas do usuário. A seleção normal em `GlbAssetVehicleLoader.ModelPaths` prioriza o veículo pedido, tenta a variante anual de 2008, 2022, 2025 ou 2026 e por último a base do período. Colecionáveis usam apenas o próprio caminho. Na falta de arquivo válido, o gerador procedural continua disponível. A montagem do grid compartilha malhas e mantém pintura, danos e posição independentes por carro.

O arquivo sem sufixo é o LOD0 de PC. O sufixo `_mobile.glb` seleciona o LOD móvel. A auditoria aceita de 35.000 a 75.000 triângulos no PC e de 10.000 a 18.000 no celular, confere a posição dos eixos, o envelope de largura e a integridade dos dois canais UV. O limite modular é lido do manifesto.
