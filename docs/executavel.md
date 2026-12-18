# Executável para testes

## Gerar
```
dotnet publish src/BrakeTrainer.App/BrakeTrainer.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish/win-x64
```
Depois, compacte a pasta `publish/win-x64` (ou use `publish/BrakeTrainerPro-win-x64.zip` gerado na mesma máquina).

## Usar
1. Extraia a pasta. Não separe o `BrakeTrainer.App.exe` da pasta `Exercises`: os exercícios são lidos dela.
2. Execute `BrakeTrainer.App.exe`. Não precisa instalar .NET.
3. Para testar sem pedal: Dispositivos → "Modo demo (simulado)".
4. Para testar com o pedal: Dispositivos → escolha o dispositivo e o eixo do freio, depois calibre (pise até o fim e solte).

## Dados do usuário
- Perfil, calibração, histórico e trechos importados ficam em `%LOCALAPPDATA%\BrakeTrainerPro\`.
- Para zerar tudo, apague essa pasta com o programa fechado.

## Limitações
- Build de teste, não assinado: o Windows pode mostrar aviso de aplicativo não reconhecido.
- Tamanho de ~145 MB por incluir o runtime do .NET.
- A pasta `publish/` não é versionada.
