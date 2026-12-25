# AudioLink — Especificação técnica e funcional

- Revisão: 1.0 da especificação de reconstrução, 24/12/2026.
- Produto: AudioLink.
- Base histórica: Windows Starter v2 (v0.2 informal).
- Estado: protótipo Windows anteriormente executado pelo usuário; implementação integral ainda pendente.
- Idioma da interface e documentação de uso: português do Brasil.
- Público: criadores de conteúdo, músicos e usuários que precisam gravar com a câmera do celular e áudio do computador.

Este documento descreve o produto a construir, não uma declaração de que todos os recursos já existem. Os termos **definido**, **histórico**, **proposto** e **pendente** distinguem requisitos acordados, fatos do protótipo, decisões iniciais de engenharia e trabalho ainda não comprovado.

## 1. Objetivo e limites

Permitir gravar vídeo no smartphone usando a câmera e o áudio de fontes escolhidas no Windows: aplicativos (por exemplo, REAPER, Chrome, FL Studio), dispositivos de entrada (interfaces USB, microfones, instrumentos) ou ambos simultaneamente. O PC controla a mixagem; o celular inicia e encerra a gravação e armazena o vídeo sincronizado. A qualidade e a baixa latência são prioridades; latência física zero não é uma promessa realista.

Plataformas finais: Windows, Android e iOS. Conexões finais: Wi-Fi e USB. Não transmitir o vídeo do celular de volta para o PC. Não exigir que os aplicativos estejam tocando áudio para aparecer no seletor. Não capturar indiscriminadamente todos os sons do sistema. O áudio geral é permitido como fonte opcional, claramente identificada e não somada automaticamente às mesmas fontes individuais.

Não fazem parte do escopo inicial: contas, autenticação em nuvem, assinatura, streaming público, editor de vídeo, servidor externo obrigatório, DAW completa, captura de tela ou controle remoto do volume global do Windows. Não introduzir esses recursos sem autorização.

## 2. Histórico que precisa ser preservado

| Item | Estado conhecido |
|---|---|
| Design | Mockups minimalistas, escuros com destaque azul; desktop mixer, mobile câmera e biblioteca. |
| Starter v1 | C# / .NET 8 / WPF / NAudio; leitura do áudio geral via WasapiLoopbackCapture, pico e dBFS; abertura confirmada pelo usuário. |
| Starter v2 | Listagem de processos com seleção múltipla e atualização; seleção ainda sem captura isolada. Usuário relatou falha de build e depois funcionamento. |
| Ganho geral | Controle visual, sem alterar o PCM no código conhecido. |
| Medidores existentes | Dois indicadores do mesmo pico geral; não são mixagem master real. |
| Feedback do usuário | Melhorar o seletor, excluir serviços/processos auxiliares irrelevantes, reconhecer apps silenciosos, implementar fader individual com medidor visual do sinal recebido. |
| Funcionalidades restantes | Captura individual, entradas, mixer real, transmissão, apps mobile, gravação e distribuição. |

Arquivos históricos conhecidos: `AudioLink/AudioLink.csproj`, `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`, `README.md`. O ZIP corrigido depois da v2 não estava disponível para inspeção ao escrever este documento. Se ele for fornecido, auditar o código real e preferir preservar a base que funciona. Caso não exista código, reconstruir a partir desta especificação. Não apresentar uma reconstrução como cópia idêntica do original.

## 3. Arquitetura e stack

```text
                   WINDOWS
 Apps escolhidos --> Process Loopback --┐
 Interface USB ----> captura de entrada -+--> normalização PCM
 Saída geral opc. -> loopback endpoint --┘          |
                                        medidores pré-fader
                                                   |
                                     ganho/mute por canal
                                                   |
                                        medidores pós-fader
                                                   |
                                      soma -> master -> proteção
                                                   |
                                        transporte de áudio
                                                   |
                                            Wi-Fi / USB
                                                   |
              ANDROID / iOS                        v
 Câmera nativa -> timestamps de vídeo -> sincronização <- áudio recebido
                                            |
                                     arquivo de vídeo local
                                            |
                                     biblioteca / galeria

 Comandos de sessão e gravação: celular -> PC; status/ACK: PC -> celular.
 Nenhum fluxo de vídeo de volta ao Windows.
```

