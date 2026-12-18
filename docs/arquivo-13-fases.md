# Diferenciais do arquivo 13 — fases

Origem: "13. Observações extras para futuro.md". Ordem combinada com o usuário.

## Fase A — Modo memória muscular (feita)
- Ativado pela caixa "Modo memória" na tela de Treino (não combina com "Modo prova": a prova já esconde o feedback).
- Nas duas primeiras tentativas da sessão, tudo funciona como antes, com a curva de referência visível.
- A partir da 3ª tentativa (constante `MemoryMode.DefaultStartRepetition`), a curva de referência some durante a tentativa: sem linha de referência, sem faixa de tolerância, sem sua linha de pressão, sem avisos de voz, tom, cores ou fantasma. Fica o cronômetro.
- A nota e o diagnóstico continuam no fim da tentativa.
- Sessões com memória ficam marcadas como "memoria" no histórico.
- Critério: uma sessão de 3 tentativas mostra a referência nas duas primeiras e a oculta na terceira.

## Fase B — Consistência de dez frenagens (feita)
- Exercício de 10 repetições da mesma curva, sem descanso longo.
- Ao final, as 10 curvas são sobrepostas no gráfico (desenho discreto) e a consistência é calculada pelo desvio médio, ponto a ponto, entre cada tentativa e a média das tentativas.
- Grau de consistência de 0 a 100, gravado na sessão.
- Critério: 10 tentativas do mesmo exercício geram o gráfico sobreposto e um grau único.

## Fase C — Modo competição local (adiada, não necessária no momento)
- Somente perfis locais: dois pilotos no mesmo computador, com histórico separado. Nada online.
- Dois perfis de piloto (usuários já existem no banco) fazem o mesmo exercício com os mesmos parâmetros, em sequência.
- Tabela comparativa de precisão, estabilidade e consistência entre os dois.
- Ranking online fica fora desta fase (versão futura, como diz o arquivo).
- Critério: uma comparação gerada a partir do histórico dos dois perfis, sem depender de rede.

## Status
- Fase A: feita. Testes de regra (3) e execução no app: tentativas 1 e 2 com referência, tentativa 3 sem referência e sem fantasma. Falta ver o gráfico com o pedal.

## Status da fase B
- Exercício `consistencia-dez-frenagens` (10 repetições de 0→80→0 em 3 s, descanso de 3 s).
- Nota = 100 − 5 × desvio médio (pp) entre cada tentativa e a média. Valores de partida em `docs/pontuacao.md`/`ConsistencyScore`.
- Gravada na sessão (migração v3). Curvas sobrepostas no gráfico ao final.
- Testes: 6 de consistência + 1 de persistência. No app (modo demo): 10 tentativas, nota 0 (desvio de 31,8 pp da onda simulada), gráfico sobreposto não inspecionado visualmente.

## Decisão sobre a fase C
- Adiada por decisão do usuário: não é necessária agora.
- A ideia fica registrada: dois perfis locais no mesmo computador, com histórico separado e tabela comparativa de precisão, estabilidade e consistência. Sem nada online.
- Retomar só se o usuário pedir.
