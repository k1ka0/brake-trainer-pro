# Pontuação — BRAKE TRAINER PRO

Este documento define as fórmulas usadas pelo motor de pontuação. O código segue estas regras; os testes unitários verificam cada uma.

## 1. Entrada

- Amostras reais: pares (t, pressão%) com carimbo de tempo do pedal (~1 kHz), em segundos desde o início do exercício.
- O tempo antes do início (preparação) não entra na conta: o exercício começa no comando "Iniciar".

## 2. Reamostragem e suavização

1. Grade uniforme de passo `dt = 0,01 s` (100 Hz), de `t = 0` até `janelaResposta + duração`.
2. Cada ponto da grade recebe o último valor medido até aquele instante (retenção de ordem zero). Antes da primeira amostra, vale 0%.
3. Suavização: mediana móvel de 5 pontos da grade (±2 passos = ±20 ms). Remove picos de ruído sem atrasar a curva.

Assim o resultado não depende da quantidade de quadros da tela nem da taxa exata do sensor.

## 3. Resposta e janela de manutenção

- **Resposta** `R`: primeiro instante em que `|s(t) − alvo| ≤ tolerância`, dentro de `janelaResposta`. Se não existir, o exercício não atingiu o alvo.
- **Manutenção**: intervalo `[R, R + duração]`. Todas as métricas abaixo usam só esse intervalo.

## 4. Métricas

Sobre a manutenção, com `s_k` os valores suavizados e `N` os pontos do intervalo:

- Erro médio: `E = média(|s_k − alvo|)`, em pontos percentuais (pp).
- Desvio (oscilação): `σ = raiz(média((s_k − média(s))²))`, em pp.
- Suavidade (variação): `V = média(|s_{k+1} − s_k| / dt)`, em pp/s.
- Tempo de resposta: `R`, em segundos.

## 5. Indicadores (0 a 1)

| Indicador | Fórmula | Padrão do exercício |
|---|---|---|
| Precisão | `1 − E / erroMáximo` | erroMáximo = 10 pp |
| Estabilidade | `1 − σ / desvioMáximo` | desvioMáximo = 4 pp |
| Tempo de resposta | `1` se `R ≤ respostaBoa`; `0` se `R ≥ respostaMáxima`; linear entre os dois | respostaBoa = 1 s, respostaMáxima = 5 s |
| Suavidade | `1 − V / suavidadeMáxima` | suavidadeMáxima = 30 pp/s |
| Consistência | `1 − desvio_padrão(E de cada tentativa) / erroMáximo`. Exige pelo menos 2 tentativas do mesmo exercício | n/d com 1 tentativa |

Todos os valores são limitados a [0, 1].

Se o alvo **não for atingido**, `R` não existe: Precisão, Estabilidade e Suavidade valem 0, e Tempo de resposta vale 0.

## 6. Nota final

```
nota = 100 × Σ(peso_i × indicador_i) / Σ(peso_i)
```

A soma usa só os indicadores disponíveis. Consistência sai da conta quando não há 2 tentativas, e os pesos restantes são renormalizados. O resultado mostra "n/d" para o indicador ausente, para não parecer que foi zero.

Pesos padrão (da especificação): Precisão 40, Estabilidade 20, Tempo de resposta 15, Suavidade 15, Consistência 10. Cada exercício pode definir os seus.

## 7. Comentário automático

- Indicador abaixo de 0,8 gera uma dica, da mais fraca para a mais forte.
- Sem indicador abaixo de 0,8: "Ótima execução".
- Alvo não atingido: informa o alvo e a janela de resposta.

## 8. Exercícios do tipo curva

Para o tipo `curva`, a referência é a curva de pontos do arquivo, não um alvo constante.

- Erro em cada instante: `d(t) = s(t) − ref(t)`, com sinal.
- Precisão: `1 − média(|d|) / erroMáximo`.
- Estabilidade: `1 − desvio_padrão(d) / desvioMáximo`.
- Suavidade: `1 − média(|d(t+dt) − d(t)|/dt) / suavidadeMáxima`. Mede o quanto o erro muda; uma rampa seguida com precisão não é penalizada.
- Tempo dentro da tolerância: porcentagem de instantes com `|d| ≤ tolerância`. É informativo; não entra na nota.
- Tempo de resposta: não se aplica (n/d) porque a curva não tem janela de resposta.

## 9. Limitações

- Os limites (erro máximo 10 pp, desvio 4 pp, resposta de 1 a 5 s) são pontos de partida, não valores validados. Serão calibrados com pilotos reais na Fase 9.
- Os pesos e os limites ficam no arquivo do exercício (`Exercises/*.json`), para ajuste sem recompilar.
