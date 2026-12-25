# Guia rápido do AudioLink

O AudioLink envia para o celular o áudio que sai do computador. O celular usa a
câmera e salva a gravação localmente. Se necessário, o programa também soma um
microfone, uma interface USB ou um instrumento conectado ao PC.

## Antes de começar

- Use Windows 10 ou 11 de 64 bits.
- Conecte o computador e o celular à mesma rede Wi-Fi privada.
- Use um navegador atualizado no celular.
- Deixe a câmera disponível para o navegador.

O pacote da release já inclui os componentes necessários no Windows. Não é
preciso instalar Node.js ou o .NET para usar o arquivo `AudioLink.exe` do pacote.

## Primeira gravação

1. Extraia o arquivo ZIP para uma pasta normal do computador. Não execute o
   programa de dentro do ZIP.
2. Abra `AudioLink.exe`.
3. Escolha uma opção:
   - `Som do computador` para enviar músicas, vídeos e aplicativos que estejam
     tocando no PC.
   - `Computador + microfone ou interface` para incluir voz, baixo, instrumento
     ou outra entrada. Depois, escolha a entrada na lista.
4. Clique em `Iniciar áudio`.
5. Abra no celular o link exibido em `Abra o link no celular`. O botão `Copiar
   link` envia o endereço para a área de transferência.
6. Se o navegador avisar sobre o certificado local, confirme a abertura para
   continuar. Esse aviso aparece porque a primeira versão usa HTTPS local para
   liberar a câmera; o áudio continua dentro da rede local.
7. Informe o código exibido pelo programa, autorize a câmera e toque em
   `Conectar`.
8. Espere o indicador mostrar que o áudio do PC foi recebido. Toque em
   `Iniciar gravação`.
9. Para terminar, toque em `Parar gravação` e espere o botão `Baixar gravação`
   aparecer. Baixe ou compartilhe o arquivo antes de fechar a página.

## O que cada opção faz

`Som do computador` captura a saída geral selecionada pelo Windows. Portanto,
qualquer música, vídeo ou aplicativo que estiver saindo por essa saída pode
entrar na gravação.

`Computador + microfone ou interface` soma uma entrada física ao som do PC. O
volume final pode ser ajustado no controle `Volume enviado` sem alterar o volume
geral do Windows.

## Se não conectar

- Confirme que os dois aparelhos estão na mesma rede Wi-Fi. Redes de visitantes
  podem impedir que os dispositivos se encontrem.
- Não use o endereço `127.0.0.1` no celular. Esse endereço aponta para o próprio
  telefone; use o link com o endereço da rede mostrado pelo AudioLink.
- Se o link não abrir, clique em `Atualizar` no programa e copie o novo endereço.
- Se a câmera não aparecer, feche a página, abra o link novamente e permita a
  câmera quando o navegador perguntar.
- Verifique se o Windows Firewall permitiu o AudioLink na rede privada. Não é
  necessário liberar o programa para a internet pública.
- Inicie o áudio no PC antes de tocar em `Iniciar gravação` no celular.

## Para encerrar

Baixe a gravação, pare o áudio no AudioLink e feche o programa. O servidor local
é encerrado junto com a janela; nenhum áudio ou vídeo é enviado para a nuvem.
