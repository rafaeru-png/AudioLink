# AudioLink

O AudioLink envia para o celular o áudio que sai do computador e deixa o
celular cuidar da câmera e da gravação. É pensado para músicos e criadores que
querem gravar, por exemplo, um instrumento ligado à interface junto com uma
música, vídeo ou aplicativo que esteja tocando no PC.

O caminho principal é simples: o programa Windows mistura o áudio, mostra um
link para o celular e envia o resultado pela rede local. O vídeo e o arquivo
final ficam no próprio celular.

> A versão atual é uma primeira release funcional para Windows e navegador
> móvel. Ela ainda não é a versão final com captura isolada por aplicativo,
> Android/iOS nativos ou USB direto.

## Baixar e usar

1. Abra a área **Releases** deste repositório e baixe o pacote mais recente
   (`AudioLink-vX.Y.Z-win-x64.zip`).
2. Extraia o ZIP para uma pasta local.
3. Abra `AudioLink.exe`.
4. Coloque o computador e o celular na mesma rede Wi-Fi.
5. Escolha o áudio, clique em `Iniciar áudio` e abra no celular o link (ou
   escaneie o QR Code) exibido pelo programa.
6. No celular, informe o código (já preenchido pelo link/QR), autorize a câmera,
   toque em `Conectar` e depois em `Iniciar gravação`.

O pacote Windows já inclui o runtime do .NET e uma cópia do Node.js usada pelo
servidor local. Para usar a release, não é necessário instalar esses componentes
separadamente.

O passo a passo completo está em [`docs/GUIA_DE_USO.md`](docs/GUIA_DE_USO.md).
As recomendações e limites de segurança estão em [`SECURITY.md`](SECURITY.md).

## Escolher o áudio

- **Som do computador**: envia a saída geral do Windows — músicas, vídeos e
  aplicativos que estejam tocando nessa saída.
- **Computador + microfone ou interface**: soma uma entrada física, como voz,
  baixo, instrumento, microfone ou interface USB.

O controle `Volume enviado` altera somente o áudio encaminhado para o celular;
ele não muda o volume geral do Windows.

## Mixer por aplicativo e monitoramento

Ative `Separar volumes por aplicativo` para marcar aplicativos individualmente
e ajustar cada fader sem alterar o volume global do Windows. Este modo exige
Windows build 20348 ou superior; em sistemas antigos, use o som geral.

Marque `Ouvir o áudio enviado neste computador` para monitorar localmente o
mesmo mix que chega ao celular. Use fones para evitar microfonia.

## Requisitos da release

- Windows 10 ou 11 x64.
- Computador e celular na mesma rede Wi-Fi privada.
- Navegador atualizado com suporte à câmera e à gravação local.
- Permissão de câmera no navegador do celular.

O AudioLink usa HTTPS local para que o navegador permita a câmera. Como a
primeira versão cria um certificado de desenvolvimento, o celular pode mostrar
um aviso na primeira abertura do link. O áudio não sai da rede local.

## Se algo não funcionar

- Não abra `127.0.0.1` no celular. Esse endereço aponta para o próprio telefone;
  use o link com o endereço da rede mostrado pelo AudioLink.
- Confirme que os dois aparelhos estão na mesma rede e que ela não é uma rede de
  visitantes com isolamento entre dispositivos.
- Se o link não aparecer, clique em `Atualizar` na área do celular.
- Se a câmera não for solicitada, feche a página, abra o link novamente e
  permita a câmera.
- Se o áudio não chegar, clique em `Iniciar áudio` no PC antes de iniciar a
  gravação no celular.
- Se o Windows perguntar sobre a rede, permita o AudioLink somente em redes
  privadas. O projeto não precisa ser aberto para a internet.

## Desenvolvimento

O projeto é uma solução C#/.NET 8 com WPF e NAudio para o Windows, acompanhada
de um servidor local Node.js que entrega a página do celular.

### Testes JavaScript

Na raiz do projeto:

```powershell
npm.cmd test
```

### Build Windows

Com o SDK .NET 8 instalado:

```powershell
dotnet restore .\AudioLink.sln
dotnet build .\AudioLink.sln --no-restore
```

Em um ambiente de desenvolvimento, a página local pode ser aberta com:

```powershell
npm.cmd run demo
```

O uso normal não precisa abrir essa página: o `AudioLink.exe` inicia o servidor
local e mostra o link do celular. A página web continua no repositório para
diagnóstico e testes do transporte.

### Gerar o pacote Windows

