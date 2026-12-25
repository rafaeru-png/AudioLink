# Segurança e privacidade

O AudioLink foi desenhado para uma sessão local entre um computador e um
celular. Ele não usa nuvem, não envia áudio ou vídeo a terceiros e não deve ser
publicado na internet, receber encaminhamento de porta ou ser usado em uma
rede Wi-Fi pública.

## Proteções desta versão

- O servidor usa HTTPS quando é aberto para a rede local.
- O código de pareamento é gerado aleatoriamente a cada execução, salvo quando
  um código foi fornecido explicitamente para teste.
- O código é exigido na sinalização e no canal de áudio do celular.
- Tentativas inválidas repetidas são temporariamente bloqueadas por endereço.
- A API que revela a sessão e a página de controle do PC só respondem ao
  próprio computador.
- A ponte que leva o áudio do Windows ao servidor aceita somente loopback.
- O WebSocket limita mensagens, blocos PCM, tipos de comando e origem do
  navegador. Conexões lentas são encerradas para evitar acumular dados na
  memória.
- O servidor entrega apenas os arquivos públicos necessários ao fluxo do
  celular e envia cabeçalhos básicos de CSP, `nosniff`, Referrer Policy e
  Permissions Policy.
- Ao fechar normalmente o programa Windows, o servidor iniciado por ele também
  é encerrado.

## Limites conhecidos

- O pareamento ainda usa seis dígitos. Ele é adequado para uma sessão local,
  mas não é uma identidade forte nem substitui autenticação de conta.
- O certificado HTTPS da primeira release é autoassinado e criado localmente.
  O navegador pode pedir confirmação no primeiro acesso. Em uma rede hostil,
  não confirme um certificado inesperado e não use o AudioLink até estar em uma
  rede privada confiável.
- O link do celular contém o código de pareamento. Não publique esse link,
  não o envie a pessoas não autorizadas e gere uma nova sessão se ele for
  exposto.
- O executável da primeira release não é assinado por código. O Windows pode
  mostrar um aviso SmartScreen; baixe o ZIP somente da release do repositório e
  confira o arquivo `.sha256` antes de executar.
- Se o programa for encerrado à força ou o Windows terminar o processo, um
  servidor já iniciado pode permanecer por alguns instantes. Feche a sessão e
  confirme no firewall/processos se isso acontecer.

## Uso seguro

1. Use uma rede Wi-Fi privada, sem isolamento entre os dispositivos.
2. No firewall do Windows, permita o AudioLink somente em redes privadas.
3. Não abra a porta do AudioLink para a internet e não use encaminhamento de
   porta no roteador.
4. Feche o programa depois de baixar a gravação.
5. Se o código ou o link forem compartilhados por engano, feche e abra o
   AudioLink para criar uma nova sessão.

## Relato de vulnerabilidade

Não publique tokens, links de pareamento, gravações ou detalhes de exploração
em uma issue pública. Até que um canal privado de segurança seja configurado,
contate o responsável pelo projeto diretamente pelo perfil do GitHub e informe
uma forma segura de retorno, a versão, o sistema operacional e os passos para
reproduzir o problema.