### 3.1 Stack de referência histórica (baseline de reprodução)

- Windows desktop: C# 12, .NET SDK 8, WPF/XAML, `net8.0-windows`, `WinExe`, nullable e implicit usings habilitados.
- NuGet direto conhecido: `NAudio` 2.2.1. Não é um inventário de dependências transitivas.
- WASAPI: `WasapiLoopbackCapture` para endpoint geral; WASAPI capture para entradas; APIs nativas de Application/Process Loopback para isolamento por processo.
- Processos: `System.Diagnostics`, APIs Win32 para janelas e identidade do aplicativo quando necessárias.
- UI: MVVM ou separação equivalente, binding, atualização visual desacoplada da captura.
- Build: dotnet CLI, MSBuild, NuGet.

.NET 8 e NAudio 2.2.1 são referências de compatibilidade histórica, não exigência de manter versões sem suporte em produção. Verificar suporte, segurança, compatibilidade e dependências nos documentos oficiais antes de iniciar; registrar proposta de atualização e não alterar a baseline silenciosamente. Fixar versões reais nos manifestos e documentar o ambiente testado.

### 3.2 Decisões de engenharia propostas (a validar)

- Windows 11 compatível como plataforma principal para o conjunto completo. Process Loopback exige build 20348 ou superior segundo a Microsoft; detectar capacidade em runtime. Em sistemas incompatíveis, permitir recursos suportados e explicar a indisponibilidade de captura individual, sem substituir silenciosamente por captura geral.
- Motor interno em PCM float32, 48 kHz, estéreo; mapear mono corretamente; converter outros formatos de captura e tratar relógios independentes. São padrões propostos, não escolhas já aprovadas de transporte.
- Código de áudio e lógica testável separados da WPF. Adicionar interop C# ou helper nativo mínimo apenas conforme necessidade comprovada.
- Android e iOS: avaliar implementação nativa (Kotlin, Camera2/CameraX, MediaCodec/MediaMuxer; Swift, AVFoundation) versus camada compartilhada com módulos nativos. Escolher por capacidade de gravar áudio externo recebido com timestamps, controles de câmera, estabilidade e manutenção; não escolher framework por conveniência sem validar esse fluxo. Nenhuma stack mobile foi adotada no histórico.
- Transporte: definir protocolo após prova de captura, medição e testes de rede. Preferir transporte local, versionado, autenticado, com timestamps, buffer de jitter e reconexão. Comparar PCM e codec de baixa latência (ex.: Opus) conforme qualidade, banda, CPU e compatibilidade. Não declarar WebRTC/FFmpeg/Opus como já instalados.
- USB: validar separadamente Android e iOS. Pode usar rede sobre USB quando disponível e suportada; não depender de ADB, depuração ou ferramentas de desenvolvimento na solução final. Não prometer USB universal sem teste em dispositivos reais.

### 3.3 Estrutura de repositório sugerida (não histórica)

```text
AudioLink/
  specs.md
  README.md
  requirements.txt           # inventário humano, não pip
  .agents/skills/audiolink-rebuild/SKILL.md
  docs/                      # decisões, protocolo, progresso, testes
  src/
    AudioLink.Desktop/       # WPF e ViewModels
    AudioLink.Core/          # contratos e estado, sem WPF
    AudioLink.Audio/         # DSP, buffers, medidores e mix
    AudioLink.Windows/       # WASAPI, Process Loopback, dispositivos
    AudioLink.Transport/     # sessões, frames e controle
    mobile/                  # Android/iOS depois de decidir stack
  tests/                     # unitários, integração, fixtures sintéticas
  scripts/                   # build/test/publish quando úteis
```

Adaptar à base existente, evitando reestruturar por estética. Criar módulos incrementalmente; não preencher a árvore com componentes fictícios.

