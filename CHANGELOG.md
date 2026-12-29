# Histórico de versões

## PrÃ³xima release - tutorial de primeira execuÃ§Ã£o

- Tutorial guiado em quatro etapas na primeira abertura do programa.
- BotÃ£o `Tutorial` permanente para consultar novamente as instruÃ§Ãµes.
- OrientaÃ§Ãµes sobre Ã¡udio, QR Code, permissÃ£o de cÃ¢mera, gravaÃ§Ã£o e soluÃ§Ã£o
  de problemas bÃ¡sicos.

## 0.2.2 - QR Code de conexÃ£o

- A janela do AudioLink gera um QR Code a partir do mesmo link LAN seguro
  mostrado no campo de conexÃ£o.
- O QR Code sÃ³ aparece quando o servidor encontra um endereÃ§o privado vÃ¡lido;
  ele nÃ£o usa serviÃ§o externo nem envia o link para a nuvem.
- A imagem Ã© gerada localmente e a dependÃªncia Ã© incluÃ­da no pacote Windows.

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
