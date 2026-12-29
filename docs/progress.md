# Progresso da reconstrução AudioLink

## 2026-12-24 — baseline funcional demonstrável

### Requisitos tratados

- Fase 0: auditoria da pasta e reconstrução de baseline.
- Fase 1, parcialmente: catálogo demonstrativo com fontes selecionáveis, app silencioso visível e preservação da seleção ao atualizar.
- Fase 4, parcialmente: mixer PCM determinístico com ganho por canal, mute, medição pré/pós-fader, master e proteção contra valores fora de `[-1, 1]`.
- DESK-05, parcialmente: visual escuro/azul e estados explicitamente rotulados.

### Arquivos criados ou alterados

- `README.md`, `package.json` e `AudioLink.sln`.
- `demo/index.html`, `demo/styles.css`, `demo/app.js`, `demo/dsp.mjs`, `demo/server.mjs`.
- `tests/dsp.test.mjs` e `scripts/start-demo.ps1`.
- `src/AudioLink.Core/**`, `src/AudioLink.Audio/**`, `src/AudioLink.Windows/**`, `src/AudioLink.Desktop/**`.

### Comprovado

- Inventário recursivo encontrou 6 arquivos antes da reconstrução: 4 textos e 2 PNG; nenhum `.csproj`, `.sln`, XAML, código C# ou teste original.
- `dotnet --info` foi executado. Resultado: .NET host 10.0.15 e runtimes 8/9/10, mas nenhum SDK instalado.
- O Windows desta máquina é build 19045. A especificação documenta Process Loopback a partir de 20348; captura isolada não foi marcada como disponível.
- O motor JavaScript tem testes determinísticos para silêncio/dBFS, ganho 0/0,5/1, mute isolado, soma, master, clipping e finitude.
- A demonstração usa Web Audio API para gerar/processar PCM local e expõe medidores pré/pós-fader separados. O microfone é opcional e depende de permissão real do navegador.
- A demonstração foi aberta em `http://localhost:4173/`: o diagnóstico visual retornou `APROVADO`, o `AudioContext` ficou ativo e a interação do fader foi validada em 0% (pré-fader com sinal e pós-fader em `−∞ dBFS`) e 50% (pós-fader em torno de `−6 dBFS`).
- `npm.cmd test` passou com 5 testes; `node --check` passou para os módulos JavaScript do servidor, DSP, aplicação e testes.

### Não executado ou pendente

- Build/restore/teste C# WPF: não executado por ausência do SDK .NET/MSBuild.
- Captura real por processo: pendente; o host está abaixo do build mínimo documentado e o código original não veio na pasta.
- Captura de entradas WASAPI/ASIO, teste de isolamento entre apps, mix em hardware real, Wi‑Fi/USB, Android/iOS, gravação A/V, sincronização e instalador: pendentes.

### Decisões propostas

- Usar a demo local como superfície de entendimento e validação do motor, sem apresentá-la como captura de apps.
- Manter o núcleo DSP separado de WPF e da plataforma Windows.
- Usar float32, ganho linear por canal, medição pré e pós-fader e clamp explícito no master como primeira política verificável.

### Próximo passo concreto

Em uma máquina com .NET 8 SDK, executar restore/build da solução. Em Windows 11 build compatível, implementar e validar a ativação de Process Loopback com dois aplicativos reais, preservando o catálogo silencioso e o isolamento. Só depois iniciar transporte e mobile.

## 2026-12-24 — Fase 1 / identidade do seletor Windows

### Implementado

- `ProcessSourceCatalog` agora agrupa por caminho normalizado do executável e usa o nome apenas como fallback.
- Helpers e processos de infraestrutura comuns são excluídos no modo normal; aplicativos sem janela só entram quando `includeWindowless` é solicitado explicitamente.
- Cada grupo recebe ID estável derivado do grupo, sem usar PID como identidade persistida.
- `ProcessInstanceIdentity` registra PID, caminho e horário UTC de início; `SourceDescriptor.MatchesProcess` permite validar a instância antes de uma futura captura.
- `SourceSelectionState` mantém seleção por ID fora do snapshot, evitando que um refresh desmarque silenciosamente uma fonte temporariamente indisponível.
- Decisão registrada em `docs/decisions/0002-desktop-selector-identity.md`.

### Verificação

- `npm.cmd test`: 5 testes passaram.
- `node --check` passou para os módulos JavaScript existentes.
- `dotnet build .\AudioLink.sln --no-restore`: não executado com sucesso; o ambiente respondeu `No .NET SDKs were found`.

### Limite desta etapa

O catálogo agora tem uma base segura para seleção, mas ainda não captura áudio. A próxima etapa de produto é DESK-02: Process Loopback real, com isolamento comprovado entre dois aplicativos e tratamento de fechamento/reabertura. Ela exige SDK/build Windows compatível e não deve ser substituída por fixture.

## 2026-12-24 — NET-01 / NET-02 / MOB-01 vertical slice LAN

### Implementado

- `demo/signaling.mjs` implementa um servidor WebSocket local pequeno, com pareamento por código de seis dígitos, um papel `pc`, um papel `phone`, encaminhamento de `offer`, `answer`, ICE e controles de gravação.
- `demo/server.mjs` expõe `/api/session`, serve a página do telefone e aceita HTTP ou HTTPS com PFX/certificado + chave. O modo HTTPS de desenvolvimento é criado pelo `scripts/start-demo.ps1 -Https`.
- O grafo Web Audio conecta o master pós-proteção a `MediaStreamAudioDestinationNode`; a tela do PC envia esse stream por `RTCPeerConnection` com `iceServers: []`, mantendo a tentativa de conexão dentro da rede local.
- `demo/phone.html`, `demo/phone.css` e `demo/phone.js` pedem somente vídeo da câmera, recebem a trilha de áudio remota, juntam as trilhas e gravam localmente com `MediaRecorder`. O telefone não usa o próprio microfone nesta etapa.
- A demo ganhou seletor de entrada física. A entrada do baixo/interface pode ser escolhida como `getUserMedia` quando o navegador a expõe; fontes de aplicativos continuam explicitamente rotuladas como fixtures.
- `tests/signaling.test.mjs` valida pareamento, `peer-available`, encaminhamento de oferta e controle `recording-start`.

