## Análise do treino (itens 2 a 5)
- [ ] Limiares do diagnóstico (1 s para frenagem antecipada, 2 × tolerância para pico) são provisórios; calibrar com o pedal real.
- [ ] Limite de 3 dicas por tentativa pode esconder o diagnóstico de pico quando há outros erros maiores.
- [ ] As recomendações usam as tentativas gravadas. Os dispositivos `6ceea6a0…` e `b0150660…` (SIMSONN) têm histórico; confirmar se são treinos reais ou de teste. Só as tentativas de demonstração foram apagadas.
- [ ] O replay da tentativa some quando a próxima tentativa começa; no descanso de 5 s ainda é possível vê-lo.
- [ ] Evolução por curva e recomendações não foram conferidas com dados de um treino real completo.

## Sessão e tempo da tentativa (D41)
- [ ] Com o modo demo o pedal nunca fica solto por 2,5 s; a tentativa encerra 5 s depois que o carro para (D42). Com o SIMSONN, conferir que o fim pelo pedal solto acontece na hora.
- [ ] Carro parado não anda de novo (o modelo só desacelera). Se o usuário frear forte demais, a tentativa termina parada; decidir se deve haver outro comportamento.
- [ ] Descanso mínimo de 5 s e cauda de 2,5 s são valores iniciais; ajustar com o uso.

## Gráfico do modo interativo
- [ ] A referência desenhada usa o tempo do piloto. A pontuação e o texto "acima/abaixo" comparam com a posição do carro. Se você frear mais cedo ou mais tarde, o gráfico e o texto podem parecer diferentes. Conferir com o pedal real.

## Vista 2D (modo interativo)
- [ ] Testar com o pedal real: a cor muda conforme a pressão, mas a tolerância ainda não foi conferida com o SIMSONN.
- [ ] Vista em perspectiva: o carro é desenhado em tamanho fixo; ajustar se faltar legibilidade no seu monitor.
- [ ] Mapa e perspectiva estão no mesmo referencial (D36), mas a perspectiva exagera a curva à distância e a zona aparece comprimida perto do horizonte. É efeito de perspectiva, não erro.
- [ ] Vista em perspectiva não mostra o rastro colorido (está no mapa). Se quiser cor também na perspectiva, é preciso outra câmera.
- [ ] Perto da linha de chegada, a vista pode ter um trecho sem traçado (o traçado começa depois da linha).
- [ ] Traçado suavizado para o desenho da perspectiva e do mapa; a posição do carro usa o mesmo traçado suavizado na perspectiva e o bruto no mapa (diferença pequena).
- [ ] Vista 2D não tem cor no modo prova e memória (de propósito).

## Importação de telemetria
- [x] Volta mais rápida limpa (D32). Corrigido o caso do Road Atlanta, que pegava uma volta com saltos.
- [ ] Voltas de box ou com bandeira amarela podem ser limpas mas não representativas; a mais rápida reduz o risco, não elimina.
- [ ] Nome da pista vem do nome do arquivo e inclui a configuração (ex.: "oschersleben gp", "roadatlanta full").

## Modo interativo (etapa 2, pendente de pedal real)
- [ ] Testar com o pedal real: a escala (100% = desaceleração máxima do piloto) pode precisar de ajuste.
- [ ] Fantasma no modo interativo é o da melhor tentativa por tempo, não por posição.
- [ ] Sem aceleração: o carro só desacelera. Não há como acelerar nem seguir a velocidade do piloto fora da zona.
- [ ] Nota 0 no modo demo é esperado (o demo sobe e desce o pedal sem seguir a referência).
- [ ] Limite de 15 m/s² e piso de 3 m/s² são chutes iniciais; calibrar com pilotos.
- [ ] Modo interativo com sessão de repetições: testado só com uma tentativa; falta confirmar a consistência entre tentativas.

## Mapa e replay (etapa 1 do modo interativo, pendente de uso real)
- [ ] Verificar com o pedal se o replay ajuda a entender a frenagem (hoje é só visualização, sem pontuação).
- [ ] Zona de 8 m a 97% da pista (Oulton Fosters) foi descartada: freio com pouco deslocamento. Confirmar se é a regra certa para curvas lentas.
- [ ] Voltas que cruzam a linha de chegada: o replay começa 150 m antes da zona e não trata a virada da volta (zonas perto do início da volta ficam sem janela completa).
- [ ] Escala fixa de 130 m de raio no mapa; ajustar se faltar contexto em retas longas.

