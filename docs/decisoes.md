# Decisões técnicas — BRAKE TRAINER PRO

| # | Decisão | Motivo |
|---|---------|--------|
| D1 | Windows 10/11, C#, .NET 10 (LTS), WPF, MVVM com CommunityToolkit.Mvvm | Pedido do projeto; .NET 10 é LTS. |
| D2 | Solução em 4 projetos: `Core` (domínio, sem dependência de Windows), `Input.DirectInput` (provedor), `App` (WPF), `Tests` | Separa interface e lógica de dispositivos; permite trocar a API de entrada. |
| D3 | Entrada via **DirectInput** (Vortice.DirectInput 3.9.0) na Fase 1 | Vortice é mantido. GameInput é API nativa C/C++ sem wrapper .NET maduro (pelo que se sabe). Outras APIs entram como novos `IInputProvider`. |
| D4 | Acesso não exclusivo e em segundo plano (`NonExclusive | Background`) | Não bloquear o jogo que usa o mesmo pedal. **A confirmar com pedal real.** |
| D5 | Leitura em thread própria (`PedalReader`), UI consome a última amostra a ~30 Hz | Requisito: a interface nunca bloqueia a captura. |
| D6 | Tipo de sensor explícito (`PedalKind`: Potenciômetro ou Célula de carga) | Célula de carga mede força, não posição; a calibração de repouso não é zero. |
| D7 | Calibração = RawMin (0%), RawMax (100%), zonas mortas inicial/final, inversão | Cobre o requisito 7 da Etapa 1 e funciona para os dois tipos de sensor. |
| D8 | Perfis em JSON por dispositivo, em `%LOCALAPPDATA%\BrakeTrainerPro\profiles.json`, escrita atômica | Configurações sobrevivem a atualizações; arquivo corrompido é preservado, não apagado. |
| D9 | Modo demo com dispositivo simulado e nome explícito "não é hardware" | Pedido na especificação; nunca se confunde com pedal real. |
| D11 | Gráfico desenhado diretamente em WPF (`BrakeChart`), sem biblioteca externa | Controle total do visual escuro e das cores; sem dependência de API de terceiros que eu não conseguiria verificar. Custo: mais código de desenho. |
| D12 | Gravação de treino no `Core` (`BrakeRecording`), alimentada pelo evento `SampleCaptured` na thread do leitor (~1 kHz) | Requisito 14 da Etapa 2: a captura não depende da frequência da tela. A tela lê só as amostras novas. |
| D13 | Exercícios em JSON com dois tipos: `pressaoFixa` (alvo + janela de resposta) e `curva` (pontos de tempo e pressão). Novos exercícios não exigem mudança de código | Permite criar os 20 exercícios sem recompilar. Tipos de reação e trail braking entram como novos tipos quando forem necessários. |
| D14 | Pausa grava a linha do tempo sem o tempo pausado; amostras pausadas são descartadas | Mantém a comparação com a curva correta depois de retomar. |
| D15 | SQLite (Microsoft.Data.Sqlite) em modo WAL, com versão de esquema em PRAGMA user_version. Migrações só acrescentam itens novos. | Cada tentativa é confirmada na hora, então encerramentos inesperados perdem no máximo a tentativa em andamento. |
| D16 | Amostras guardadas a 100 Hz (não 1 kHz) | Dá detalhe suficiente para revisar a curva e cabe em disco: ~500 amostras por tentativa de 5 s. |
| D17 | Voz pelo System.Speech (motor do Windows), com vozes pt-BR instaladas preferidas. Os avisos são frases fixas em pt-BR, não arquivos de áudio. | Não depende de arquivos de som nem de internet. Frases fixas são fáceis de trocar. |
| D18 | Motor de avisos decide quando falar (estabilidade de 0,4 s, cooldown de 3 s por aviso, 1 s entre quaisquer avisos; modo discreto exige 2 s) | Evita falar a cada amostra e evita repetir a mesma correção. |
| D19 | Tom de pressão via NAudio (WaveOut + SignalGenerator senoidal). Altura pelo PitchMapper: 440 Hz dentro da tolerância, 0,25 semitom por ponto percentual além dela, limite de uma oitava. | Permite treinar de olhos fechados. Regra de altura fica no Core e é testada; o áudio só executa. |
| D20 | Fantasma = melhor tentativa do mesmo exercício (maior nota, do banco). Só para desenho fixo (pressão fixa e curva); sorteio e reação não usam fantasma. | Em sorteio e reação cada tentativa tem outro desenho; comparar com outro desenho daria uma leitura errada. |
| D21 | Modo prova desliga tudo que orienta o piloto durante a tentativa: voz, tom, cores da barra, linha da pressão real, marcações de erro e fantasma. Mantém a curva de referência e um cronômetro. Gravado como sessão 'prova' (migração v2). | A prova mede o que o piloto aprendeu sem ajuda. Sem a curva de referência, o exercício ficaria impossível de seguir. |
| D22 | Diagnóstico por regras simples sobre a tentativa: começo atrasado (> 1,5 s), média acima/abaixo da curva (> tolerância), descida mais rápida/lenta que a curva (média > tolerância), oscilação (desvio padrão > 4 pp). Até 3 dicas, cada uma com o número que a gerou. Não se aplica à reação, que tem dica própria. | Dica de causa é mais útil que nota. Regras explícitas são testáveis e o número mostrado permite conferir a dica. |\n| D23 | Trechos de pista vêm de arquivos .ibt importados pelo usuário, não de leitura ao vivo. Leitor próprio do formato documentado (cabeçalho, descritores, linhas), lendo só os canais necessários. | Sem leitura de memória do simulador em execução (evita conflito com anti-cheat). Permite usar telemetria de outros pilotos. Não distribui arquivos de terceiros. |
| D24 | Consistência de repetições: desvio médio (RMS, ponto a ponto) entre cada tentativa e a média das tentativas, nota = 100 − 5 × desvio. Não se aplica a sorteio nem reação. | Mede repetibilidade do movimento, que é o que o arquivo 13 pede. Fórmula simples e testável. |
| D25 | Calibração igual para todos os sensores: pisar até o fim (100%) e depois soltar (0%). Potenciômetro, célula de carga e sensor Hall (posição) só mudam o texto de ajuda e o nome exibido. | Mesmo fluxo de um jogo de corrida. Não precisa conhecer o sentido do sensor, porque a conta funciona nos dois sentidos. Perfis antigos continuam válidos (mesmos RawMin/RawMax). |
| D26 | Traçado da pista e replay: a volta importada vira um traçado em metros locais (origem no primeiro ponto), amostrado a 20 Hz, salvo em `%LOCALAPPDATA%\BrakeTrainerPro\tracados\<pista>.json`. Fica fora da pasta de trechos, que é lida como exercícios. Zonas guardam início e fim na volta (metros). | A posição na volta permite desenhar a pista e o carro. Traçado de uma volta cabe em ~100 KB. Separar do exercício evita que o carregador leia o traçado como exercício. |
| D27 | Freio aplicado com o carro parado (menos de 10 m de deslocamento na zona) não vira trecho. | Box e largada têm freio pressionado sem movimento; isso gerava um trecho de 0 m. |
| D28 | Modo interativo (só trechos importados): o carro começa 150 m antes da zona na velocidade de entrada do piloto de referência, e o pedal p% gera desaceleração p% × desaceleração máxima do piloto (percentil 95 com freio ≥ 80%, limitada entre 3 e 15 m/s²). Sem pedal, o carro mantém a velocidade. Termina ao chegar ao fim da janela (60 m depois da zona) ou parar por 2 s. | Escala vem do próprio arquivo, sem chutar g. Modelo simples: sem pneu, peso nem ABS. |
| D29 | A referência e a pontuação do modo interativo usam a pressão do piloto na posição onde o carro está (curva por tempo calculada pela posição). O gráfico segue em tempo. | Mantém o gráfico e o ponto de início e fim da frenagem como no treino normal, mas com o carro na posição real. |
| D30 | Corrigido: o gráfico não redesenhava. `ChartSnapshot` é um record (compara por valor) e reusa as mesmas listas, então a troca era vista como igual e a tela não era avisada. Agora a atualização notifica `Chart` explicitamente. | Afetava todos os treinos. |
| D31 | O painel de treino fica em `ScrollViewer`. | Com o mapa de 240 px, o gráfico ficou com ~65 px numa janela de 880 px. |
| D32 | Importação usa a volta mais rápida entre as voltas limpas. Volta limpa: posição na pista entre 0–5% e 95–100%, sem recuo maior que 0,5% nem salto maior que 1% entre amostras. | Volta referência tem que ser de uma volta real. Volta que mistura saída do box ou passagens gera trechos errados (caso do Road Atlanta). |
| D33 | Vista 2D simbólica no modo interativo, ao lado do mapa (não substitui). Faixa de 4,5 m (2,5 carros), carro de 1,8 × 4,5 m, câmera a 60 m do carro. Desenhada em metros da pista e transformada para a tela, então vale para qualquer traçado importado. Traçado suavizado só para desenho (média de 7 amostras). | Visual de jogo sem física. A largura é simbólica, não vem da telemetria. |
| D34 | Cor da linha na vista 2D: verde quando a pressão está dentro da tolerância, vermelho fora, marcada na posição do carro no momento. Prova e memória não mostram cor. | O usuário vê o erro enquanto freia, sem depender do gráfico. |
| D35 | A vista 2D passou a ser em perspectiva atrás do carro (céu, grama, asfalto com zebras e carro de trás), projetada a partir do traçado importado. Substitui a vista de cima da D33. O mapa de cima fica ao lado, com altura menor (220 px), e mostra o rastro colorido. | A câmera de corrida não mostra o que o carro já percorreu, então a cor do rastro foi para o mapa, que mostra a pista inteira. |
| D36 | O mapa de cima gira com o carro (frente para cima), no mesmo referencial da vista em perspectiva. Sem carro, usa o ponto 40 m antes da zona. | Com o norte para cima, o mapa e a perspectiva mostravam a pista girada um em relação ao outro. |
| D10 | Testes com provedor falso (`FakeProvider`) para o `PedalReader`, e teste de integração com o DirectInput real | Testes de lógica rodam sem hardware. Pedal real continua pendente (ver `pendencias.md`). |

## Achados da API Vortice.DirectInput 3.9.0 (verificados por compilação)

- `DInput.DirectInput8Create()` (sem parâmetros) retorna `IDirectInput8`.
- `SetDataFormat<RawJoystickState>()` (genérico). A classe `DataFormat` é interna.
- `GetCurrentJoystickState()` retorna `JoystickState` e lança exceção em falha.
- `Poll()`, `Acquire()` e `SetDataFormat` retornam `SharpGen.Runtime.Result` (`Failure`, `Code`, `CheckError()`).
- Deslocamentos dos eixos em DIJOYSTATE: X=0, Y=4, Z=8, RX=12, RY=16, RZ=20, Slider1=24, Slider2=28.

## Mapeamento de fabricantes por VID (parcial, a confirmar em hardware)

Logitech 046D, Fanatec 0EB7, Moza 346E, Thrustmaster 044F, PXN 11FF. Outros aparecem como "VID/PID" sem fabricante.