### Comprovado

- Rotas `GET /`, `/phone`, `/api/session`, `/styles.css` e `/phone.js` respondem `200` no servidor LAN; a proteção de caminho foi corrigida para o separador real do Windows.
- `npm.cmd test`: 6 testes passaram, incluindo o teste de sinalização WebSocket.
- `node --check` passou para `server.mjs`, `signaling.mjs`, `app.js` e `phone.js`.
- O navegador abriu a versão atualizada, iniciou o `AudioContext`, exibiu o código `303758`, mostrou o link LAN e ativou o estado `Sinalização pronta; aguardando o celular`.
- O servidor HTTPS de desenvolvimento subiu na porta de validação, serviu `/` e `/phone` com `200` e expôs `transportProtocol: "https"` / `secureContextRequiredForCamera: false` na API.

### Não afirmado como concluído

- O navegador de teste não foi usado para aceitar permissão de câmera nem substitui Android/iPhone físico. A etapa de gravação A/V precisa ser validada em pelo menos um Android e um iPhone.
- O `RTT` mostrado é indicador de ida e volta do par candidato WebRTC; ainda não existe uma medição de latência de áudio unidirecional nem de drift/sincronização A/V.
- O transporte atualmente envia o mix que a demo possui: fixtures e, opcionalmente, uma entrada real selecionada pelo navegador. A captura isolada de Spotify/YouTube Music/Moises/reprodutor do Windows permanece DESK-02 e requer WASAPI/Process Loopback nativo em ambiente Windows compatível.

### Próximo passo concreto

Validar o fluxo HTTPS em um aparelho real na mesma rede, registrar RTT, latência percebida e drift em 60 s, e em paralelo implementar o adaptador nativo de captura por processo quando houver Windows build/SDK compatíveis. Só depois escolher entre manter a página mobile como protótipo e criar o cliente Android/iOS nativo.

## 2026-12-25 — correção do acionamento da câmera no mobile

### Implementado

- Adicionada a função `setStatus` em `demo/phone.js`. O fluxo de conexão chamava essa função antes de `getUserMedia`, mas ela só existia no script da tela do PC; isso interrompia o clique em `Conectar` com `ReferenceError` e impedia qualquer pedido de permissão da câmera.

### Verificação

- `node --check demo/phone.js` passou.
- `npm.cmd test` passou com 6 testes.
- O servidor HTTPS existente continua respondendo `/phone` e `/phone.js` na porta 4179.

### Próximo teste manual

Recarregar a página do telefone, tocar em `Conectar` e confirmar que o navegador agora solicita a câmera. A validação final de permissão e gravação ainda depende do aparelho real.

## 2026-12-25 — ponte experimental para áudio real do sistema

### Implementado

- Adicionada a fonte `Áudio do sistema` em `demo/app.js` e na tela do mixer.
- A fonte usa `getDisplayMedia({ video: true, audio: true })`, descarta a trilha de vídeo e injeta a trilha de áudio real no mixer Web Audio. Chrome/Edge podem pedir a seleção de tela/aba e o compartilhamento de áudio do sistema.
- A fonte é explicitamente marcada como experimental; ela não substitui a captura nativa automática por aplicativo via Process Loopback.

### Verificação

- `node --check demo/app.js`, `node --check demo/phone.js` e `npm.cmd test` foram executados; os 6 testes passaram.
- O teste manual precisa selecionar `Áudio do sistema`, iniciar o áudio e confirmar a opção de compartilhar áudio na janela do navegador.

## 2026-12-25 — separação explícita entre fixtures e áudio real

### Implementado

- Ao selecionar `Áudio do sistema`, as fixtures sintéticas `REAPER` e `Google Chrome` são removidas do mix e seus osciladores são encerrados.
- A interface informa se a origem compartilhada foi uma aba, janela ou tela inteira. A captura de uma aba continua sendo somente o áudio daquela aba; `Tela inteira` é a opção necessária para tentar a saída geral do Windows.

### Limite mantido

- `getDisplayMedia` continua sendo uma ponte de navegador que depende da seleção do usuário. A captura automática de todos os aplicativos e entradas do Windows ainda requer o adaptador nativo WASAPI/Process Loopback previsto na especificação.

## 2026-12-25 — captura nativa do endpoint Windows e ponte para o transporte

### Implementado

- Instalado um SDK .NET 8 local em `.tools/dotnet` para permitir o build WPF sem alterar o SDK global da máquina.
- Criada `WasapiCaptureSource`, usando `WasapiLoopbackCapture` para capturar a saída renderizada do endpoint padrão do Windows e `WasapiCapture` para a futura entrada física selecionada.
- Criado o decodificador PCM/IEEE float para converter os buffers WASAPI em `float32` intercalado, com fila limitada e callback de captura sem bloqueio.
- O WPF agora tem `Capturar áudio do Windows`. Ao iniciar, ele remove as fixtures do modo demonstrativo, exibe a fonte `Áudio do sistema (WASAPI Loopback)`, mede os blocos reais e oferece a URL do servidor local para a ponte.
- Criada `NativeAudioBridgeClient`, que envia os blocos float32 para `/native-audio` por WebSocket local.
- `demo/native-audio.mjs` recebe o cliente nativo no loopback, valida o handshake, repassa PCM binário ao navegador autorizado pelo código de pareamento e mantém o transporte PC → celular existente.
- A fonte `Áudio nativo do Windows` da tela web usa um `ScriptProcessorNode` para reconstituir os blocos PCM recebidos e conectá-los ao master que já entra no WebRTC. A captura via `getDisplayMedia` deixou de ser o caminho dessa fonte.
- Adicionado `tools/AudioLink.CaptureProbe` para validar o endpoint sem depender da UI.

### Comprovado