## Calibração e sensores (pendente de uso real)
- [ ] Testar o sensor Hall com hardware real (hoje só existe como tipo; o procedimento é o mesmo do potenciômetro).
- [ ] Os botões de captura manual (repouso e curso total) continuam na tela; o fluxo guiado é o principal.
- [ ] Zona morta do fabricante continua adiada, conforme combinado.

# Pendências

Não bloqueiam a fase atual. Serão tratadas no momento indicado.

## Bloqueantes para aceite da Fase 1 (dependem de hardware)
- [x] Pedal SIMSONN Plus (célula de carga) detectado pelo DirectInput. Eixo do freio = "Eixo Y" (id 4). Repouso = 0 e curso total = 65.535, validado por leitura. Perfil salvo com calibração padrão.
- [ ] Validar no app (não só por script): selecionar o SIMSONN, confirmar que o perfil carrega e que a barra vai de 0% a 100%.
- [ ] Pedal Turnwheel Mclaren 720 também responde em outros eixos; confirmar se não é o freio.
- [ ] Confirmar se o DirectInput entrega o eixo do pedal com acesso não exclusivo, sem bloquear o jogo (D4).
- [ ] Reconexão: o SIMSONN só passou a responder depois de desconectar e reconectar o USB. Investigar se isso se repete.

## Limitações conhecidas (Fase 1)
- A taxa de amostragem depende do Windows (thread com `WaitOne(1 ms)`); não foi medida.
- Pedais que exigem API proprietária do fabricante não são lidos por DirectInput. Ficam fora até a Fase de testes de marcas.
- A tabela de fabricantes por VID é parcial.
- A interface não possui gráfico ainda (Fase 2).
- Não há log de diagnóstico em arquivo (Fase 10).

## Decisões em aberto
- Escolha da biblioteca de gráficos para a Fase 2 (candidata: ScottPlot 5 para WPF, a verificar).
- Assinatura de código do instalador (custo; evita alerta do SmartScreen). Decidir até a Fase 10.

## Trechos de pista (opção 3, pendente de uso real)
- [ ] Testar o botão "Importar telemetria (.ibt)" pela janela de escolher arquivo (a automação não consegue clicar no diálogo nativo; testado o caminho sem o diálogo).
- [ ] Escolha de volta: hoje pega a primeira volta completa com frenagem. Dar ao usuário a escolha da volta.
- [ ] Treinar os trechos com o pedal e calibrar a tolerância (5 pp, valor de partida).
- [ ] Confirmar a licença de qualquer arquivo de terceiros antes de compartilhar, e não incluir arquivos de terceiros no programa.

## Diagnóstico (opção 5, pendente de uso real)
- [ ] Calibrar os limiares com o pedal real: atraso (1,5 s), oscilação (4 pp) e a média que dispara a dica (tolerância). Os valores são de partida.
- [ ] Verificado no app só com o modo demo, cuja onda oscila de propósito (o diagnóstico acusou a oscilação).
- [ ] Diagnóstico não aparece no histórico nem no CSV ainda; fica na tela de treino e grava nas dicas da tentativa.

## Modo prova (opção 4, pendente de uso real)
- [ ] Verificar com o pedal se a curva de referência sozinha basta para seguir o exercício (ou se falta a barra de referência numérica).
- [ ] A carreira conta tentativas de prova como as demais. Decidir se a prova deve contar para nível e desafio.
- [ ] Exportação CSV ainda não traz a coluna de modo (prova ou treino); o histórico mostra '· prova'.

## Fantasma (opção 2, pendente de uso real)
- [ ] Ver a linha tracejada no gráfico com o pedal (verificado: aviso de status e tentativa com fantasma; a linha em si ainda não foi inspecionada visualmente).
- [ ] Fantasma só aparece em exercícios de desenho fixo. Decidir se vale mostrar o fantasma de sorteados comparando pelo mesmo alvo.

