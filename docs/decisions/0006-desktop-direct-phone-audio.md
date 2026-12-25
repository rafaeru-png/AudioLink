# Decisão 0006 — áudio direto do programa Windows para o celular

## Contexto

A primeira fatia de transporte usava a janela WPF para capturar o áudio, uma
página do AudioLink no navegador do PC para criar o fluxo WebRTC e a página do
celular para gravar. Isso funcionava, mas obrigava o usuário a operar duas
interfaces no computador e deixava a conexão dependente de uma etapa que não
fazia parte do produto final.

## Opções consideradas

1. Embutir um WebView2 no WPF e manter o transporte WebRTC dentro da janela.
2. Fazer o WPF entregar PCM diretamente ao celular por uma ponte WebSocket
   autenticada pelo código de pareamento.

## Escolha

Adotar a opção 2 nesta etapa. O WPF continua capturando e misturando o áudio
real; o servidor local encaminha os blocos float32 para o papel `phone`; o
celular reconstrói a trilha com Web Audio e a combina com a câmera usando
`MediaRecorder`.

## Motivos

- Remove a página intermediária do fluxo normal sem introduzir uma dependência
  pesada ou um runtime adicional no executável Windows.
- Mantém o áudio dentro da rede local e conserva o código de pareamento.
- Permite testar o protocolo sem fingir que uma página do PC é o produto final.
- Deixa a escolha de WebView2 ou de um cliente nativo para uma etapa posterior,
  quando houver uma necessidade comprovada de codec, jitter buffer ou controles
  mais avançados.

## Impacto e limites

- PCM sem compressão usa mais banda que Opus; a implementação deve continuar
  limitada à rede local e precisa de medição real de perda e latência.
- A reconstrução inicial usa `AudioBufferSourceNode` com uma pequena margem de
  agendamento para tolerar variações de chegada. Isso é um buffer de engenharia,
  não uma promessa de latência zero.
- A gravação no aparelho físico ainda é obrigatória para validar câmera,
  permissões, formato do arquivo, sincronização e comportamento de suspensão do
  navegador.
- A página do PC permanece no repositório como prévia/diagnóstico, mas não é
  mais anunciada pela interface Windows como parte do uso normal.
