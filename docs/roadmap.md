# Roadmap — BRAKE TRAINER PRO

Numeração unificada (substitui as "ETAPAS 1-10" e as "Fases 1-12" dos arquivos de ideia).
Cada fase só avança com os critérios de aceite cumpridos.

| Fase | Entrega | Estado |
|------|---------|--------|
| 1 | Estrutura da solução, tema escuro, detecção de dispositivos, seleção de eixo, valor 0-100% em tempo real, calibração, perfil salvo, docs | **Código pronto e testado. Aceite com pedal real pendente.** Calibração guiada igual para todos os sensores; sensor Hall incluído. |
| 2 | Gráfico de frenagem em tempo real (curva ideal x real, zona de tolerância, indicadores, CSV) | **Código pronto e testado (44 testes). Uso com pedal real pendente.** |
| 3 | Primeiro exercício (pressão fixa 60%) e motor de pontuação 0-100 com fórmulas em `pontuacao.md` | **Código pronto e testado (57 testes). Uso com pedal real pendente.** |
| 4 | Motor de exercícios por JSON (tipos pressão fixa e curva), repetições, descanso, pausar/reiniciar/finalizar, resultado por tentativa | **Motor pronto e testado (65 testes). Os 20 exercícios serão criados depois, pelo usuário, no formato JSON.** |
| 5 | Interface completa: Painel, Biblioteca, Treino, Resultados, Histórico, Dispositivos, Configurações | **Pronta e navegável (67 testes; todas as páginas abrem sem erro na automação). Uso com pedal real pendente.** |
| 6 | SQLite: histórico, recordes, exportação CSV, migrações, gravação automática | **Pronta: 75 testes; teste ponta a ponta com o modo demo gravou sessão e tentativas no banco.** Gráfico de evolução e comparação de tentativas ficaram pendentes (ver pendências). |
| 7 | Áudio: contagem, avisos de pressão, fim de tentativa, novo recorde, volume, voz e modo discreto | **Pronto e testado (85 testes; contagem e avisos aparecem na execução automatizada). Audição real pendente.** |
| 8 | Modo carreira e níveis (metas, conquistas, recordes, desafios diários, sessões recomendadas) | **Pronto e testado (92 testes). Regras em carreira.md. Metas personalizadas ficam para depois.** |
| 9 | Suíte de testes de hardware e de desempenho com pedais de várias marcas | Planejada |
| 10 | Instalador Windows x64, ícone, logs de diagnóstico, versionamento, atualização | Planejada |
| Extra | Modo prova, memória muscular, consistência de 10 frenagens, trechos por telemetria do iRacing, diagnóstico, fantasma | **Feitos e testados (136 testes).** Modo competição local adiado: não é necessário no momento. |

## Mudanças em relação às ideias originais
- Os eixos de tipo de sensor (potenciômetro e célula de carga) entram na Fase 1, não depois, porque o usuário usa célula de carga.
- A ordem de "detecção" e "calibração" fica na Fase 1, conforme o comando inicial (arquivo 1).
- Os "diferenciais futuros" ficam fora do MVP.


## Próximas melhorias (ordem combinada com o usuário)
1. Tom de pressão para treinar de olhos fechados (feito: código e testes; falta ouvir com o pedal).
2. Fantasma: sobrepor a melhor tentativa do exercício no gráfico (feito: aviso e testes; linha tracejada ainda sem inspeção visual).
3. Modo prova: sem avisos, sem dicas, com cronômetro (feito: testado no app; falta uso com o pedal).
4. Diagnóstico com dica de causa após cada tentativa (feito: 4 regras, até 3 dicas, testado no app; limiares a calibrar com o pedal).
5. Trechos de pista extraídos de telemetria de simulador: **feito** para o iRacing (ver docs/telemetria.md). Falta testar o botão de escolher arquivo pela interface.


## Diferenciais do arquivo 13 (ver docs/arquivo-13-fases.md)
A. Modo memória muscular: **feito** (referência some a partir da 3ª tentativa).
B. Consistência de dez frenagens, com curvas sobrepostas e grau de consistência: **feito**.
C. Modo competição local entre dois perfis (adiada: não é necessária no momento; ideia registrada em docs/arquivo-13-fases.md).


## Modo interativo em trechos importados (plano B aprovado)
Vale só para treinos importados de telemetria. Os demais treinos seguem como estão.
- **Etapa 1, mapa e replay: feita.** Mapa acima do gráfico (traçado cinza, zona azul, carro verde). Botão "Replay da frenagem" leva o carro de 150 m antes da zona até 60 m depois, com velocidade e freio na tela. Testado no app com o arquivo real de Oulton Fosters.
- **Etapa 2, carro controlado pelo pedal: feita** (testada com o modo demo; falta o pedal real). O carro chega à curva na velocidade de entrada e a velocidade responde ao seu pedal. Pedal de 100% = a maior desaceleração do piloto de referência, sem chute de g. O gráfico passa a mostrar pressão por distância na pista, e a pontuação compara a pressão na mesma posição.
- **Etapa 3, polimento: próxima.**
- Antes: **Etapa 2 (descrição)** sequência de curvas, câmera e som de motor simples.
