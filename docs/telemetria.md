# Telemetria para trechos de pista

## Como importar
1. Na Biblioteca, clique em **Importar telemetria (.ibt)** e escolha um arquivo `.ibt`.
2. O app usa a primeira volta completa que tenha frenagem e cria um exercício por frenagem.
3. Os trechos ficam em `%LOCALAPPDATA%\BrakeTrainerPro\trechos\<pista>\` e aparecem na Biblioteca como "<pista>: frenagem N".

O nome da pista sai do arquivo do iRacing (`carro_pista data hora.ibt`).

## Qual volta é importada
- A volta mais rápida entre as voltas limpas do arquivo (D32). Voltas com salto de posição, que misturam passagens, são descartadas.
- A mensagem de importação mostra o número da volta e o tempo usado.
- Importações antigas podem ter sido feitas com outra volta. Reimporte para usar a mais rápida.

## Mapa e replay
- Ao importar, o app também grava o traçado da volta em `%LOCALAPPDATA%\BrakeTrainerPro\tracados\<pista>.json`.
- Em Treino, um treino importado mostra o mapa acima do gráfico e o botão **Replay da frenagem**.
- Precisa do canal de posição GPS (Lat/Lon) e da distância na volta (LapDist). Arquivos sem eles importam os trechos, mas sem mapa.
- Importações feitas antes desta etapa não têm mapa: importe o arquivo de novo.

## Gravar seus próprios arquivos (iRacing)
- Pressione **Alt+L** no simulador para ligar o registro de telemetria.
- A cada vez que você entra no carro, um arquivo novo é salvo em `Documents\iRacing\telemetry`.

## Fontes públicas verificadas
| Fonte | O que é | O que confirmei |
|---|---|---|
| https://ir-core-sites.iracing.com/members/atlas/atlas_quickstart.pdf | Guia oficial do iRacing para o ATLAS | Cita um arquivo de exemplo oficial (`mx5 cup_okayama full 2011-05-13 10-29-42.ibt`) e explica como gravar. Não confirmei o download direto do arquivo. |
| https://github.com/racedirector/iracing.rs | Ferramentas em Rust para ler `.ibt` | Documenta capturas reais de simulador (Donington, Bristol, Interlagos) e tem uma pasta `test-data`. Não baixei os arquivos. Verifique a licença antes de usar. |
| https://github.com/teamjorge/ibt | Biblioteca em Go para ler `.ibt` (Apache-2.0) | Referência do formato. Não traz arquivos de corrida. |
| https://iracingdata.com/telemetry | Busca de voltas compartilhadas por pilotos | Permite pesquisar voltas por carro, pista e piloto (quem aceitou compartilhar). Não confirmei se dá para baixar o arquivo `.ibt`. |

## Limites
- Arquivos de outros pilotos são de quem os gerou. O app importa o arquivo que você tem; não distribui arquivos de terceiros.
- A amostragem do iRacing é de 60 Hz. Basta para a forma da curva de freio.
- O formato é do iRacing. Outros simuladores precisarão de outro leitor.
