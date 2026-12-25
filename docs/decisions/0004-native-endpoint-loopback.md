# Decisão 0004 — captura nativa do endpoint antes do isolamento por aplicativo

## Contexto

O navegador não pode abrir automaticamente o mix geral do Windows. `getDisplayMedia`
depende de uma superfície escolhida pelo usuário e, por isso, não atende ao fluxo
do baixista que quer manter Spotify/YouTube/Moises/Reaper no PC e usar o celular
apenas como câmera e gravador.

## Escolha

- Usar `WasapiLoopbackCapture` no aplicativo WPF para capturar o endpoint de
  renderização padrão do Windows.
- Converter os buffers WASAPI para float32 intercalado em uma fila limitada,
  mantendo o callback de captura livre de bloqueios de rede e UI.
- Enviar os blocos por WebSocket somente para o servidor local do AudioLink.
  O navegador autorizado pelo código de pareamento recebe o PCM e o conecta ao
  `MediaStreamAudioDestinationNode` que já alimenta o WebRTC para o celular.
- Manter Process Loopback como uma segunda etapa. Ele isola aplicativos, mas esta
  máquina está no Windows build 19045 e não atende ao build mínimo documentado
  para essa API.

## Impacto e limite

O áudio geral do PC agora pode ser capturado sem seleção de aba ou janela, com um
único canal lógico representando o endpoint. Isso não separa Spotify de Reaper:
para esse comportamento será necessário o adaptador Process Loopback em um Windows
compatível. A entrada física do baixo por WASAPI/ASIO ainda será integrada ao
mesmo grafo nativo; esta decisão trata primeiro o problema que estava impedindo
qualquer áudio do sistema de chegar ao celular.
