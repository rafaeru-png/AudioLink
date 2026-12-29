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

1. Abra a área **Releases** deste repositório e baixe
   `AudioLink-v0.2.0-win-x64.zip`.
2. Extraia o ZIP para uma pasta local.
3. Abra `AudioLink.exe`.
4. Coloque o computador e o celular na mesma rede Wi-Fi.
5. Escolha o áudio, clique em `Iniciar áudio` e abra no celular o link exibido
   pelo programa.
6. No celular, informe o código, autorize a câmera, toque em `Conectar` e
   depois em `Iniciar gravação`.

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

## QR Code de conexÃ£o

Quando o link estiver pronto, o AudioLink tambÃ©m mostra um QR Code. No celular,
abra a cÃ¢mera e aponte para o cÃ³digo; ele contÃ©m exatamente o mesmo endereÃ§o
seguro exibido no campo de conexÃ£o. O QR Ã© gerado no prÃ³prio PC e nÃ£o usa
serviÃ§o externo.

## Tutorial dentro do programa

Na primeira abertura, o AudioLink mostra um tutorial com o passo a passo de
preparaÃ§Ã£o do Ã¡udio, conexÃ£o pelo QR Code e gravaÃ§Ã£o. Depois, ele fica
disponÃ­vel no botÃ£o `Tutorial` no topo da janela. O tutorial nÃ£o altera as
configuraÃ§Ãµes e pode ser fechado a qualquer momento.

## Estado conhecido

Já está implementado e verificável:

- captura real da saída geral do computador;
- captura de uma entrada física WASAPI e soma ao áudio do PC;
- medidores de nível e volume final no programa Windows;
- pareamento por código e envio direto de PCM pela rede local;
- câmera, indicador de gravação, contador e download no celular;
- pacote Windows autocontido para a primeira release.

Ainda depende de validação em aparelhos e cenários reais:

- taxa de quadros e sincronização A/V no arquivo final em Android e iPhone;
- latência, perda de pacotes e deriva em diferentes redes;
- captura isolada por aplicativo, ASIO, USB direto e aplicativos nativos;
- biblioteca/galeria nativa e instalador assinado.

Esses limites são mantidos explícitos para não confundir uma medição visual ou
um teste de rede local com suporte universal. A especificação completa está em
[`specs.md`](specs.md), as decisões técnicas em [`docs/decisions`](docs/decisions)
e o histórico de execução em [`docs/progress.md`](docs/progress.md).

## Licença

Nenhuma licença de redistribuição foi atribuída nesta primeira preparação. Se o
repositório for publicado como código aberto, a licença deve ser escolhida pelo
responsável pelo projeto antes de aceitar contribuições ou redistribuições.
