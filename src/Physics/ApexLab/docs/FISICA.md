# Física do Apex 77

## Como comparar dois acertos

Use o mesmo circuito, temporada, equipe, carro, chuva e nível de desenvolvimento. Comece com o acerto equilibrado, troque apenas a asa e repita a volta. Mais asa aumenta a força vertical disponível nas curvas e o arrasto nas retas. Em Mônaco, as curvas tendem a compensar a perda de velocidade final.

O ponto de entrada é `Profiles.spec(year, model, team, upgrades, setup)` em [sim/profiles.gd](../sim/profiles.gd). Os campos de acerto variam de 0 a 1 e assumem 0,5 quando omitidos. `Profiles.preset()` aceita `balanced`, `speed`, `downforce` ou `wet`. Por exemplo, para testar um acerto de alta carga com freios a 60%:

```gdscript
const Profiles = preload("res://sim/profiles.gd")
var setup = Profiles.preset("downforce")
setup.brakes = 0.60
var chassis = Profiles.spec(2025, "formula", 1, 0.0, setup)
```

| Chave | Efeito ao aumentar |
| --- | --- |
| `wing` | Aumenta carga e arrasto nos perfis com asas. |
| `ride_height` | Eleva o centro de gravidade. Nos carros com carga aerodinâmica, altera a eficiência do assoalho. Muito baixo também perde carga. |
| `gearing` | Alonga as relações nos monopostos até 2013. O Golf e os monopostos a partir de 2014 têm relações fixas. |
| `balance` | Desloca para a dianteira a distribuição da frenagem e da carga aerodinâmica. |
| `brakes` | Aumenta a desaceleração solicitada para a mesma pressão no pedal. Os pneus limitam a força disponível. |
| `suspension` | Aumenta a rigidez lateral efetiva dos pneus e reduz a oscilação da carga aerodinâmica. |

## Dados e hipóteses

Os [77 arquivos anuais](../data/seasons/) contêm estimativas de engenharia marcadas como `engineering_estimate`. Foram construídos a partir de referências aproximadas por época, com interpolação entre anos de referência. A calibração usa os requisitos do [contrato do repositório](../../../../schemas/physics_contract.json). A telemetria histórica e os perfis climáticos do Gemini ficaram indisponíveis. Os traçados são interpretações geométricas locais. Use o [contrato de física local](../schemas/physics_contract.json) para conferir unidades e substituir parâmetros por medições disponíveis.

- **Fórmula.** Cada ano representa um monoposto de referência com tração traseira. Os parâmetros distinguem, por exemplo, a aderência e a carga em 2004 e 2005 e a potência do V8 de 2008. A oscilação aerodinâmica em alta velocidade cai de 10,6% em 2022 para 1,4% em 2025 no acerto neutro. Em 2026, o modo X/Z substitui o DRS na seleção de baixa resistência.
- **Equipe e desenvolvimento.** A posição da equipe de 1 a 10 (11 em 2026) e o progresso de treino de 0 a 1 multiplicam potência, carga, arrasto e aderência. A última equipe começa com 6,7% menos potência que a equipe 1. O desenvolvimento completo acrescenta 2,6 pontos percentuais da potência de referência. O avanço depende de `Career.practice()` em [sim/career.gd](../sim/career.gd).
- **Golf GTI.** `Profiles._golf()` aproxima um Mk8 manual de seis marchas, 1.365 kg, 180 kW e 61% da carga estática na dianteira. Usa pneus de rua, tração dianteira e configuração independente de ano, equipe e pesquisa.

## Dinâmica, água e tráfego

A [simulação da corrida](../sim/race.gd) avança em passos de 1/120 s. O [modelo do veículo](../sim/vehicle.gd) integra deslocamento e guinada no plano, com quatro contatos, transferência de carga, curva de Pacejka simplificada, aderência combinada, potência por marcha e arrasto proporcional ao quadrado da velocidade. A suspensão usa coeficientes efetivos. O modelo vertical do assoalho oscila a carga aplicada, sem resolver o movimento de cada amortecedor.

Em [data/climates.json](../data/climates.json), altere a chuva máxima em mm/h, a drenagem por segundo, a temperatura, a umidade e o fator de acúmulo. `advance_weather()` integra precipitação, escoamento e evaporação. O tráfego aumenta a drenagem no trilho central. A pista começa molhada se a chuva inicial for positiva. O relevo da poça é parametrizado em `Race.tick()`. A perda de aderência por aquaplanagem cresce com velocidade e profundidade. Cada lado do carro também pode pisar na grama de forma independente.

A [IA](../sim/driver.gd) solicita direção, acelerador e freio ao mesmo modelo do jogador. Os [contatos](../sim/contacts.gd) usam retângulos orientados, impulso normal, atrito tangencial e dano por energia dissipada. O carro continua sujeito a essas forças após um impacto.

## Interpretação dos testes

[tests/test_profiles.gd](../tests/test_profiles.gd) verifica todos os anos, o efeito dos acertos, a elegibilidade das relações, o clima e o desempenho por equipe. `monaco_time()` estima uma volta pelo limite de aderência de cada trecho do traçado jogável e propaga aceleração e frenagem. Essa estimativa representa uma volta lançada idealizada. Uma volta cronometrada em `Race.tick()` inclui largada, comandos, erros de trajetória e eventuais contatos. O teste de curva mede também o deslocamento lateral do carro durante 60 passos com o mesmo esterço a partir de 198 km/h.

[tests/test_vehicle.gd](../tests/test_vehicle.gd) verifica estabilidade em reta, frenagem com e sem ABS, assimetria na grama, aquaplanagem, sobresterço e tração do Golf. [tests/test_contacts.gd](../tests/test_contacts.gd) exercita impactos e assistências. O conjunto está registrado em [tests/suite.gd](../tests/suite.gd).
