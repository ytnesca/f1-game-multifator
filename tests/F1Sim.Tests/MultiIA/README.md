# Protocolo multi-IA do F1Sim

Use esta ferramenta na sua cópia Git do [F1Sim](https://github.com/ytnesca/f1-game-multifator/tree/feat/physics-codex). Ela mostra os acordos da equipe, confere a propriedade dos arquivos preparados para o commit e registra o resultado dos testes e as dependências de cada marco.

## Primeiro uso

Você precisa do Git 2.42 ou superior no PATH e de uma cópia com histórico, `ARCHITECTURE_CONTRACT.md` e `SYNC_LOG.md` na raiz. Instale o Git LFS para trabalhar com mídia rastreada por LFS. Os executáveis x64 do ZIP funcionam sem instalar Go ou .NET. Extraia o ZIP fora da pasta do jogo.

| Sistema | Como começar |
| --- | --- |
| Windows | Abra `Iniciar.cmd`, cole o caminho da pasta do repositório e pressione Enter. No PowerShell, use `.\multi-ia.exe abrir` na pasta extraída. |
| Linux | Na pasta extraída, execute `chmod +x multi-ia` e depois `./multi-ia abrir`. Informe o caminho da cópia Git. |

Se precisar de uma nova cópia para o Codex, use `git clone --branch feat/physics-codex https://github.com/ytnesca/f1-game-multifator.git`. Uma pasta extraída do ZIP de fontes do GitHub não contém o histórico Git.

## Antes de editar

Abra a branch da sua equipe e rode `multi-ia iniciar` de dentro da cópia Git. Leia integralmente os dois documentos exibidos. Confira o nome da branch, os caminhos permitidos e as pendências do marco anterior. Cada equipe deve usar seu próprio checkout. Combine as mudanças de interfaces através do registro. O utilitário não troca de branch, não altera a configuração do Git e não instala hooks.

| Equipe e branch | Pastas exclusivas | Dependências a informar |
| --- | --- | --- |
| Gemini Carbon High (Antigravity) · `feat/core-gemini` | `src/Core/`, `src/Career/`, `src/ModularDownload/`, `src/EconomySocial/`, `src/Mods/`, `src/TrophiesCollection/`, `src/StorePremium/`, `src/NetworkReady/`, `data/seasons/`, `data/calendars/`, `build/`, `schemas/` | `--claude` e `--codex` |
| Claude High (Google Flow e Blender) · `feat/art-ui-claude` | `assets/models_3d/f1/`, `assets/models_3d/collection_cars/`, `assets/tracks_3d/`, `assets/textures/`, `assets/characters/`, `assets/helmets_store/`, `assets/mod_templates/`, `ui/screens/`, `ui/hud/`, `ui/themes/`, `src/F1Sim.GodotClient/Scenes/`, `src/F1Sim.GodotClient/Shaders/` | `--gemini` e `--codex` |
| Codex Astra Ultra · `feat/physics-codex` | `src/Physics/`, `src/AI_Collision/`, `src/Assists/`, `src/InputMobile/`, `src/Streaming/`, `src/F1SimCore.Physics/`, `tests/` | `--gemini` e `--claude` |

Nas pastas `data/seasons/` e `data/calendars/`, use arquivos anuais diretamente na pasta, de `1950.json` a `2026.json`, inclusive. Os demais caminhos terminados em `/` incluem todas as subpastas.

| Equipe | Arquivos exclusivos com caminho exato |
| --- | --- |
| Gemini | `data/climates.json`, `.gitattributes`, `F1Simulator1950To2026.sln`, `ARCHITECTURE_CONTRACT.md` |
| Claude | `src/F1Sim.GodotClient/Scripts/ProceduralCarMeshGenerator.cs`, `src/F1Sim.GodotClient/Scripts/GodotTrackAndLutBuilder3D.cs` |
| Codex | `src/F1Sim.GodotClient/Scripts/TrackTouchOverlay.cs`, `src/F1Sim.GodotClient/Scripts/MultiSchemeInputAndCameraDirector.cs`, `src/F1Sim.GodotClient/Scripts/AdaptiveFrameGovernor.cs`, `src/F1Sim.GodotClient/Scripts/DualHudAndModalsPtBr.Driving.cs`, `src/F1Sim.GodotClient/Scripts/DualHudAndModalsPtBr.Seasons.cs`, `src/F1Sim.GodotClient/Scripts/SimulationBootstrap.Seasons.cs` |

As permissões de arquivo valem somente para o nome completo. Use caminhos relativos à raiz, separados por `/`, sem componentes `.`, `..` ou vazios. O único arquivo compartilhado que o comando `registrar` atualiza é `SYNC_LOG.md`.

## Ao concluir um marco

Nos comandos abaixo, use o caminho completo do executável se ele estiver fora do PATH. No PowerShell, por exemplo, use `& "C:\Ferramentas\F1Sim-MultiIA\multi-ia.exe" iniciar`. Em Linux, use o caminho para `multi-ia`. O exemplo ilustra um marco do Codex. Substitua os caminhos, o título, o resultado real e as dependências conforme o seu trabalho.

1. Execute os testes aplicáveis. Prepare somente os arquivos do marco com `git add -- caminho`. Inspecione `git diff --cached --stat`.
2. Execute `multi-ia registrar --marco "Validação de controles" --testes "39 testes xUnit passaram" --gemini "Sem pendências" --claude "Conferir a posição dos controles"`. Revise a nova seção de `SYNC_LOG.md`. O status dos testes é informado pelo responsável.
3. Execute `git add -- SYNC_LOG.md` e `multi-ia verificar`. Se o resultado for `OK`, execute `git commit -m "Valida controles"` e `git push -u origin HEAD` na branch dedicada. Para interromper automaticamente quando a conferência falhar no Bash ou no PowerShell 7, use `multi-ia verificar && git commit -m "Valida controles"`.

A conferência atua nos arquivos preparados pelo Git. Os demais arquivos locais ficam fora do commit e do pacote. A ferramenta trata uma renomeação como remoção e criação para validar os dois caminhos. Rejeita outras branches, alterações em pastas alheias, histórico reescrito e mudanças nos arquivos preparados após o registro. O código de saída é 0 para sucesso e 1 para falha.

Se duas branches partirem da mesma base e a outra equipe já tiver acrescentado um marco ao final, você pode mover apenas o bloco recém-gerado para logo abaixo do título principal, antes da primeira seção `##`. Deixe uma linha em branco entre as seções. Preserve todo o texto anterior na ordem original. O comando `verificar` confere o registro nas duas posições e `pacote` mantém a ordem gravada no commit.

Se mudar o conteúdo depois de registrar, revise `git diff HEAD -- SYNC_LOG.md`, preserve o histórico e retire somente a sua seção ainda sem commit, incluindo as linhas em branco que a antecedem. Prepare o log restaurado e os arquivos finais, depois repita o registro. Se houver alterações de outra equipe no log, integre-as antes de preparar o próximo marco.

## GitHub LFS e Google Drive

A ferramenta usa as regras de atributos existentes no repositório. Nos arquivos com `filter=lfs` ela valida os ponteiros preparados com `git lfs pointer --check --strict`. Isso verifica o formato local. Para conferir os objetos use `git lfs fsck HEAD` e confira o resultado do push. Em uma nova cópia, use `git lfs pull` para receber os objetos. As equipes responsáveis pelo repositório definem quais arquivos entram no LFS.

Depois do commit, execute `multi-ia pacote --destino "F:\Meu Drive\Aplicativos"` ou escolha uma pasta local existente. Mantenha o ZIP fora do checkout. O comando informa o caminho e o SHA-256 e preserva arquivos anteriores com o mesmo nome. O Google Drive para computador faz a transferência se a pasta estiver sincronizada. Confira o arquivo na conta de destino. Nenhuma senha ou chave é necessária para gerar o ZIP local.

O pacote cobre o último commit de marco da branch, com um único pai. Contém os dois documentos, instruções e `marco.patch`. O patch inclui ponteiros LFS e alterações binárias comuns. Aplique-o somente sobre a versão pai indicada pelo Git. O ZIP de marco complementa o repositório e requer a base do projeto. Evite registrar segredos nos textos do log.

## Compilar e testar

Use Go 1.24 ou superior em `tests/F1Sim.Tests/MultiIA/` ou `fontes/` no kit. A biblioteca padrão é suficiente. Para reproduzir a compilação em Bash, defina uma pasta de saída fora do checkout.

```bash
set -eu
go vet ./...
go test -count=1 -cover ./...
out="$(mktemp -d)"
export CGO_ENABLED=0 GOARCH=amd64
GOOS=linux go build -trimpath -buildvcs=false -ldflags="-s -w" -o "$out/multi-ia" .
GOOS=windows go build -trimpath -buildvcs=false -ldflags="-s -w" -o "$out/multi-ia.exe" .
cp Iniciar.cmd "$out/"
echo "$out"
```

Os testes usam repositórios temporários. O teste com ponteiro real requer Git LFS. Os testes de física do jogo são independentes e podem ser executados na raiz com `dotnet test tests/F1Sim.Tests/F1Sim.Tests.csproj -c Release`.

## Onde alterar o protocolo

| ID | Regra | Arquivo e identificador | Validação |
| --- | --- | --- | --- |
| IA-01 | Leitura prévia e branch | `main.go` · `openRepo`, `contract`, `logFile` | `TestIniciarExibeOsDoisDocumentos`, `TestDocumentosEBranchObrigatorios` |
| IA-02 | Propriedade, temporadas e calendários | `main.go` · `teams` e `scope.go` · `allows`, `changes` | `TestMarcoPorEquipe`, `TestLimitesDaEquipe`, `TestAnoForaDoIntervalo`, `TestCalendarioForaDoIntervalo`, `TestCaminhosExatosETravessia` |
| IA-03 | Registro, dependências e integridade | `log.go` · `labels`, `prefixes`, `register`, `validate` | `TestRegistroDesatualizadoOuReescrito`, `TestMudancaNoMesmoCaminhoInvalidaRegistro` |
| IA-04 | Ponteiros LFS | `scope.go` · `checkLFS` | `TestPonteiroLFS` |
| IA-05 | ZIP do marco e destino sincronizado | `package.go` · `export`, `writeSnapshot` | `TestPacoteUsaApenasCommitEPermiteReaplicar` |
| IA-06 | Inicialização e plataforma | `Iniciar.cmd`, `main.go` · `run`, `GOOS` e `GOARCH` | Executar `abrir` com uma pasta que contenha espaços e acentos |
