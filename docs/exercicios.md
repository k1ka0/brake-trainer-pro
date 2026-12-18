# Os 20 exercícios — valores padrão

Todos os valores abaixo são padrões de partida. Qualquer um pode ser ajustado na tela Biblioteca
("Ajustar o exercício selecionado"). Os ajustes ficam em `%LOCALAPPDATA%\BrakeTrainerPro\ajustes-exercicios.json`,
separados dos arquivos originais.

| Nº | Exercício | Categoria | Tipo | Valores padrão |
|---|---|---|---|---|
| 1 | Pressão fixa 50% | Precisão | pressaoFixa | 50%, 3 s, ±3 pp |
| 2 | Pressão baixa 15% | Precisão | pressaoFixa | 15%, 3 s, ±3 pp |
| 3 | Pressão alta 90% | Precisão | pressaoFixa | 90%, 3 s, ±3 pp |
| 4 | Pressão aleatória | Precisão | aleatoria | 3 alvos sorteados entre 20 e 80% (múltiplos de 5), cada um mantido de 2 a 4 s |
| 5 | Precisão sequencial 20-50-80% | Precisão | curva | 20, 50, 80%, 2 s cada |
| 6 | Frenagem progressiva 0 a 100% | Frenagem progressiva | curva | 0 a 100% em 5 s (arquivo `frenagem-progressiva-5s.json`, id original mantido) |
| 7 | Frenagem regressiva 100 a 0% | Frenagem regressiva | curva | 100, 80, 60, 40, 20%, 1 s em cada etapa, depois solta |
| 8 | Progressão linear 0 a 100% | Frenagem progressiva | curva | 0 a 100% em 10 s |
| 9 | Regressão linear 100 a 0% | Frenagem regressiva | curva | 100% (0,8 s), depois solta em 10 s |
| 10 | Frenagem em degraus | Frenagem progressiva | curva | 30, 60, 90, 60, 30%, 2 s cada |
| 11 | Trail Braking básico | Trail Braking | curva | 90% (1 s), 90 → 40% em 2 s, 40 → 10% em 2 s, solta |
| 12 | Trail Braking linear | Trail Braking | curva | 90% → 10% em 5 s, solta |
| 13 | Trail Braking exponencial | Trail Braking | curva | 90% → 10% em curva exponencial (rápido no início), solta |
| 14 | Trail Braking com patamar | Trail Braking | curva | 90% (2 s), 50% (2 s), solta |
| 15 | Trail Braking avançado | Trail Braking | curva | 80, 50, 90, 30, 70%, 1 s cada |
| 16 | Reação visual | Tempo de reação | reacao | sinal entre 2 e 4 s; alvo 60%, mantém 1 s |
| 17 | Reação com alvo | Tempo de reação | reacao | sinal entre 2 e 4 s; alvo 50%, mantém 1,5 s |
| 18 | Frenagem de emergência | Tempo de reação | reacao | sinal entre 2 e 4 s; alvo 100%, mantém 2 s |
| 19 | Reação e estabilidade | Tempo de reação | reacao | sinal entre 2 e 4 s; alvo 70%, mantém 4 s |
| 20 | Frenagem combinada | Tempo de reação | reacao | sinal entre 2 e 4 s; alvo 100% por 1 s, alívio até zero em 4 s |

## Como funciona a reação
- O sinal aparece como um bloco cinza ("Aguarde o sinal…") que fica verde e escrito "FREIE!" no momento do sinal, com a voz "Freie!".
- O tempo de reação é medido a partir do sinal. Pressionar antes do sinal é falso início: o tempo de reação zera e a dica avisa.
- A barra de pressão fica verde quando está dentro da faixa e vermelha quando sai.

## Limitações conhecidas
- Exercício 17: o alvo "indicado" é fixo em 50%. Não há ainda um sinal que mostre um alvo diferente a cada vez.
- O sorteio do exercício 4 e o instante do sinal da reação usam uma semente aleatória por tentativa. Com a mesma semente, o desenho é reproduzível (testado).
- Nada disso foi testado com o pedal real. Os testes automatizados validam o cálculo, o sorteio e a pontuação, e a execução do app confirmou a Biblioteca com os 20 exercícios.