- `dotnet restore .\AudioLink.sln` e `dotnet build .\AudioLink.sln --no-restore`: sucesso, sem avisos após migrar o projeto WPF para `Microsoft.NET.Sdk`.
- O probe nativo abriu `48000 Hz / 2 ch / 32 bit / IeeeFloat`, recebeu 63 blocos em quatro segundos e não perdeu blocos.
- Com um tom de teste de baixa amplitude saindo pelo próprio endpoint Windows, o loopback retornou `peak=0,080000`; isso comprova sinal diferente de silêncio no capturador nativo.
- `npm.cmd test`: 7 testes passaram, incluindo handshake/repasse da ponte nativa e sinalização PC–telefone.
- Integração entre processos passou com servidor Node, cliente C# WASAPI e cliente WebSocket: `native-bridge-integration=ok`.
- O servidor HTTPS local da porta 4179 foi recarregado com a rota `/native-audio` atualizada.

### Limites desta etapa

- `WasapiLoopbackCapture` captura o mix geral do endpoint padrão do Windows. Ele inclui Spotify, YouTube Music, Moises, Reaper e players que estejam renderizando para esse endpoint, mas não separa cada app em canais independentes.
- Este Windows é build 19045; o Process Loopback por aplicativo documentado na especificação exige build 20348+. Portanto, isolamento real por aplicativo continua pendente e não foi mascarado por fixtures.
- A entrada física WASAPI/ASIO do baixo ainda precisa ser ligada ao mesmo grafo nativo; a fábrica WASAPI já existe, mas a seleção visual e a mixagem de entrada ainda são a próxima fatia.
- O cliente web ainda é a camada de WebRTC/MediaRecorder. A captura de áudio não depende mais dele, mas a janela WPF e a página web continuam sendo dois processos durante esta transição.

### Como testar agora

1. Deixe o servidor HTTPS local rodando e abra `AudioLink.Desktop.exe`.
2. O endereço interno `https://127.0.0.1:4179/` é usado automaticamente pela ponte do PC; ele não deve ser aberto no telefone.
3. Clique em `Iniciar áudio` e reproduza áudio no PC.
4. Na página web, inicie o áudio e ative o transporte. Não use `getDisplayMedia` nem selecione uma aba.

## 2026-12-25 — modelo final de áudio e simplificação da interface

### Implementado

- O fluxo normal deixou de tratar aplicativos separados como fontes. A interface
  agora oferece `Som do computador` ou `Computador + microfone ou interface`.
- Criada `src/AudioLink.Windows/Capture/NativeCaptureMixer.cs`, que converte a
  entrada física para a taxa de amostragem e os canais da saída do computador,
  mantém uma fila curta e soma os sinais com proteção contra clipping.
- A janela WPF passou a listar microfones e interfaces WASAPI, escolher a entrada
  física, iniciar/parar o áudio real e trocar o modo enquanto a captura está
  ativa. As fixtures e os nomes de engenharia foram removidos da experiência do
  usuário.
- A ponte local aceita o comando `capture-mode`, então a escolha da página web
  também ativa ou desativa a entrada física na janela Windows.
- A página web foi redesenhada para um fluxo guiado: escolha do áudio, nível,
  pareamento do celular e explicação curta. Não há mais seleção de aplicativos,
  tons sintéticos, faders por fonte ou rótulos PCM/WASAPI/dBFS na tela normal.
- A decisão foi registrada em `docs/decisions/0005-computer-mix-with-optional-input.md`.

### Comprovado

- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- `dotnet build .\tools\AudioLink.CaptureProbe\AudioLink.CaptureProbe.csproj --no-restore`: sucesso.
- Probe real do endpoint: `48000 Hz / 2 ch / 32 bit / IeeeFloat`, 64 blocos,
  `dropped=0`, pico diferente de silêncio.
- Probe real pela ponte HTTPS em `https://127.0.0.1:4179/`: conexão estabelecida,
  67 blocos recebidos e `dropped=0`.
- `npm.cmd test`: 7 testes passaram, incluindo o encaminhamento do comando de
  modo computador/computador+entrada pela ponte nativa.
- `node --check` passou para `demo/app.js`, `demo/native-audio.mjs` e
  `demo/signaling.mjs`.
- A página local foi aberta e conferida visualmente. A seleção de
  `Computador + microfone ou interface` atualizou o texto da tela e não gerou
  erros no console.

### Limites e próximo passo

- A captura WASAPI da entrada física está implementada; a confirmação com o
  baixo/interface real e a medição de latência continuam sendo testes manuais.
- ASIO, Android/iOS nativos, sincronização A/V e instalador continuam pendentes.
- O próximo aceite é abrir a janela Windows, escolher a interface real, iniciar o
  áudio, conectar um aparelho na mesma rede e confirmar uma gravação com som do
  PC e do instrumento no mesmo arquivo.

## 2026-12-25 — correção do endereço de pareamento do celular

### Problema encontrado

- A janela Windows mostrava `https://127.0.0.1:4179/` como “Endereço do AudioLink”.
  Esse endereço é válido apenas no PC; quando copiado para o telefone, `127.0.0.1`
  aponta para o próprio telefone e a sessão não encontra o servidor do PC.
- O servidor já gerava o link LAN correto em `/api/session`, mas a janela WPF não
  o exibia. Isso deixava o fluxo de pareamento ambíguo.

### Implementado

- `src/AudioLink.Desktop/MainWindow.xaml` agora separa o endereço interno do PC do
  link que deve ser aberto no celular, mostra o código de pareamento e oferece
  `Copiar link` e `Abrir no PC`.
- `src/AudioLink.Desktop/MainWindow.xaml.cs` consulta `/api/session` pelo endpoint
  local, exibe o primeiro endereço LAN válido e deixa o `127.0.0.1` somente como
  ponte interna do aplicativo Windows.
- `demo/server.mjs` agora só anuncia links LAN quando o servidor está realmente
  acessível pela rede; `demo/app.js` bloqueia o botão de conexão na prévia HTTP
  limitada ao próprio PC e explica que o servidor HTTPS deve ser usado.
- `README.md` foi atualizado com o fluxo correto e o aviso explícito para nunca
  usar `127.0.0.1` no telefone.

