# Histórico de versões

## Próxima release (local) - auditoria desktop e usabilidade multi-dispositivo

- **Desktop / Process Loopback**: corrigida atribuição do cliente COM em
  `ProcessLoopbackWaveIn`, flag `AUDCLNT_STREAMFLAGS_LOOPBACK` (`0x00020000`) e
  inicialização direta do formato sem `GetMixFormat`.
- **Mixer por aplicativo**: leitura thread-safe de ganho/seleção fora da UI
  thread, envio ativo pela ponte `NativeAudioBridgeClient`, limpeza correta de
  canais ao parar e suporte à escuta local no modo por aplicativo.
- **Interface Windows**: janela redimensionável até `760×540` (compatível com
  notebooks 1366×768 em 125%–150% DPI) e correção de acentuação/mojibake.
- **Mobile multi-dispositivo**: suporte simultâneo a até 4 celulares/tablets
  sem desconectar o aparelho anterior, reconexão limpa reaproveitando a câmera,
  botão `Alternar câmera` (frontal/traseira), *Screen Wake Lock*, botão
  `Compartilhar / Salvar` (Web Share API para iOS/Android), re-amostragem no
  `AudioWorklet` (44,1 kHz / 48 kHz) e ajuste de layout em paisagem.
- **Transporte**: encerramento imediato em conexões TCP `end` para propagar
  `native-ended` sem atraso; fatiamento de blocos PCM em pacotes de até 16 KB
  (evitando erro `1009` em 96/192 kHz), backpressure tolerante a Wi-Fi/TLS em
  `signaling.mjs` (descarta excesso acima de 128 KB e só encerra acima de
  512 KB) e reconexão automática da ponte nativa no Windows com registro de log.

## 0.2.3 - tutorial de primeira execução

- Tutorial guiado em quatro etapas na primeira abertura do programa.
- Botão `Tutorial` permanente para consultar novamente as instruções.
- Orientações sobre áudio, QR Code, permissão de câmera, gravação e solução
  de problemas básicos.

## 0.2.2 - QR Code de conexão

- A janela do AudioLink gera um QR Code a partir do mesmo link LAN seguro
  mostrado no campo de conexão.
- O QR Code só aparece quando o servidor encontra um endereço privado válido;
  ele não usa serviço externo nem envia o link para a nuvem.
- A imagem é gerada localmente e a dependência é incluída no pacote Windows.

## 0.2.0 - mixer por aplicativo

- Lista de aplicativos do usuário com seleção individual e fader de 0-150%.
- Medidor por canal e soma PCM real antes do envio ao celular.
- Escuta local opcional do mesmo áudio que é enviado ao celular.
- Captura isolada baseada na API Process Loopback do Windows.

## 0.2.4 - auditoria desktop e usabilidade multi-dispositivo

- Correções do Process Loopback e do ciclo de vida do mixer por aplicativo.
- Mixer por aplicativo com estado thread-safe, descarte correto e escuta local.
- Suporte a até 4 celulares simultâneos, reconexão, alternância de câmera,
  Wake Lock, re-amostragem de áudio e compartilhamento da gravação.
- Janela Windows com tamanho mínimo mais compatível e textos revisados.

### Limites conhecidos

- A captura individual exige Windows build 20348 ou superior; em builds
  anteriores, o mix geral continua disponível.
- Chrome, Opera e outros aplicativos multiprocesso precisam ser validados no
  computador específico, pois a seleção representa uma árvore de processo.
- Esta versão ainda é uma etapa Windows; Android/iOS nativos e USB direto não
  fazem parte desta release.

## 0.1.0 — primeira release

- Aplicativo Windows com captura real do som que sai do computador.
- Opção para somar um microfone, interface USB ou instrumento conectado ao PC.
- Envio direto do áudio pela rede local para o navegador do celular.
- Link e código de conexão exibidos pelo próprio programa Windows.
- Câmera, indicador de gravação, contador e download do arquivo no celular.
- Pacote Windows x64 autocontido, com .NET e Node.js incluídos.

### Limites conhecidos

- Esta é a primeira versão funcional para validação em rede local.
- A câmera e a gravação dependem do navegador e do aparelho usados.
- O certificado HTTPS local é de desenvolvimento e pode pedir confirmação no celular.
- Captura isolada por aplicativo, ASIO, USB direto e aplicativos nativos Android/iOS
  ainda não fazem parte desta release.
