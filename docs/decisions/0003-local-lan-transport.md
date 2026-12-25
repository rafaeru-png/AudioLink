# ADR-0003 — Transporte local PC → celular

## Contexto

O objetivo do projeto é deixar o PC responsável pelo mix e usar o celular como câmera, recebendo o áudio já mixado e gravando as duas trilhas juntas. A experiência desejada é sem fio e dentro da rede local, sem depender de um provedor externo.

## Decisão

O primeiro vertical slice de transporte usa:

- `MediaStreamAudioDestinationNode` no PC para expor o mix pós-proteção;
- `RTCPeerConnection` com `iceServers: []`, priorizando candidatos host dentro da LAN;
- WebSocket no próprio servidor AudioLink apenas para sinalização (`offer`, `answer`, ICE e controles);
- um código de pareamento de seis dígitos, com no máximo uma sessão `pc` e uma sessão `phone` por servidor;
- câmera local no telefone e `MediaRecorder` para combinar vídeo local com a trilha de áudio recebida;
- HTTP para desenvolvimento de sinalização e HTTPS para liberar a câmera em aparelho real.

## Por que esta decisão

WebRTC já transporta trilhas de mídia e apresenta a trilha remota no receptor, o que permite manter o servidor fora do caminho dos dados de áudio. A página do telefone pode consumir a câmera e o áudio remoto como `MediaStream` e gravar o resultado localmente. O desenho também deixa a sinalização simples o suficiente para ser substituída futuramente por um cliente Android/iOS nativo sem misturar protocolo de controle com o DSP.

## Limites aceitos

- WebRTC não significa latência zero. O atraso depende do rádio Wi‑Fi, interferência, distância, buffers e codec do aparelho.
- O indicador atual é RTT do par ICE, não latência de áudio de uma ponta à outra e não sincronização A/V.
- `iceServers: []` atende o cenário LAN, mas não atravessa redes diferentes, CGNAT ou bloqueios de firewall.
- O vertical slice transporta o mix disponível na demo. Ele não captura automaticamente Spotify, YouTube Music, Moises ou o reprodutor do Windows; isso continua dependente do adaptador nativo WASAPI/Process Loopback.
- Certificado autoassinado serve para desenvolvimento, mas não é uma solução de confiança para distribuição. Em aparelho real, deve ser aceito/instalado conscientemente ou substituído por certificado confiável.

## Evidência

- `tests/signaling.test.mjs` cobre pareamento, encaminhamento de sinalização e controle.
- `docs/progress.md` registra os testes HTTP/HTTPS, a validação visual e as pendências de aparelho físico.