## Tom de pressão (opção 1 da lista de melhorias, pendente de uso real)
- [ ] Ouvir o tom com o pedal: confirmar se 0,25 semitom por ponto é perceptível e se o volume padrão incomoda.
- [ ] Verificar se o tom e a voz não se atrapalham durante a tentativa.
- [ ] Tom não é tocado durante a contagem regressiva nem no descanso (silêncio).

## Exercícios (20 da especificação, pendente de uso real)
- [ ] Testar os exercícios de reação (16 a 20) com o pedal: sinal, falso início e barra de cor.
- [ ] Testar a barra verde/vermelha durante uma tentativa com o pedal.
- [ ] Revisar os valores padrão com o usuário (docs/exercicios.md).
- [ ] Exercício 17 com alvo fixo (50%); alvo indicado variável ainda não existe.
- [ ] Editor de ajustes só altera tolerância, repetições, descanso e, para pressão fixa, duração e alvo. Forma da curva e intervalos do sorteio vêm do JSON.

## Áudio (Fase 7, pendente de uso real)
- [ ] Ouvir os avisos com o pedal real: confirmar volume, velocidade e se a voz Maria/Daniel soa bem.
- [ ] Os avisos de 'aumente' e 'reduza' podem ficar repetitivos em exercícios longos. Ajustar o cooldown com o uso.
- [ ] Avisos de "Transição entre fases" (requisito da Etapa 8) só existem como 'gradualmente' nesta versão. Fases separadas de curva ainda não têm aviso próprio.
- [ ] Sons de alerta não-falados (bipe) ainda não existem. Só voz.

## Histórico e banco (Fase 6, pendente de uso real)
- [ ] Gráfico de evolução das notas ao longo do tempo (requisito 'Gráfico de desempenho' da Etapa 6). Hoje o histórico mostra lista, recordes e últimas notas.
- [ ] Comparar duas tentativas (curvas de sessões diferentes) e rever uma tentativa completa no gráfico.
- [ ] Ainda não há tela de comparação de exercícios equivalentes além dos recordes.
- [ ] Tentativas de teste feitas com o modo demo foram apagadas do banco antes de começar.
- [ ] Backup automático do banco ainda não existe; o arquivo fica em %LOCALAPPDATA%\BrakeTrainerPro\brake-trainer.db.

## Interface (Fase 5, pendente de uso real)
- [ ] Revisar o visual das 7 páginas com o pedal conectado. Até aqui, a verificação foi navegação automática (todas as páginas abrem), não revisão visual.
- [ ] Histórico só guarda a sessão atual do app. Persistência em banco chega na Fase 6.
- [ ] Áudio e alertas (aba Configurações) chegam na Fase 7.

## Pontuação e exercício de pressão fixa (Fase 3, pendente de uso real)
- [ ] Testar o exercício com o pedal real e conferir se a nota faz sentido para uma pisada boa e uma ruim.
- [ ] Os limites (erro 10 pp, desvio 4 pp, resposta 1 a 5 s, suavidade 30 pp/s) são de partida. Calibrar com pilotos na Fase 9.
- [ ] Consistência só entra com 2 ou mais tentativas do mesmo exercício na sessão. A tela mostra "n/d" com uma tentativa.
- [ ] Pulsar o pedal (variação rápida) é penalizado por suavidade. Confirmar com o uso real se isso é o desejado.
- [ ] Os demais exercícios (20 no total) ainda não existem. Só o de pressão fixa foi feito.

## Gráfico de frenagem (Fase 2, pendente de uso real)
- [ ] Testar o treino com o pedal real: conferir se a curva e a faixa de tolerância acompanham a pisada.
- [ ] Testar o CSV exportado em Excel pt-BR (separador ';', decimal ',').
- [ ] Desvio e tempo dentro da tolerância usam tolerância fixa de ±3 pp. Tornar configurável na Fase 3 com os exercícios.
- [ ] Comparar várias tentativas e rever uma tentativa completa (requisitos 11 e 12 da Etapa 2) ainda não foram feitos.
- [ ] O gráfico foi verificado por renderização de teste (cores e formas aparecem), não por uso na janela principal.

## Calibração (entregue nesta rodada, pendente de uso real)
- [x] Calibração guiada: repouso e curso total só são aceitos com sinal estável por 1 s; o curso total precisa de deslocamento mínimo de 5%.
- [ ] Zona morta do fabricante no meio da faixa: não testada. Verificar pela própria calibração guiada no pedal real.
