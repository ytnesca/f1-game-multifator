# SYNC LOG — F1Sim 1950–2026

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