## 4. Requisitos funcionais — Windows

### DESK-01: seletor de fontes de áudio (prioridade imediata)

- Exibir apps do usuário abertos, inclusive sem sessão de áudio ativa ou em silêncio. Usar janelas, identidade/agrupamento de aplicativo e sessões de áudio como evidências complementares; não limitar a descoberta a sessões ativas.
- Apresentar nome amigável e ícone quando disponíveis. Não expor PIDs por padrão. Agrupar processos auxiliares (ex.: múltiplos Chrome) em uma fonte lógica. Evitar serviços, processos de sistema, helpers e o próprio AudioLink por padrão.
- Incluir opção avançada ou manual explícita para apps legítimos sem janela detectável, como determinadas ferramentas de áudio. Não depender apenas de uma lista fixa de nomes de apps.
- Permitir adicionar/remover múltiplas fontes, pesquisa, atualizar, estado vazio e indicação de app encerrado. Atualização não deve resetar seleção válida, duplicar canais nem depender de a fonte tocar som.
- Não restaurar captura automaticamente de um PID reutilizado. Reidentificar app e validar o processo atual; mostrar estado desconectado quando não for seguro reconectar.
- Interface customizada WPF, sem aparência de lista padrão do Windows, sem corte em janela menor, com rolagem e navegação por teclado.

Aceite: REAPER e Chrome abertos e silenciosos aparecem; um Chrome com vários helpers não gera uma lista de dezenas de entradas; serviços não aparecem no modo normal; dois apps podem ser selecionados, desmarcados e atualizados sem perder o estado ou errar o contador.

### DESK-02: captura independente real

- Capturar somente a árvore de processos selecionada usando Process Loopback quando suportado; investigar COM/Win32 e ciclo de vida de `ActivateAudioInterfaceAsync` conforme documentação Microsoft.
- Tratar grupos sobrepostos para não capturar o mesmo áudio duas vezes; explicitar limites de atribuição de áudio de apps multiprocesso (a seleção é de aplicativo, não de cada aba do navegador).
- Distinguir fonte silenciosa, desconectada, indisponível e erro. Sem sinais simulados no modo normal.
- Não exigir que o volume local do Windows seja alterado pelo AudioLink. Suporte a ASIO/exclusivo depende da rota de áudio; detectar/explicar limitações e avaliar caminho próprio antes de declarar suporte.

Aceite: dois aplicativos com tons distintos, verificáveis em áudio capturado; a seleção isolada de A não contém B acima do piso de teste; terceiro app não selecionado não entra no mix. Fechar e reabrir um app não trava a UI nem cria captura acidental.

### DESK-03: dispositivos de entrada

- Listar endpoints de captura disponíveis e permitir escolher interfaces USB, microfones e entradas do dispositivo conforme capacidades do driver.
- Combinar entradas com apps selecionados. Tratar canais mono/estéreo, formatos diferentes, desconexão, mudança de dispositivo e erro de acesso. ASIO é expansão a validar, não suporte garantido.

Aceite: capturar um dispositivo real; remover/reconectar sem travar; fonte indisponível não contamina as demais; combinar com um app em reprodução.

### DESK-04: mixer e faders individuais (requisito central)

- Cada fonte selecionada cria seu próprio canal: nome, estado, fader de volume real, leitura numérica, mute proposto, medidor dinâmico de entrada e saída e indicador de pico/clipping.
- Preferir visual de mesa de áudio com fader vertical e medidor adjacente/integrado. A intensidade recebida deve ser visível mesmo com fader zerado (medição pré-fader). Mostrar nível pós-fader para saber quanto será enviado.
- Medidor master deve refletir o sinal realmente combinado após ganho master/proteção, e não copiar um medidor de entrada. Indicar clipping antes da proteção quando ocorrer.
- Sugestão de escala: 0% = silêncio, 100% = ganho unitário, até 150% se adotado; ou escala dB equivalente claramente rotulada. Aplicar alterações ao buffer PCM suavemente para evitar estalos. Não usar controle de sessão do Windows como substituto do mixer.
- Pico em dBFS (`20*log10(abs(peak))` com tratamento do zero), escala visual logarítmica proposta, peak hold e cores verde/amarelo/vermelho. Silêncio pode ser exibido como −∞ dBFS. Não confundir medidor de nível com analisador de espectro; espectro/forma de onda não são obrigatórios.
- Atualização de UI independente da thread de áudio (baseline histórica: 50 ms). Tratar PCM/float/extensible e conversão; buffers limitados, sem bloqueios demorados nem alocações repetitivas evitáveis no callback de áudio.
- Definir política explícita de ganho e clipping (headroom, limitador ou saturação controlada); não permitir wraparound/NaN. Registrar política e testar.