### Comprovado

- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- A janela WPF recompilada abriu responsiva e exibiu, a partir do servidor HTTPS
  real, o código `764252` e o link
  `https://192.168.18.210:4179/phone?code=764252`.
- O botão `Iniciar áudio` iniciou a captura WASAPI real; a janela mostrou
  `Áudio ativo no PC` e `Áudio recebido` no medidor.
- `Copiar link` colocou o URL LAN completo no clipboard.
- O endpoint LAN respondeu `200` para a página `/phone` e para `/api/session`.
- A API da prévia em loopback passou a responder `lanAvailable: false` e nenhum
  `phoneUrl`; a API com bind `0.0.0.0` respondeu `lanAvailable: true` e gerou o
  endereço LAN.
- `npm.cmd test`: 7 testes passaram; `node --check` passou para `demo/app.js` e
  `demo/server.mjs` após a correção.

### Pendente

- Ainda é necessário confirmar no aparelho físico o aceite do certificado local,
  a permissão de câmera e a gravação final com áudio. A validação de sinalização
  PC–telefone continua coberta por teste automatizado, mas isso não substitui o
  teste em Android/iOS real.

## 2026-12-25 — fluxo concentrado no programa Windows

### Implementado

- `demo/native-audio.mjs` agora autentica o papel `phone` no mesmo código de
  pareamento e encaminha diretamente os blocos PCM do capturador nativo para o
  celular. O navegador do PC deixou de ser um intermediário necessário.
- `demo/phone.js` deixou de criar uma sessão WebRTC com uma página de PC. Ele
  reconstrói o PCM recebido em um `MediaStreamAudioDestinationNode` local e
  combina essa trilha com a câmera antes de entregar o arquivo ao
  `MediaRecorder`.
- `src/AudioLink.Desktop/MainWindow.xaml` escondeu o endereço técnico interno e
  removeu o botão para abrir a página do PC. A janela mostra somente o código,
  o link LAN e a instrução para abrir no telefone.
- `src/AudioLink.Desktop/MainWindow.xaml.cs` passou a verificar e iniciar o
  servidor HTTPS local automaticamente na porta 4179 quando ele não está
  disponível. O script continua sendo usado como processo interno de suporte;
  ele não é uma segunda interface para o usuário.
- `README.md` foi atualizado para o fluxo de um único programa no computador.

### Comprovado

- `npm.cmd test`: 7 testes passaram; o teste da ponte nativa agora verifica o
  recebimento do mesmo PCM tanto no cliente de prévia quanto no papel direto do
  celular.
- `node --check` passou para `demo/phone.js`, `demo/native-audio.mjs` e o teste
  de transporte.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- A janela WPF recompilada mostrou o link LAN, o servidor pronto e não exibiu
  mais o botão `Abrir no PC` nem o endereço `127.0.0.1` como link para o usuário.

### Limites e próximo passo

- A validação do arquivo final ainda precisa ser feita em Android e iPhone
  físicos. O teste automatizado comprova o protocolo e o repasse de PCM, mas
  não substitui a permissão de câmera, a gravação e a reprodução no aparelho.
- O caminho direto usa PCM sem compressão, adequado para a primeira validação
  na rede local, mas consome mais banda que Opus. Medição de latência, perdas,
  drift A/V e eventual codec de baixa latência continuam pendentes.
- O executável ainda depende dos arquivos `demo/` e de Node.js quando o servidor
  precisa ser iniciado automaticamente; o empacotamento desses componentes em
  um instalador continua sendo uma etapa futura.

## 2026-12-25 — VU meter no programa Windows

### Implementado

- `src/AudioLink.Desktop/App.xaml` recebeu a paleta visual do medidor da prévia:
  trilha escura, preenchimento em degradê verde/amarelo/vermelho e marcador de
  pico.
- `src/AudioLink.Desktop/MainWindow.xaml` trocou as barras genéricas por um
  medidor principal maior, com estado `ao vivo`, `sem sinal` e `parado`, além de
  leituras compactas para o som do computador e a entrada física.
- `src/AudioLink.Desktop/MainWindow.xaml.cs` passou a atualizar os medidores a
  cada 16 ms com a escala logarítmica já existente no motor. O pico fica retido
  por um curto período para facilitar a leitura.
- O medidor principal agora mede o PCM depois da mixagem e do volume final; ele
  não copia mais automaticamente o nível do computador quando uma entrada física
  também está incluída.

### Comprovado

- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- `npm.cmd test`: 7 testes passaram.
- `node --check` passou para `demo/server.mjs`, `demo/native-audio.mjs`,
  `demo/phone.js` e `demo/app.js`.
- A janela WPF recompilada abriu e a árvore de acessibilidade confirmou o novo
  painel, os três estados do medidor e as leituras `Aguardando áudio`, `sem sinal`
  e `Não incluído`.

### Limite de validação

- A inspeção visual da captura de janela do WPF falhou no helper do Windows com
  `SetIsBorderRequired ... E_NOINTERFACE`; a compilação e a árvore de controles
  foram verificadas. O medidor ainda precisa ser observado com áudio físico real
  entrando pela saída do PC e pela interface/baixo.

## 2026-12-25 — fluidez e acabamento da janela Windows

### Implementado

- `src/AudioLink.Desktop/MainWindow.xaml.cs` retirou a drenagem, mixagem e
  conversão de áudio do `DispatcherTimer` da interface. O áudio agora é
  processado em uma tarefa dedicada, enquanto a janela só desenha o medidor em
  ritmo de aproximadamente 60 quadros por segundo.
- O medidor recebeu suavização curta entre amostras para ficar contínuo sem
  esconder o pico real. O ganho do volume é compartilhado com segurança entre a
  thread da interface e a thread de áudio.
- `src/AudioLink.Desktop/App.xaml` agora define os estilos próprios dos botões,
  opções de fonte, ComboBox, campos de texto e slider, além de uma identidade
  visual única para a janela.