O script abaixo publica uma versão autocontida, copia o servidor, inclui o
runtime Node.js disponível na máquina e cria o ZIP com checksum:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-release.ps1 -Version 0.1.0
```

Os arquivos são gerados em `dist/`, que não entra no Git. O pacote usa a
arquitetura `win-x64` e exige uma máquina Windows para executar o aplicativo.

## Diagnóstico de conexão do celular

Na janela do AudioLink, use `Testar conexão`. Ele consulta o servidor local e
depois abre a página do telefone pelo próprio endereço da rede, confirmando o
caminho LAN fora do `127.0.0.1`.

Se o teste local funcionar, mas o telefone não abrir o link, use `Liberar rede
privada`. O botão pede confirmação de administrador e cria uma regra somente
para a porta do AudioLink no perfil de firewall `Private`; não libera o
programa para redes públicas ou para a internet.

Se ainda não abrir, confirme que os aparelhos não estão em rede de visitantes
ou com isolamento de clientes. O endereço correto deve começar com `192.168.x.x`,
`10.x.x.x` ou `172.16.x.x` até `172.31.x.x`.

## QR Code de conexão

Quando o link estiver pronto, o AudioLink também mostra um QR Code. No celular,
abra a câmera e aponte para o código; ele contém exatamente o mesmo endereço
seguro exibido no campo de conexão. O QR é gerado no próprio PC e não usa
serviço externo.

## Tutorial dentro do programa

Na primeira abertura, o AudioLink mostra um tutorial com o passo a passo de
preparação do áudio, conexão pelo QR Code e gravação. Depois, ele fica
disponível no botão `Tutorial` no topo da janela. O tutorial não altera as
configurações e pode ser fechado a qualquer momento.

## Suporte multi-dispositivo no celular

- **Múltiplos aparelhos na mesma sessão**: até 4 celulares ou tablets na mesma
  rede local podem receber o mesmo áudio do PC simultaneamente sem derrubar a
  conexão uns dos outros.
- **Reconexão sem recarregar**: se a conexão cair ou o áudio do PC for
  reiniciado, o botão `Reconectar` restabelece o fluxo reaproveitando a câmera
  já autorizada.
- **Câmera frontal e traseira**: use `Alternar câmera` antes de iniciar a
  gravação.
- **Tela ativa e compatibilidade de áudio**: a página solicita *Screen Wake
  Lock* durante a sessão para evitar que a tela apague, e o `AudioWorklet` faz
  re-amostragem automática quando o aparelho opera em taxa diferente (ex.:
  44,1 kHz vs. 48 kHz).
- **Salvar no Android e iOS**: além do botão `Baixar gravação`, aparelhos com
  suporte à Web Share API exibem `Compartilhar / Salvar` para enviar o vídeo
  direto para a galeria/arquivos.

## Release 0.2.5

Esta release inclui a correção da ponte de áudio que podia deixar o celular
preso em `áudio do PC: aguardando`. O envio agora fatia blocos PCM grandes,
tolera backpressure temporário de Wi-Fi/TLS e tenta reconectar automaticamente
a ponte nativa quando a conexão cai. Também foram adicionados logs de falha e
uma mensagem clara quando a ponte não consegue se preparar.

Foram executados `dotnet build` e `npm.cmd test`. A validação física em
Windows 11, Android e iPhone continua necessária para confirmar Process
Loopback e gravação A/V em aparelhos reais.

## Release 0.2.4

Esta release reúne as correções da auditoria desktop e o suporte a múltiplos
celulares. Foram executados `dotnet build` e `npm.cmd test`, com 13/13 testes
aprovados. A validação física em Windows 11, Android e iPhone continua
necessária para confirmar Process Loopback e gravação A/V.

## Estado conhecido

Já está implementado e verificável:

- captura real da saída geral do computador;
- captura de uma entrada física WASAPI e soma ao áudio do PC;
- medidores de nível, volume final e escuta local no programa Windows;
- base corrigida do mixer por aplicativo (Process Loopback, thread-safety de
  ganho/seleção, envio pela ponte e descarte de canais);
- janela desktop ajustada para telas menores (`760×540` mínimo);
- pareamento por código/QR Code e envio direto de PCM pela rede local para até
  4 dispositivos simultâneos;
- câmera (frontal/traseira), indicador de gravação, contador, Wake Lock,
  download e compartilhamento no celular;
- diagnóstico de rede (`Testar conexão`), liberação de firewall privada e
  tutorial de primeira execução;
- pacote Windows autocontido para release.

Ainda depende de validação em aparelhos e cenários reais:

- captura isolada por aplicativo em Windows 11 / build 20348+ real (o ambiente
  de desenvolvimento está em Windows 10 build 19045);
- taxa de quadros, certificado HTTPS local e sincronização A/V no arquivo final
  em Android e iPhone físicos;
- latência, perda de pacotes e deriva em diferentes redes Wi-Fi;
- ASIO, USB direto, aplicativos nativos Android/iOS, biblioteca/galeria nativa e
  instalador assinado.

> **Status da release**: `v0.2.5` contém as correções mais recentes da ponte
> PCM, incluindo fatiamento de 16 KB, tolerância a backpressure Wi-Fi/TLS e
> auto-reconexão. Os testes automatizados e o build foram executados antes da
> publicação. A validação física em dispositivos reais continua pendente.

Esses limites são mantidos explícitos para não confundir uma medição visual ou
um teste de rede local com suporte universal. A especificação completa está em
[`specs.md`](specs.md), as decisões técnicas em [`docs/decisions`](docs/decisions)
e o histórico de execução em [`docs/progress.md`](docs/progress.md).

## Licença

Nenhuma licença de redistribuição foi atribuída nesta primeira preparação. Se o
repositório for publicado como código aberto, a licença deve ser escolhida pelo
responsável pelo projeto antes de aceitar contribuições ou redistribuições.