Aceite: dois canais reproduzem sinais diferentes, cada fader altera apenas seu próprio PCM; em zero o pós-fader silencia mas o pré-fader continua; mute não altera outra fonte; master muda o nível do mix real. Testes sintéticos verificam ganho 0/0,5/1, soma e clipping; teste físico confirma áudio capturado e gravado, não somente animação de UI.

### DESK-05: visual e conexão

- Design minimalista escuro, azul como destaque, tipografia legível, estados claros. Mixer ocupa o foco; não incluir preview de vídeo. Área de seleção, canais, master e status de celular/conexão, com indicação real de conexão/recepção/gravação quando houver.
- Não apresentar botão ou status funcional fictício. Recurso futuro deve estar explicitamente indisponível.
- Persistência local de configurações e ganhos é recomendada; não restaurar gravação nem captura de processo não validado automaticamente.
- Aplicação final deve abrir com duplo clique por executável/instalador e atalho; `dotnet run` é somente para desenvolvimento.

## 5. Requisitos de comunicação

### NET-01: pareamento e sessão

- O usuário inicia conexão pelo celular; o PC autoriza/mostra o dispositivo conectado. Proposta inicial: um PC e um celular por sessão, rede local sem conta.
- Descoberta local e conexão manual (IP/QR/código, a validar). Autenticar pares, evitar captura/controlos de terceiros, restringir interfaces/portas, documentar firewall e criptografar conforme protocolo e modelo de ameaça. Não abrir internet pública por padrão.
- Contrato versionado de mensagens com `sessionId`, tipo, sequência, timestamps monotônicos e erros; comandos idempotentes e confirmação de estado.
- Fluxo proposto: desconectado -> pareando -> conectado -> preparando -> gravando -> finalizando -> conectado. Erro/reconexão são estados explícitos. Áudio PC -> celular; comandos `prepare/start/stop` e consulta de estado celular -> PC; ACK/status do PC. Definir autoridade da sessão: celular controla gravação, PC controla áudio. Não iniciar captura remota oculta.

### NET-02: áudio e robustez

- Preservar qualidade; contrato de formato com sample rate, canais, codec, sequência, número de amostras, timestamp e versão.
- Buffer limitado, controle de jitter, detecção de perda/reordenação, política explícita de preenchimento de lacunas, monitoramento de latência e deriva. Se houver perda, sinalizar e não ocultar a falha.
- Separar tempo de transporte de sincronização final. Relógios independentes exigem mapeamento de relógios e correção de drift, mesmo com USB.
- Tratar desconexão durante gravação com recuperação ou finalização segura; manter gravação parcial quando possível e alertar o usuário sobre falta de áudio.

Aceite: conexão autenticada via Wi-Fi e USB (separadamente em cada plataforma suportada), áudio real do mixer recebido, comandos celulares confirmados, reconexão e perda de pacotes testadas; sem vazamento de fontes não selecionadas. Não marcar USB/iOS/Android como concluído sem teste correspondente.

## 6. Requisitos mobile

### MOB-01: câmera e gravação

