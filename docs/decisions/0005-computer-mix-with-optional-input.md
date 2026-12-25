# Decisão 0005 — saída geral do computador com entrada física opcional

## Contexto

O objetivo confirmado pelo usuário é gravar com a câmera do celular enquanto o
PC reúne o áudio que já está sendo reproduzido e, opcionalmente, o baixo,
microfone ou interface conectados ao computador. A seleção de aplicativos
separados não é necessária para essa experiência e tornava a tela mais difícil
de entender.

## Escolha

- A experiência normal oferece somente duas opções: `Som do computador` e
  `Computador + microfone ou interface`.
- `WasapiLoopbackCapture` continua sendo a origem do som geral do computador.
- Quando a segunda opção é usada, `WasapiCapture` abre a entrada física escolhida
  na janela Windows, converte taxa de amostragem e canais para o formato da
  saída do computador e soma os sinais em uma fila curta.
- O mix resultante é o único áudio enviado à página e, depois, ao celular.
- O catálogo de aplicativos e a captura individual permanecem como base futura,
  mas não são exibidos no fluxo normal.

## Impacto e limites

Essa decisão elimina a seleção manual de abas, aplicativos e fontes duplicadas.
O som precisa sair pelo endpoint padrão de reprodução do Windows para entrar no
mix; aplicativos encaminhados para outro endpoint não serão incluídos. A
entrada física usa WASAPI compartilhado. ASIO, correção de drift entre relógios
e sincronização final de câmera/áudio continuam dependentes de validação em
hardware real.
