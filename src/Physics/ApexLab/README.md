# Apex 77

Projeto jogável de referência para comparar perfis, acertos, assistências e controles. Funciona de forma independente no Godot 4.7.2 padrão. O [cliente principal](../../F1Sim.GodotClient/) usa Godot 4.3 .NET. Os dois simuladores leem os mesmos 77 perfis anuais e dados climáticos, mas têm integradores distintos. Compare os resultados dentro de cada simulador.

## Como pilotar

1. Abra `project.godot` no Godot 4.7.2 e pressione F5 ou use o binário da plataforma.
2. Escolha pista, veículo, ano e clima. Clique em **Ir para a pista**. Em **Opções → Assistências de pilotagem**, experimente ativar todas antes de acelerar.
3. Use W/S para acelerar e frear, A/D para virar, E/Q para trocar de marcha, Shift para ERS e F para DRS ou X/Z. C muda a câmera, Esc pausa e R reposiciona. No celular, toque nos pedais e use a barra opcional em **Opções → Controles mobile**.

A corrida rápida tem 19 oponentes locais. O modo contra o relógio guarda recordes. O Golf de demonstração permite treinar. Para registrar tempo com ele, compre-o com o salário de dois GPs. Na carreira simplificada cada GP encerra uma temporada. O treino livre melhora o carro e o progresso de pesquisa é reiniciado ao término da temporada. O histórico, a coleção e os recordes ficam em `user://career-player.json`. As preferências ficam em `user://preferences.cfg`.

## Validação e exportação

Execute nesta pasta com o editor e os modelos de exportação da mesma versão. O ensaio HTTPS requer Python 3 e OpenSSL. O APK de teste exige JDK 17 e o SDK Android configurado no editor.

```sh
godot --headless --editor --import
godot --headless -- --qa
godot --headless -- --smoke
python3 tests/test_download.py
mkdir -p build
godot --headless --export-release Linux build/Apex77.x86_64
godot --headless --export-release Windows build/Apex77.exe
godot --headless --export-debug Android build/Apex77.apk
```

A suíte inclui duas voltas completas em Mônaco com a mesma IA e dois grids simulados com verificação de cada veículo em cada passo. Para entender a calibração e os limites dos ensaios, veja [Física](docs/FISICA.md) e [Carreira e memória](docs/REGRAS.md). As especificações do repositório ficam em [schemas](../../../schemas/). Os arquivos nesta pasta em `schemas/` detalham os parâmetros da implementação GDScript.

Dados anuais e climáticos são estimativas. Os circuitos aqui são aproximações. As regras de admissão e a classificação por categoria destinam-se a uma integração online futura. A versão atual roda localmente. As licenças do Godot e das fontes Barlow estão em `licenses/godot/` e `assets/OFL*.txt`.