- Usar APIs nativas da câmera, preview local e interface minimalista. Câmeras frontal/traseira; resolução e FPS, foco, exposição, ISO, balanço de branco, zoom e demais controles quando hardware/API permitir. Recursos incompatíveis devem ser desabilitados com indicação; não prometer todos os recursos do app de câmera do fabricante.
- Permissões de câmera, rede local e mídia solicitadas quando necessárias. Não exigir microfone para capturar somente áudio recebido quando plataforma/implementação não precisar dele. Não misturar microfone do celular por padrão sem decisão do usuário.
- Botão gravar/parar, duração, estado de conexão, nível do áudio recebido e aviso de erro. O celular comanda a sessão; PC não precisa exibir vídeo.
- Pré-validar espaço disponível, formato suportado e fluxo de áudio pronto. Não exibir sucesso de gravação antes de arquivo finalizado e validado.

### MOB-02: sincronização e arquivo

- Gravar vídeo da câmera e áudio real recebido do PC em um arquivo reproduzível com trilha de áudio e vídeo; formato inicial proposto MP4 (H.264/AAC), sujeito a testes e recursos do dispositivo. Evitar transcodificação desnecessária.
- Usar timestamps monotônicos, mapeamento de relógios e compensação da deriva; preservar continuidade temporal; testar offset inicial, meio e final da gravação. Recebimento via rede não é relógio de origem.
- Tratar interrupção, falta de espaço, encerramento e falha de mux. Finalizar arquivos recuperáveis; nunca apagar a única cópia sem confirmação.

### MOB-03: biblioteca e galeria

- O usuário considerou gravar diretamente na galeria ou em biblioteca interna com exportação. O comportamento final não está confirmado; proposta reversível: biblioteca interna com exportação explícita e opção de salvar automaticamente na galeria, a decidir antes de fechar esta fase.
- Mostrar vídeos, duração e estado; reproduzir, exportar e excluir com confirmação. Usar APIs de mídia/galeria nativas, permissões corretas e armazenamento local. Não enviar vídeos à nuvem por padrão.

## 7. Requisitos não funcionais e testes de qualidade

Metas quantitativas abaixo são propostas iniciais de engenharia, não resultados nem SLAs aprovados. Medir em ambientes registrados e ajustar com evidência:

| Métrica | Proposta / teste |
|---|---|
| Áudio interno | 48 kHz, float32 estéreo; converter entradas; validar nível e canais. |
| Latência de transporte | Medir mediana e p95 PC -> recepção; meta inicial p95 até 100 ms em Wi-Fi local saudável e até 50 ms em USB compatível, sem confundir com atraso A/V. |
| Sincronização final | Meta inicial erro absoluto até 40 ms em evento audiovisual conhecido no início, meio e fim de gravação. |
| Estabilidade | Gravação contínua de 30 minutos inicialmente; depois 60 minutos; medir drift, perdas, memória, CPU e temperatura. |
| Mixagem | Verificar isolamento, amplitude, mono/estéreo, formatos, resampling, clipping e silêncio com fixtures determinísticas. |
| UI | Testar tamanhos mínimos, escalas DPI, teclado, contraste, listas longas e atualização dos medidores. |
| Rede | Perda, jitter, reordenação, suspensão, troca de rede, pares não autorizados e desconexão. |
| Dispositivos | Windows compatível e incompatível; pelo menos Android e iPhone reais antes de declarar suporte; interfaces USB e DAWs reais. |

Medir offset A/V com eventos simultâneos de referência (flash/clique ou fixture equivalente), analisar o arquivo final e documentar método; medidores de UI não são prova. Não inventar resultados nem esconder regressões. Manter testes unitários de DSP/estado/protocolo fora da WPF quando possível. Usar simuladores apenas para testes identificados.

Segurança e privacidade: armazenamento local por padrão, credenciais/segredos fora do repositório, validação de mensagens e tamanhos, autorização de pares, logs sem áudio/vídeo nem tokens por padrão, cancelamento e descarte de recursos. Sem envio de dados a terceiros sem autorização.

## 8. Roadmap com critérios de entrega

Executar incrementalmente; verificar build e testes de cada fase, registrar bloqueios reais e preservar o que já funciona. Fases dependentes não podem ser declaradas prontas quando o motor anterior ainda é simulado.

