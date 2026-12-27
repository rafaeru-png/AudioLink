# Histórico de versões

## 0.2.0 - mixer por aplicativo

- Lista de aplicativos do usuário com seleção individual e fader de 0-150%.
- Medidor por canal e soma PCM real antes do envio ao celular.
- Escuta local opcional do mesmo áudio que é enviado ao celular.
- Captura isolada baseada na API Process Loopback do Windows.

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