- `src/AudioLink.Desktop/MainWindow.xaml` foi reorganizado em cartões com
  hierarquia clara, textos revisados, espaçamento responsivo com rolagem e um
  ícone vetorial do AudioLink no cabeçalho e na barra da janela.
- O botão de captura muda para o estado visual de parada enquanto o áudio está
  ativo, sem alterar o funcionamento do transporte.

### Comprovado

- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- `npm.cmd test`: 7 testes passaram.
- `node --check` passou para `demo/server.mjs`, `demo/native-audio.mjs`,
  `demo/phone.js` e `demo/app.js`.
- A janela recompilada abriu com o ícone, os cartões novos e todos os textos
  acessíveis; o servidor local continuou gerando o link LAN normalmente.

### Pendente

- A confirmação visual do medidor em movimento ainda depende de áudio físico
  tocando no computador/interface. O helper de captura de screenshot do WPF
  continua falhando com `E_NOINTERFACE`, embora a janela e a árvore de controles
  tenham aberto sem erro.

## 2026-12-25 — indicador de gravação e estabilidade de quadros no celular

### Implementado

- `demo/phone.js` passou a solicitar a câmera com prioridade explícita para 30
  quadros por segundo e 720p. Há perfis de fallback para aparelhos que não
  aceitam a combinação inicial; o link não declara 30 quadros sem consultar a
  trilha real.
- A página mede a taxa de quadros apresentada pelo vídeo quando o navegador
  oferece `requestVideoFrameCallback` e mostra `vídeo: N quadros/s` sobre a
  câmera. A leitura muda para alerta quando fica abaixo de 24 quadros/s.
- `demo/phone.html` e `demo/phone.css` receberam um indicador vermelho pulsante
  `Gravando`, estado amarelo `Finalizando`, contador de duração e leitura da
  câmera. O indicador só desaparece depois que o `MediaRecorder` termina.
- Os blocos PCM agora são agrupados em cerca de 20 ms antes de criar a fonte de
  áudio agendada. A página deixou de reescrever o estado e o texto do DOM a
  cada pacote recebido, reduzindo o trabalho que concorria com a câmera e o
  codificador de vídeo.
- O arquivo final só é anunciado como pronto quando existe um Blob com dados.
  Ao terminar uma gravação, as trilhas ao vivo não são paradas, permitindo uma
  nova gravação sem reconectar a câmera.

### Comprovado

- `npm.cmd test`: 7 testes passaram.
- `node --check .\demo\phone.js .\demo\server.mjs .\demo\native-audio.mjs .\demo\app.js`: sucesso.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- O servidor HTTPS local respondeu `200` para `/phone?code=123456` e entregou
  os elementos `recordingIndicator` e `cameraInfo` da nova página.

### Pendente e aceite físico

- Ainda não foi possível medir o arquivo gravado em um Android ou iPhone físico
  nesta sessão. A leitura exibida na câmera é uma medição do vídeo apresentado;
  ela não substitui a inspeção da taxa do arquivo final.
- No aparelho, abrir um link novo, permitir a câmera, conectar, esperar o áudio
  chegar, confirmar `vídeo: 30 quadros/s` (ou a taxa real mostrada), gravar por
  pelo menos 10 segundos com movimento, observar o indicador vermelho e baixar
  o arquivo. A aprovação final exige reproduzir o arquivo e conferir que ele
  mantém movimento fluido e a trilha de áudio do PC do início ao fim.

## 2026-12-25 — áudio fora do thread da página e bloqueio visual da gravação

### Implementado

- `demo/pcm-worklet.js` adiciona um processador de áudio em tempo real com
  buffer circular limitado a 250 ms. Ele recebe os blocos PCM diretamente e
  alimenta o `MediaStreamAudioDestinationNode` sem criar um
  `AudioBufferSourceNode` por pacote no thread principal.
- `demo/phone.js` usa o `AudioWorklet` quando a taxa do áudio recebido coincide
  com a taxa do `AudioContext`. Navegadores que não oferecem `AudioWorklet` ou
  usam outra taxa continuam com o caminho de compatibilidade anterior, sem
  fingir que o áudio foi recebido.
- O botão `Iniciar gravação` agora recebe simultaneamente `disabled`,
  `aria-disabled`, classe visual própria e o texto `Gravando…` durante a
  gravação. Durante a finalização ele mostra `Finalizando…`; o botão de início
  permanece bloqueado em ambos os estados.
- A taxa máxima de vídeo foi reduzida para 5 Mbps para o perfil 720p/30, uma
  escolha reversível para não sobrecarregar o codificador do telefone com uma
  taxa de bits desnecessária.
- `demo/phone.css` reforça visualmente botões bloqueados, inclusive removendo
  sombra, interação do ponteiro e efeito de hover.

### Comprovado

- `node --check .\demo\phone.js .\demo\pcm-worklet.js .\demo\server.mjs .\demo\native-audio.mjs .\demo\app.js`: sucesso.
- `npm.cmd test`: 7 testes passaram.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- O servidor HTTPS atual respondeu `200` para `phone.js` e
  `pcm-worklet.js`, além de entregar a classe de bloqueio do botão no CSS.

### Pendente

- A confirmação do ganho de fluidez e da taxa do arquivo final ainda precisa
  ser repetida no aparelho físico. A implementação reduz uma fonte concreta
  de bloqueio do thread da página, mas não substitui a medição em Android/iOS.

## 2026-12-25 — revisão editorial, pacote Windows e primeira release local

### Implementado

- A copy da janela Windows foi revisada para remover repetições e deixar o
  caminho principal explícito: escolher o áudio, iniciar, abrir o link e gravar
  no celular. O executável passou a se chamar `AudioLink.exe` na publicação.
- `demo/phone.html` e `demo/phone.js` receberam textos mais curtos e orientados
  à tarefa, incluindo `Parar gravação`, sem expor detalhes de PCM ou HTTPS no
  fluxo normal.
- `README.md`, `docs/GUIA_DE_USO.md` e `CHANGELOG.md` foram reescritos para
  orientar uma pessoa nova, explicar a rede local e registrar os limites que
  ainda dependem de Android/iPhone reais.