| Fase | Entrega | Critério de saída |
|---|---|---|
| 0 | Inspecionar base ou reconstruir baseline Windows | Restore/build reais no ambiente disponível, teste manual de abertura e medidor geral quando houver Windows. |
| 1 | DESK-01, seletor refinado | Apps silenciosos, agrupamento, filtros, seleção persistente na atualização e UX verificados. |
| 2 | DESK-02, captura por app | Isolamento de sinais em Windows compatível, ciclo de vida e diagnóstico. |
| 3 | DESK-03, entradas | Entrada real e captura simultânea com apps. |
| 4 | DESK-04/05, mixer | PCM real, faders pré/pós, master e testes de DSP + integração. |
| 5 | NET-01/02, Wi-Fi primeiro (ordem proposta) | Sessão autenticada, áudio e comandos verificados; protocolo documentado. |
| 6 | Mobile inicial e sincronização | Spike de câmera + áudio externo e arquivo final; escolher stack por evidência; Android/iOS conforme hosts e dispositivos. |
| 7 | USB, biblioteca/galeria e robustez | Matriz de conexões e plataformas testada; armazenamento seguro e decisão de fluxo registrada. |
| 8 | Distribuição e qualidade | Medições reais, pacote/instalador Windows, instruções de uso, builds mobile assináveis; publicação só com autorização. |

Prioridade imediata: fases 0 e 1; manter faders individuais e medidores como obrigação da fase 4, não como mero desenho. Pode construir motor/fader vertical de ponta a ponta antes de expandir todos os canais se isso reduzir risco, sem remover nenhum requisito.

## 9. Dependências e comandos

Manifesto histórico (se reconstruir baseline):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="NAudio" Version="2.2.1" />
  </ItemGroup>
</Project>
```

No Windows, executar a partir da pasta que contém o `.csproj` histórico, ou adaptar aos caminhos da solução real:

```powershell
dotnet --info
dotnet restore
dotnet build --no-restore
dotnet list package --include-transitive
dotnet run
```

Adicionar `dotnet test` para projetos de testes existentes e validar Release antes de empacotar. Em Linux/macOS, build cruzada WPF pode necessitar `EnableWindowsTargeting=true` e packs; isso não permite executar WPF ou WASAPI nem prova funcionamento no Windows. iOS exige ambiente Apple compatível, Xcode e assinatura para dispositivos. Android exige SDK/toolchain escolhidos. Documentar comandos efetivamente usados, versões e falhas. Não instalar Python para esse inventário `requirements.txt`.

## 10. Decisões abertas

- Versões sustentadas de .NET/NAudio na versão de produção e matriz de Windows.
- Abordagem ASIO e roteamento de áudio exclusivo; suporte a entradas multicanal.
- Transporte/codec, descoberta/pareamento, conexão USB para cada plataforma.
- Stack mobile, mapeamento de câmera e áudio externo por dispositivo.
- Fluxo final de biblioteca/galeria, formato de vídeo e metas de qualidade definitivas.
- Política de publicação, assinatura e instalação final.

Registrar decisões técnicas reversíveis com justificativa e evidência. Pedir autorização apenas para mudanças de escopo relevantes, operações destrutivas ou decisões irreversíveis/custos externos. Não bloquear progresso desktop por uma decisão futura de mobile.

## 11. Referências oficiais para implementação

- .NET: https://dotnet.microsoft.com/download/dotnet/8.0
- Política de suporte .NET: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- NAudio histórico: https://www.nuget.org/packages/NAudio/2.2.1
- Process Loopback: https://learn.microsoft.com/pt-br/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-audioclient_activation_type
- Exemplo Microsoft: https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/
- Android media/câmera: https://developer.android.com/media
- Apple AVFoundation: https://developer.apple.com/av-foundation/

Verificar documentação oficial e compatibilidade no momento da implementação. Não usar estas referências como evidência de que o produto foi compilado ou testado.
