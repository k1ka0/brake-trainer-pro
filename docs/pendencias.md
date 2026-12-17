# Pendências

Não bloqueiam a fase atual. Serão tratadas no momento indicado.

## Bloqueantes para aceite da Fase 1 (dependem de hardware)
- [ ] Validar com o pedal de célula de carga real: detecção, seleção do eixo, valor de 0% a 100% ao pressionar, repouso e curso total.
- [ ] Confirmar se o DirectInput entrega o eixo do pedal com acesso não exclusivo, sem bloquear o jogo (D4).
- [ ] Confirmar se os eixos aparecem no DirectInput com a configuração atual do fabricante (Logitech G HUB, Fanatec, Moza Pit House).

## Limitações conhecidas (Fase 1)
- A taxa de amostragem depende do Windows (thread com `WaitOne(1 ms)`); não foi medida.
- Pedais que exigem API proprietária do fabricante não são lidos por DirectInput. Ficam fora até a Fase de testes de marcas.
- A tabela de fabricantes por VID é parcial.
- A interface não possui gráfico ainda (Fase 2).
- Não há log de diagnóstico em arquivo (Fase 10).

## Decisões em aberto
- Escolha da biblioteca de gráficos para a Fase 2 (candidata: ScottPlot 5 para WPF, a verificar).
- Assinatura de código do instalador (custo; evita alerta do SmartScreen). Decidir até a Fase 10.
