# BRAKE TRAINER PRO

Treinador de frenagem para Sim Racing: exercícios, pontuação e evolução do piloto.
Hoje está na **Fase 1**: detectar o pedal, escolher o eixo do freio, ver a pressão em tempo real e calibrar.

## Requisitos
- Windows 10 ou 11 (x64)
- .NET SDK 10.0 (`dotnet --list-sdks` deve mostrar 10.x)

## Compilar e testar
```bash
dotnet build BrakeTrainerPro.slnx
dotnet test BrakeTrainerPro.slnx
```

## Executar
```bash
dotnet run --project src/BrakeTrainer.App
```
Ou abra `BrakeTrainerPro.slnx` no Visual Studio 2022 atualizado com suporte a .NET 10 / Rider e pressione F5.

## Usar a Fase 1
1. Conecte o pedal ou volante e clique em **Atualizar**. Selecione o dispositivo.
2. No painel **Eixo do freio**, escolha o eixo que muda quando você pressiona o pedal (os valores brutos de todos os eixos aparecem abaixo).
3. Escolha o **tipo de sensor**: potenciômetro (posição) ou célula de carga (força).
4. Calibre: solte o pedal e clique em **Capturar repouso (0%)**; pressione até o fim e clique em **Capturar curso total (100%)**. Ajuste as zonas mortas e a inversão se precisar.
5. Clique em **Salvar perfil deste dispositivo**. Na próxima conexão, o perfil é carregado.
6. Sem pedal? Clique em **Modo demo**. Esse modo é simulado e aparece identificado como tal.

Os perfis ficam em `%LOCALAPPDATA%\BrakeTrainerPro\profiles.json`.

## Documentação
- [Decisões técnicas](docs/decisoes.md)
- [Roadmap](docs/roadmap.md)
- [Pendências e limitações](docs/pendencias.md)