- `scripts/start-demo.ps1` usa primeiro `runtime/node.exe` quando ele existe e
  mantém o Node.js do sistema como alternativa para desenvolvimento.
- `scripts/package-release.ps1` cria publicação `win-x64` autocontida, copia a
  página do celular e o servidor, inclui Node.js, gera `AudioLink-v0.1.0-win-x64.zip`
  e grava o checksum SHA-256. `.gitignore` evita versionar build, certificados,
  runtime local e gravações.

### Comprovado

- `node --check` passou para os módulos JavaScript alterados.
- `npm.cmd test`: 7 testes passaram.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros,
  usando o SDK local .NET 8.0.428 no Windows 10 build 19045.
- `powershell.exe -NoProfile -ExecutionPolicy Bypass -File
  .\scripts\package-release.ps1 -Version 0.1.0`: publicação Release concluída.
- O servidor incluído no pacote respondeu `200` para `/phone` e entregou a API
  `pcm-local-lan`; o executável autocontido abriu e fechou normalmente.
- O SHA-256 calculado para o ZIP coincidiu com
  `dist/AudioLink-v0.1.0-win-x64.zip.sha256`.

### Pendente e decisão de publicação

- A gravação final, a taxa de quadros no arquivo, a sincronização A/V, latência
  e deriva ainda precisam de aceite em aparelhos físicos.
- O certificado HTTPS continua sendo de desenvolvimento; pode exigir uma
  confirmação no navegador do celular.
- A licença do código ainda não foi escolhida. O repositório deve ser criado
  sem afirmar uma licença de redistribuição até essa decisão.
- O próximo passo externo é criar o repositório GitHub, enviar o commit inicial,
  marcar `v0.1.0` e anexar o ZIP e o checksum na primeira release.

## 2026-12-25 — auditoria de segurança e aceitação do transporte

### Implementado

- `demo/server.mjs` agora exige HTTPS quando o servidor é aberto para a rede
  local, restringe a API de sessão e a página de controle ao loopback, expõe
  somente os arquivos públicos necessários ao celular e envia cabeçalhos de
  segurança básicos.
- `demo/security.mjs`, `demo/signaling.mjs` e `demo/native-audio.mjs` validam
  origem, código de pareamento, tipos de mensagem, tamanho de `sourceId` e
  tentativas repetidas. O WebSocket rejeita quadros inválidos e encerra
  consumidores lentos antes de acumular áudio sem limite.
- `scripts/start-demo.ps1` deixou de usar uma senha fixa para o certificado
  temporário, gera um PFX novo por sessão, remove o PFX depois que o servidor
  começa e inicia o Node por uma API de processo que devolve um PID confiável.
- `MainWindow.xaml.cs` usa um arquivo temporário atômico para receber esse PID;
  a aceitação confirmou que o link é gerado e que o servidor iniciado é
  encerrado ao fechar a janela.
- `MainWindow.xaml.cs` passa a restringir a ponte ao servidor local e encerra o
  servidor que iniciou ao fechar a janela. `package-release.ps1` valida a
  versão antes de compor caminhos e inclui `SECURITY.md` no pacote.
- `demo/app.js` deixou de inserir mensagens dinâmicas com `innerHTML`.

### Comprovado

- `npm.cmd test`: 11 testes passaram, incluindo os quatro testes novos de
  segurança.
- `node --check` passou em `security.mjs`, `server.mjs`, `signaling.mjs`,
  `native-audio.mjs`, `app.js` e `phone.js`.
- O servidor local respondeu `200` para `/api/session` e `/phone`, enviou CSP,
  `Permissions-Policy`, `Referrer-Policy` e `nosniff`, e respondeu `404` para
  `signaling.mjs`.
- O servidor recusou iniciar em `0.0.0.0` sem HTTPS.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros,
  usando o SDK local .NET 8.0.428 no Windows 10 build 19045.
- O ZIP final foi extraído em uma pasta limpa. O checksum SHA-256 conferiu:
  `01867346ea862acd03523c1a90cd9465eeb35a33737b6b5833d7f32188d99716`.
- O `AudioLink.exe` da pasta extraída iniciou o `runtime\\node.exe`, respondeu
  `200` na API HTTPS local e encerrou o servidor junto com a janela.

### Pendente

- Ainda falta validar a gravação final e a política de certificado em aparelhos
  Android/iPhone reais. A auditoria cobre o código e o pacote, não garante que
  uma rede pública, firewall ou navegador específico seja confiável.

## 2026-12-26 — publicação da primeira release

- Repositório público criado: `https://github.com/rafaeru-png/AudioLink`.
- Commit `a5a1d4450939d2f2cdefdf2d4e45191a23bf17b4` enviado para `main`.
- Tag `v0.1.0` criada e enviada ao GitHub.
- Release publicada em `https://github.com/rafaeru-png/AudioLink/releases/tag/v0.1.0`.
- Foram anexados `AudioLink-v0.1.0-win-x64.zip` e o arquivo `.sha256`.
- O GitHub confirmou o mesmo tamanho do ZIP e o mesmo SHA-256 local:
  `01867346ea862acd03523c1a90cd9465eeb35a33737b6b5833d7f32188d99716`.
- A release é pública, não é rascunho e não é marcada como pre-release.
-
## 2026-12-26 — correção do link de rede e diagnóstico de fontes

### Implementado

- `demo/security.mjs` agora aceita e ordena somente endereços IPv4 privados
  (`10.x`, `172.16–31.x` e `192.168.x`), priorizando `192.168.x` quando há
  várias interfaces. Endereços virtuais, públicos e link-local não são mais
  enviados como link do celular.
- `demo/server.mjs` passou a usar esse filtro ao montar `phoneUrls`.
- `tests/security.test.mjs` ganhou cobertura para o endereço que apareceu no
  relato (`25.0.255.13`) e para o endereço Wi-Fi real desta máquina
  (`192.168.18.210`).
- A tela do Windows passou a informar claramente que o build atual envia o
  mix geral e não finge oferecer volume separado por aplicativo quando a API
  de captura individual não está disponível.

