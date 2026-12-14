# Apex 77 — carreira, economia e memória

O contrato local traduz os requisitos do pedido em regras verificáveis. Os parâmetros abaixo implementam as regras do [contrato do repositório](../../../../schemas/economy_isolation_contract.json). [Contrato de isolamento econômico](../schemas/economy_isolation_contract.json)

## Regras editáveis

| ID | Requisito e comportamento | Onde alterar |
| --- | --- | --- |
| ECO-01 | “Sorteio de estreia” usa uma semente e a interseção das idades de 18 a 23 anos com as temporadas de 1950 a 2026. O nascimento em 29/01/2008 produz 2026. Data inválida ou piloto sem ano elegível retorna `-1`. | [debut_year](../sim/career.gd) e `career.minimum_age` no contrato |
| ECO-02 | “Limpeza automática de temporada” arquiva resultados do jogador, campeão e opção pelo nº 1 quando o jogo chama `finish_season`. Interpretei o sorteio como a decisão do campeão de aceitar ou recusar o número. Repetir o fechamento devolve o registro original. A classificação temporária e o progresso de treino são zerados. | [finish_season, save_game e load_game](../sim/career.gd) |
| ECO-03 | “Upgrades vindos dos treinos livres” crescem linearmente até 20 voltas válidas de treino. O valor de 0 a 1 entra nos multiplicadores de desenvolvimento. | [practice](../sim/career.gd), `career.practice_laps_for_full_upgrade` e [spec](../sim/profiles.gd) |
| ECO-04 | “Mercedes W11 apenas pela Mercedes pós-2020” exige mérito, equipe Mercedes e ano superior a 2020 para liberar o histórico. A regra de elegibilidade, por si só, não inclui uma réplica do carro. | [w11_available](../sim/career.gd) e `vehicles.w11` |
| ECO-05 | “Isolamento absoluto de economias” restringe o salário ao saldo de carreira. A compra do Golf debita 30.000 desse saldo uma única vez. O contrato mantém vazias as conversões, as fontes de crédito premium e as rotas de compra direta por dinheiro real. | [award_salary e buy_golf](../sim/career.gd), `currencies` e `vehicles.golf.price` |
| ECO-06 | “Segregação competitiva” recusa IDs desconhecidos e premium na verificação de entrada online. O recorde local usa circuito, grupo, ano e meio de aquisição. Assim, `golf` e `golf_premium` podem ter tempos distintos para a mesma pista e o mesmo ano. | [online_allowed, leaderboard_key e record_lap](../sim/career.gd) |

A carreira usa arquivos locais em `user://career-<slot>.json`. A gravação prepara o arquivo temporário antes de substituir o anterior. Os testes verificam a política de admissão e os recordes locais. Um futuro servidor online precisa validar o inventário de cada competidor e reaplicar essas regras antes de aceitar o carro ou registrar a volta.

## Streaming e módulos

**MEM-01 — “10–30 GB em disco”.** O leitor faz buscas por deslocamentos de 64 bits e guarda páginas de até 256 KiB. Ao atingir o orçamento, remove primeiro a página usada há mais tempo. A instância padrão mantém até 2 MiB em dispositivos móveis e 8 MiB no PC. Esses valores limitam os bytes das páginas do cache. A memória do motor, os dados processados, as imagens e o restante da aplicação têm consumo adicional. O jogo usa o leitor para os perfis anuais e climáticos. [Implementação do cache](../sim/streaming.gd) · [Leitura de perfis](../sim/profiles.gd)

**MEM-02 — “Download Modular”.** Um catálogo confiável deve fornecer URL HTTPS, tamanho e SHA-256 esperados a `download_module`. Cada parte pode ter até 512 MiB. A transferência usa blocos de 64 KiB gravados em disco. A publicação em `user://modules/` só ocorre após conferir tamanho e hash. Uma segunda solicitação reutiliza o arquivo íntegro. O projeto fornece o carregador, e o teste fornece um servidor HTTPS local temporário. Para distribuir conteúdo próprio, o integrador precisa fornecer o catálogo e hospedar os módulos. [Implementação de download e publicação](../sim/streaming.gd)

**MEM-03 — remoção.** `clear()` libera as páginas residentes. Para remover um módulo de disco, a interface solicita um identificador com `request_removal` e o apresenta a `uninstall` após confirmação. O identificador vale por 30 segundos, para um único hash e uma única remoção. O destino deriva do hash e fica restrito à pasta de módulos.

## Validação em Linux com Godot 4.7.2

Os oito casos de regras passaram em 13/12/2026. O teste de memória usou um arquivo esparso de 30 GiB, com leituras em 10, 20 e 30 GiB e na fronteira entre páginas. O cache configurado para o ensaio atingiu 524.288 bytes e voltou a zero após a limpeza. O teste mede endereçamento e limitação do cache. Desempenho sustentado com 30 GiB de conteúdo real e consumo total no celular requerem medição em hardware de destino. [Casos 8.1 a 8.8](../tests/test_rules.gd)

Para conferir o transporte, execute `python3 tests/test_download.py` na raiz do projeto, com Python 3, OpenSSL e Godot no PATH. O ensaio em rede local de loopback rejeitou um arquivo adulterado de mesmo tamanho, publicou o arquivo válido e reutilizou a cópia local sem uma terceira transferência. O servidor e os certificados temporários são descartados ao terminar. [Ensaio HTTPS](../tests/test_download.py)
