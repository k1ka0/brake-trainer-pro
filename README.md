# BRAKE TRAINER PRO

Treinador de frenagem para Sim Racing, com pedais de posição (potenciômetro, sensor Hall) e de força (célula de carga). Treina controle de pressão com exercícios configuráveis, nota de 0 a 100, histórico, progressão e avisos de voz e tom.

## Estado atual
Todas as fases planejadas do MVP e as melhorias combinadas com o usuário estão implementadas, com **136 testes automatizados** passando. Os itens que dependem de uso com pedal real estão listados em [Pendências](docs/pendencias.md).

## O que o app faz
- **Dispositivos:** detecta pedais e volantes via DirectInput, escolhe o eixo do freio, mostra os eixos brutos e salva o perfil por dispositivo. Modo demo identificado como simulado.
- **Tipos de sensor:** potenciômetro (posição), célula de carga (força) e sensor Hall (posição).
- **Calibração:** guiada e igual para todos os sensores: pise até o fim (100%), segure e solte (0%). Também há captura manual e zonas mortas.
- **Gráfico em tempo real:** curva de referência, faixa de tolerância, sua pressão (verde, ou vermelho fora da faixa), fantasma da sua melhor tentativa e exportação CSV.
- **Exercícios (33 na biblioteca):**
  - Os 20 da especificação: precisão (pressão fixa, sorteada, sequencial), frenagem progressiva e regressiva, trail braking e tempo de reação (com sinal de cor e voz, e alívio progressivo).
  - Consistência de dez frenagens, com nota e curvas sobrepostas.
  - Trechos de pista importados de arquivos `.ibt` do iRacing.
  - Curvas livres, sem nota.
  - Os valores de qualquer exercício podem ser ajustados na Biblioteca.
- **Modos de treino:**
  - **Prova:** sem avisos, cores, tom, linha da sua pressão nem fantasma, só com a curva e o cronômetro.
  - **Memória:** a curva some a partir da 3ª repetição.
- **Feedback:**
  - Voz do Windows (vozes pt-BR preferidas), contagem regressiva e avisos de correção.
  - Tom de pressão: sobe acima do alvo, desce abaixo e fica neutro dentro da faixa.
  - Diagnóstico após cada tentativa, com até três dicas de causa (começou tarde, acima ou abaixo da curva, soltou rápido ou devagar, oscilou).
- **Histórico (SQLite):** cada tentativa é gravada ao terminar, com recordes por exercício, filtros, exportação CSV e exclusão com confirmação.
- **Carreira:** nível (Iniciante a Pro), conquistas, desafio do dia e sessão recomendada.
- **Importar telemetria:** lê arquivos `.ibt` do iRacing e cria um trecho por frenagem da primeira volta completa. Os trechos importados mostram o mapa da pista com replay da frenagem e um **modo interativo** com vista 2D da pista (a linha fica verde ou vermelha conforme sua pressão): o carro chega à curva na velocidade do piloto de referência e a velocidade cai conforme o seu pedal (100% = desaceleração máxima do piloto).

## Requisitos
- Windows 10 ou 11 (x64).
- Para compilar: .NET SDK 10.0 (`dotnet --list-sdks` deve mostrar 10.x).
- Para só testar: use o executável publicado (abaixo), sem SDK.

## Executável para testes
Gerar:
```bash
dotnet publish src/BrakeTrainer.App/BrakeTrainer.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish/win-x64
```
Rodar: abra `publish/win-x64/BrakeTrainer.App.exe`. Mantenha a pasta `Exercises` ao lado do `.exe`. O Windows pode avisar que o aplicativo não é reconhecido, porque o build não é assinado. Detalhes em [docs/executavel.md](docs/executavel.md).

## Compilar e testar (código-fonte)
```bash
dotnet build BrakeTrainerPro.slnx
dotnet test BrakeTrainerPro.slnx
```
Para rodar o teste com um arquivo `.ibt` real, defina a variável `BTP_IBT_SAMPLE` com o caminho do arquivo antes de executar `dotnet test`. Sem ela, esse teste é ignorado.

Executar em modo de desenvolvimento:
```bash
dotnet run --project src/BrakeTrainer.App
```

## Primeiros passos
1. Conecte o pedal ou volante e clique em **Atualizar** em Dispositivos. Selecione o dispositivo.
2. Escolha o eixo do freio (o que muda quando você pisa) e o tipo de sensor.
3. Calibre: pise o pedal até o fim, segure e solte. Salve o perfil.
4. Sem pedal? Use **Modo demo (simulado)**.
5. Em Treino, escolha um exercício e clique em **Iniciar treino**. Ligue o modo prova ou memória se quiser.

## Onde ficam os dados
Tudo fica em `%LOCALAPPDATA%\BrakeTrainerPro\`:
- `profiles.json`: perfis de dispositivo e calibração.
- `brake-trainer.db`: histórico.
- `ajustes-exercicios.json`: ajustes feitos nos exercícios.
- `trechos\<pista>\`: trechos importados de telemetria.
- `exports\`: CSVs exportados.

## Documentação
- [Decisões técnicas](docs/decisoes.md)
- [Roadmap](docs/roadmap.md)
- [Pendências e limitações](docs/pendencias.md)
- [Pontuação](docs/pontuacao.md) e [carreira](docs/carreira.md)
- [Exercícios](docs/exercicios.md) e [telemetria para trechos](docs/telemetria.md)
- [Diferenciais do arquivo 13](docs/arquivo-13-fases.md)

## Créditos e arquivos de terceiros
- **Carros:** o carro do mapa (`raceCarGreen_N.png`) e o carro da perspectiva (`raceCarGreen_rear.png`) são feitos a partir do modelo `raceCarGreen` do pacote *Racing Kit* da Kenney ([kenney.nl](https://kenney.nl)), licença CC0 (domínio público). O sprite de trás foi renderizado pela ferramenta em `tools/CarRender`. Arquivos em `src/BrakeTrainer.App/Assets/cars/`, com a licença original em `LICENSE-kenney.txt`.
- **Telemetria:** os trechos vêm de arquivos `.ibt` gravados pelo próprio usuário no iRacing. Nenhum arquivo de telemetria de terceiros é distribuído com o app.

## Licença
Este projeto é distribuído sob a [licença MIT](LICENSE). Copyright (c) 2026 k1ka0.