### Causa confirmada da falha de conexão

- A máquina tinha `192.168.18.210` na interface Wi-Fi privada.
- O link enviado ao celular apontava para `25.0.255.13`, que não pertence a uma
  faixa IPv4 privada comum da rede Wi-Fi. O celular, portanto, tentou uma rota
  que não chegava ao servidor e apresentou `ERR_CONNECTION_TIMED_OUT`.
- Após a correção, o servidor gerou `https://192.168.18.210:<porta>/phone` e o
  endpoint `/phone` respondeu `200` pela interface LAN.

### Limitação real da separação por aplicativo

- A versão atual ainda captura `WasapiLoopbackCapture`, que é o mix geral do
  endpoint do Windows; ela não captura Opera e REAPER em canais independentes.
- Foi adicionada uma base nativa `ProcessLoopbackWaveIn` em
  `src/AudioLink.Windows/Capture/ProcessLoopbackCaptureSource.cs`, usando
  `ActivateAudioInterfaceAsync` e a API oficial de Process Loopback. Ela está
  exposta por `WasapiCaptureSource.CreateProcessLoopback` e exige Windows build
  20348 ou superior. A ligação dos canais à UI de seleção continua pendente;
  não é apresentada como concluída.
- A escuta local foi implementada no desktop com `WasapiOut` e
  `BufferedWaveProvider`. Ela reproduz o mesmo PCM do master enviado ao celular,
  tem buffer limitado de 250 ms e não altera o volume global do Windows. A
  validação física com fones ainda está pendente.
- Esta máquina está no Windows build 19045. A implementação de captura por
  aplicativo precisa da API Process Loopback em um Windows compatível; não foi
  substituída por uma animação de UI nem por alteração do volume global.

### Comprovado

- `npm.cmd test`: 12 testes passaram.
- `dotnet build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros.
- A captura Process Loopback não foi executada neste computador: o ambiente de
  desenvolvimento está em Windows build 19045, abaixo do mínimo documentado para
  a API. O código foi compilado, mas o teste de isolamento real exige Windows
  20348+ com dois aplicativos reproduzindo sinais distintos.
- Servidor HTTPS em `0.0.0.0`: `phoneUrls` passou a conter somente
  `192.168.18.210` nesta máquina; a rota LAN `/phone` respondeu `200`.

## 2026-12-29 - diagnóstico e acesso direto do celular

### Implementado nesta branch

- A API de sessão agora informa as interfaces IPv4 privadas e a porta real do
  servidor, permitindo diagnosticar o caminho usado pelo telefone.
- A área `Celular` ganhou `Testar conexão`. O teste consulta a sessão pelo
  loopback e depois abre `/phone` pelo endereço LAN anunciado, com validação
  restrita a endereços privados.
- A área ganhou `Liberar rede privada`. Com confirmação UAC, cria ou reativa
  uma regra TCP somente para a porta do AudioLink no perfil `Private`.
- A janela mostra se encontrou endereço Wi-Fi e orienta o próximo passo quando
  a causa provável for firewall ou isolamento da rede.

### Validação

- `dotnet build .\\AudioLink.sln --no-restore`: passou, 0 avisos e 0 erros.
- `npm.cmd test`: passou, 12 testes.
- `git diff --check`: passou.
- A abertura em um celular físico remoto ainda não foi executada; o aceite
  final exige outro aparelho na mesma rede e a permissão da câmera.

### Próximo passo

Executar o programa no computador do usuário, clicar em `Testar conexão`, usar
`Liberar rede privada` se necessário e confirmar o acesso no telefone. Se o
teste do PC passar e o telefone continuar sem acesso, o bloqueio está no
roteador/Wi-Fi, normalmente isolamento de clientes ou rede de visitantes.

## 2026-12-29 - QR Code para pareamento

### Implementado nesta branch

- A janela Windows gera um QR Code local usando exatamente o `phoneUrl` LAN
  seguro retornado pela sessÃ£o do AudioLink.
- O QR sÃ³ fica visÃ­vel depois que o servidor encontrou um endereÃ§o privado e Ã©
  removido quando a sessÃ£o nÃ£o estÃ¡ disponÃ­vel.
- A geraÃ§Ã£o usa a biblioteca QRCoder como dependÃªncia NuGet fixada e o pacote
  autocontido inclui todos os arquivos necessÃ¡rios; o usuÃ¡rio final nÃ£o precisa
  instalar .NET, Node ou a biblioteca separadamente.

### ValidaÃ§Ã£o

- `dotnet restore .\\AudioLink.sln`: passou.
- `dotnet build .\\AudioLink.sln --no-restore`: passou, 0 avisos e 0 erros.
- `npm.cmd test`: passou, 12 testes.
- `git diff --check`: passou.
- A renderizaÃ§Ã£o em aparelho celular ainda depende de validaÃ§Ã£o fÃ­sica; o QR
  Ã© apenas uma forma de abrir o mesmo link e nÃ£o contorna firewall ou isolamento
  do Wi-Fi.

## 2026-12-29 - tutorial de primeira execuÃ§Ã£o

### Implementado nesta branch

- Criada a janela `TutorialWindow`, exibida automaticamente na primeira abertura
  do programa e organizada em quatro passos: preparar o PC, iniciar o Ã¡udio,
  conectar pelo QR Code e gravar.
- O botÃ£o `Tutorial` permanece no cabeÃ§alho da janela principal para reabrir o
  guia quando o usuÃ¡rio precisar.
- A preferÃªncia de primeira execuÃ§Ã£o Ã© salva somente em
  `%LOCALAPPDATA%\\AudioLink\\tutorial-v1-seen`; nenhum Ã¡udio, link ou cÃ³digo
  de pareamento Ã© armazenado.

### ValidaÃ§Ã£o

- `dotnet build .\\AudioLink.sln --no-restore`: passou, 0 avisos e 0 erros.
- Teste de abertura do tutorial em aparelho fÃ­sico ainda nÃ£o foi executado;
  a compilaÃ§Ã£o WPF validou os eventos, nomes e recursos XAML.

## 2026-12-26 - mixer por aplicativo e escuta local

### Implementado nesta branch

- A branch `codex/app-mixer` recebeu uma lista visual de aplicativos em
  `src/AudioLink.Desktop/MainWindow.xaml`, com seleção individual e fader de
  0-150% por aplicativo.
- `MainWindow.xaml.cs` agora inicia uma fonte Process Loopback para cada
  aplicativo selecionado, soma os blocos PCM pelo `AudioMixer`, aplica o ganho
  de cada canal e publica somente o resultado combinado ao celular.
- A entrada física escolhida é adicionada ao mesmo mix quando o usuário ativa
  "Computador + microfone ou interface".
- A lista agrupa processos pelo catálogo existente. Para grupos com vários
  PIDs, a captura usa o PID raiz observado; a validação em computador real
  precisa confirmar Chrome/Opera multiprocesso e ajustar a estratégia se um
  helper for o processo que efetivamente reproduz o áudio.

### Validação

- `dotnet build .\AudioLink.sln --no-restore`: passou, 0 avisos e 0 erros.
- A captura física por aplicativo e o isolamento entre dois programas ainda
  não foram aprovados: este computador usa Windows build 19045, abaixo do
  mínimo documentado para Process Loopback.
- A escuta local foi compilada, mas ainda precisa de teste com fones e sinal
  real no outro computador.

## 2026-12-29 — auditoria geral, correções do mixer por aplicativo e compatibilidade multi-dispositivo

### Requisitos tratados

- DESK-02 / DESK-04 / DESK-05: correção de bugs críticos no Process Loopback, ciclo de vida e thread-safety do mixer por aplicativo, escuta local e dimensões mínimas da janela WPF.
- NET-01 / NET-02 / MOB-01: compatibilidade multi-dispositivo (múltiplos celulares simultâneos, reconexão sem recarregar, alternância de câmera frontal/traseira, Wake Lock, re-amostragem no `AudioWorklet`, Web Share API para iOS/Android e layout em paisagem).

### Arquivos alterados

- `src/AudioLink.Windows/Capture/ProcessLoopbackCaptureSource.cs`
- `src/AudioLink.Desktop/MainWindow.xaml` e `src/AudioLink.Desktop/MainWindow.xaml.cs`
- `demo/signaling.mjs`, `demo/native-audio.mjs`, `demo/pcm-worklet.js`
- `demo/phone.html`, `demo/phone.css`, `demo/phone.js`
- `tests/native-audio.test.mjs`
- `README.md`, `CHANGELOG.md` e `docs/progress.md`

### Comprovado

- `.\.tools\dotnet\dotnet.exe build .\AudioLink.sln --no-restore`: sucesso, 0 avisos e 0 erros (Windows 10 build 19045, .NET SDK 8.0.428).
- `node --check` passou em `demo/signaling.mjs`, `demo/native-audio.mjs`, `demo/pcm-worklet.js` e `demo/phone.js`.
- `npm.cmd test`: 13/13 testes passaram, incluindo o novo teste de broadcast simultâneo para múltiplos celulares e notificação `native-ended`.
- Simulação ao vivo contra `demo/server.mjs`: confirmou 2 celulares simultâneos recebendo `format`, PCM idêntico sem derrubar o primeiro aparelho, propagação imediata de `native-ended` ao encerrar a fonte nativa e proteção `429` após 6 códigos inválidos.

### Release 0.2.4 preparada

- Os commits da auditoria foram incorporados à `main`.
- O pacote Release e o checksum foram gerados e validados antes da publicação.
- A validação física em Windows 11, Android e iPhone continua pendente.

### Pendente (validação física)

- Execução real de Process Loopback em Windows 11 / build 20348+ (host atual está em build 19045).
- Teste físico em Android e iPhone reais para confirmar câmera frontal/traseira, Wake Lock, Web Share API, taxa de quadros e sincronização A/V do arquivo gravado.
- Push dos commits locais em `main` para o GitHub e empacotamento/publicação de nova release (ex.: `v0.2.4`).

## 2026-12-29 — correção do sintoma "áudio do PC: aguardando" no celular com PC capturando

### Causas raiz identificadas

1. `NativeAudioBridgeClient.TryEnqueue` enviava o bloco WASAPI inteiro sem fatiar; em dispositivos a 96/192 kHz ou buffers > 64 KB, `demo/native-audio.mjs` encerrava a ponte com `1009 Bloco PCM excede o limite`.
2. `demo/signaling.mjs` encerrava o WebSocket do celular com `1013 Conexão lenta` no primeiro `socket.write() === false` (limite padrão de apenas 16 KB do Node), frequente em rajadas PCM sobre TLS/Wi-Fi.
3. `MainWindow.ConnectNativeBridgeAsync` engolia exceções sem logar e não reconectava a ponte nativa após falha inicial ou queda (`NativeBridge_Faulted`), mantendo o medidor do PC ativo enquanto o celular ficava preso em `áudio do PC: aguardando`.
4. Na release publicada `v0.2.3`, o modo `Separar volumes por aplicativo` também descartava a ponte (`ReferenceEquals(_systemCapture, capture)`), já corrigido no commit `afe2260`.

### Correções aplicadas e validadas

- `src/AudioLink.Windows/Capture/NativeAudioBridgeClient.cs`: fatiamento de `AudioCaptureFrame` em pacotes de até 16 KB alinhados ao tamanho do frame PCM.
- `demo/native-audio.mjs`: limite `MAX_NATIVE_AUDIO_BYTES` ajustado para 256 KB.
- `demo/signaling.mjs`: backpressure ajustado para descartar excesso acima de 128 KB e desconectar apenas acima de 512 KB acumulados.
- `src/AudioLink.Desktop/MainWindow.xaml.cs`: log de erro via `LogStartupFailure` e reconexão automática da ponte nativa (até 4 tentativas com backoff) tanto na conexão inicial quanto em `NativeBridge_Faulted`.
- Validação: `dotnet build .\AudioLink.sln --no-restore` (0 avisos, 0 erros) e `npm.cmd test` (13/13 aprovados).
