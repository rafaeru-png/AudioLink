# AudioLink — Relatório técnico e funcional

**Data de referência:** 24/12/2026  
**Versão conhecida:** Windows Starter v2 (v0.2, identificação informal)  
**Estado:** protótipo desktop em desenvolvimento e testes; mobile ainda não implementado.

## 1. Objetivo e escopo

Criar uma solução integrada para gravar vídeos no celular com áudio proveniente do PC, incluindo programas selecionados e entradas de interfaces de áudio, com qualidade e baixa latência. O PC controla captura, mixagem e ganho; o celular controla câmera, início e fim de gravação e armazenamento. Não é necessário devolver a imagem ao PC. Windows, Android e iOS são as plataformas pretendidas. Wi-Fi e USB são modos de conexão pretendidos, ainda não implementados. A sincronização A/V deverá evitar edição manual posterior; latência zero não é uma garantia técnica.

### Arquitetura pretendida

```text
Programas selecionados ──┐
                        ├─> Captura independente -> mixer PCM
Interface de áudio ─────┘       (medidores pré/pós-fader, master)
                                     |
                                Wi-Fi / USB
                                     |
                       Mobile: áudio + câmera nativa
                                     |
                      Gravação sincronizada -> biblioteca/galeria
```

O fluxo de áudio é PC -> celular. O fluxo de comandos de gravação é controlado pelo celular; protocolo a definir. A opção de biblioteca interna com exportação para galeria foi proposta e aparece no design, mas o comportamento final de salvamento não foi confirmado explicitamente.

## 2. Histórico e etapas realizadas

| Etapa | Situação | Evidência / escopo |
|---|---|---|
| Levantamento de requisitos | Realizado | Definição de PC como fonte de áudio, celular como câmera, seleção de programas e entradas, Wi-Fi/USB. |
| Design visual | Realizado | Mockups em tema escuro e azul; versão minimalista, mixer e câmera. Não são telas funcionais mobile. |
| Definição dos faders | Realizado no design | Faders independentes, medidor em tempo real, picos, pré/pós-fader e master definidos. |
| Starter v1 | Implementado e aberto pelo usuário | C#/.NET 8/WPF/NAudio; medidor da saída padrão do Windows. Usuário confirmou funcionamento após instalação do SDK. |
| Starter v2 | Implementado no código conhecido | Lista de processos, caixas de seleção, atualização manual, preservação de IDs marcados, texto de contagem. Não captura por processo. |
| Teste posterior da v2 | Funcionamento relatado após falha de build | Histórico compartilhado registra erro e posterior confirmação de funcionamento. Alterações exatas da correção não estão disponíveis para auditoria. |
| Revisão de UX da v2 | Solicitações registradas, implementação não confirmada | Melhorar seletor visual; listar aplicativos relevantes, não serviços; reconhecer apps abertos mesmo sem reprodução de áudio. |

## 3. Stack atualmente utilizada

| Componente | Versão / tecnologia | Uso |
|---|---|---|
| Linguagem | C# 12 (padrão do target .NET 8) | Lógica desktop |
| SDK | .NET 8.0 | Compilação, execução, restauração |
| Target | net8.0-windows | Plataforma Windows |
| UI | WPF, XAML | Janela, estilos, botões, listas, sliders e barras |
| Áudio | NAudio 2.2.1 | Dependência direta NuGet |
| API de captura | WASAPI Loopback | Captura da saída padrão |
| Processos | System.Diagnostics.Process | Enumeração de processos Windows |
| Estado UI | ObservableCollection, INotifyPropertyChanged | Lista e seleção de processos |
| Atualização UI | DispatcherTimer (50 ms no código conhecido) | Atualização dos indicadores |
| Build e pacotes | MSBuild, NuGet, dotnet CLI | Build/restore/run |

Não há código mobile, backend, banco de dados, Python, Node.js, FFmpeg, WebRTC ou codec de transporte confirmado como implementado. Dependências futuras não devem ser tratadas como instaladas. A versão exata de patch do SDK e o grafo transitive não foram registrados.

## 4. Estrutura de arquivos conhecida

```text
AudioLink_Windows_Starter/
├── README.md
└── AudioLink/
    ├── AudioLink.csproj
    ├── App.xaml
    ├── App.xaml.cs
    ├── MainWindow.xaml
    └── MainWindow.xaml.cs
```

- AudioLink.csproj: define projeto WinExe, target net8.0-windows, UseWPF, nullable, implicit usings e NAudio 2.2.1.
- App.xaml / App.xaml.cs: recursos visuais e inicialização WPF.
- MainWindow.xaml: layout do mixer, status, controles e seletor de processos.
- MainWindow.xaml.cs: captura de saída padrão, cálculo de pico e dBFS, timer e enumeração de processos.
- README.md: orientações de uso e limitações.

A árvore acima é do projeto produzido no histórico, não uma extração do último ZIP corrigido.

## 5. Inventário funcional

| Funcionalidade | Estado |
|---|---|
| Aplicativo desktop WPF | Implementado; abertura confirmada pelo usuário |
| Tema escuro, controles e status | Implementado |
| Captura do áudio geral do dispositivo padrão | Implementado no código; sem validação instrumental independente |
| Pico/dBFS e cores de nível | Implementado no código |
| Medidor geral e barra de saída | Implementados; ambos representam o mesmo pico de entrada, não um mix real |
| Slider geral de ganho | Visual; só atualiza a porcentagem, sem aplicar ganho ao PCM |
| Lista de processos e seleção | Implementado na v2, sem captura isolada |
| Seletor filtrado de aplicativos relevantes | Pendente de confirmação/implementação |
| Reconhecimento de apps silenciosos | Enumeração atual não exige áudio, mas lista refinada ainda precisa ser validada |
| Captura isolada por programa | Pendente |
| Fader real e medidor pré/pós por fonte | Pendente; no design, não implementado no código conhecido |
| Captura interface USB, microfone, guitarra | Pendente |
| Mixagem de fontes e master funcional | Pendente |
| Wi-Fi / USB, pareamento e controle remoto | Pendente |
| Android / iOS e câmera | Pendente |
| Gravação A/V, sincronização e exportação | Pendente |
| Instalador Windows e distribuição mobile | Pendente |

## 6. Pontos técnicos a corrigir e validar

- O código v2 usa Process.GetProcesses() e exibe nomes e PIDs; isso inclui serviços e processos de fundo. O seletor precisa identificar aplicativos de usuário, agrupar processos auxiliares, preservar seleção sem exigir reprodução e contemplar programas de áudio sem janela visível quando aplicável.
- A lista atual usa CheckBox ligado a IsSelected, porém a atualização do contador depende do SelectionChanged do ListBox; a contagem pode não acompanhar o clique na caixa. É um risco identificado na leitura do código, não um bug reproduzido aqui.
- O layout da v2 acrescenta uma lista de 145 px a um StackPanel sem rolagem explícita. Há risco de corte em janelas menores; validar no Windows.
- O medidor usa pico de amostras, não espectro ou forma de onda. Implementação conhecida trata PCM de 16 bits e float de 32 bits; formatos extensíveis, 24/32 bits PCM, silêncio e mudanças de dispositivo exigem testes.
- O slider geral não modifica o sinal. Faders independentes, medidores pré/pós e master precisam operar sobre buffers reais; evitar alterar volume global do Windows.
- A captura Process Loopback documentada pela Microsoft exige build 20348 ou posterior; não assumir disponibilidade em todo Windows 10 (o README inicial citava 2004). Avaliar fallback explícito ou requisito Windows 11 compatível.
- Captura WASAPI padrão não garante captura de áudio que usa ASIO exclusivo. Investigar compatibilidade com DAWs e interfaces reais; evitar prometer suporte universal.
- Qualidade final e latência ainda não medidas. Definir formatos, resampling, clipping, buffer, timestamps, drift e testes de longa duração.

## 7. Roadmap recomendado (ordem proposta)

1. Consolidar o ZIP/código atual e reproduzir a build corrigida; melhorar seletor de apps e critérios de inclusão.
2. Implementar captura isolada por processo, com testes de apps silenciosos, múltiplos processos e fechamento/reabertura.
3. Implementar captura de entrada de interfaces USB/microfones via WASAPI; avaliar ASIO.
4. Implementar mixer PCM com ganho real, faders individuais, mute, medidores pré/pós-fader, master e proteção contra clipping. Frequência alvo preliminar: 48 kHz; parâmetros a validar.
5. Implementar transporte de áudio de baixa latência, inicialmente por uma conexão validada; incluir Wi-Fi e USB conforme compatibilidade, pareamento, reconexão e controle do celular. Protocolo/codec ainda não escolhidos.
6. Selecionar stack Android/iOS; desenvolver câmera, controles suportados por dispositivo, recepção de áudio e gravação.
7. Sincronizar áudio/vídeo com timestamps e compensação de deriva; implementar armazenamento, biblioteca e exportação conforme decisão final.
8. Testes integrados de qualidade, latência, estabilidade, permissões e compatibilidade; empacotamento e instalador desktop, distribuição mobile.

## 8. Dependências e execução

Ver o arquivo complementar `requirements.txt`. Ele é um inventário textual, não um manifesto pip. O manifesto nativo existente é `AudioLink.csproj`, com a declaração direta:

```xml
<PackageReference Include="NAudio" Version="2.2.1" />
```

Instalar .NET 8 SDK e, na pasta que contém AudioLink.csproj:

```cmd
dotnet restore
dotnet build
dotnet run
```

Para auditar dependências diretas e transitivas reais:

```cmd
dotnet list package --include-transitive
```

Para distribuição dependente de framework será necessário .NET Desktop Runtime 8.0; distribuição self-contained é uma alternativa futura. O método atual é de desenvolvimento, não instalação final.

## 9. Referências e limitações

- .NET 8: https://dotnet.microsoft.com/download/dotnet/8.0
- NAudio 2.2.1: https://www.nuget.org/packages/NAudio/2.2.1
- Process Loopback (requisito de build): https://learn.microsoft.com/en-us/windows/win32/api/audioclientactivationparams/ne-audioclientactivationparams-audioclient_activation_type

Relatório elaborado a partir do código reproduzido nas conversas e do histórico compartilhado. Os ZIP/RAR da versão posterior corrigida não estavam disponíveis no ambiente atual. Não houve nova compilação nem teste de áudio neste relatório. Os estados sem confirmação foram mantidos como pendentes; a numeração v0.2 é uma convenção documental, não versão oficial do assembly. O roadmap é uma proposta técnica, não uma alteração realizada no código. Não existe base verificável para atribuir um percentual de conclusão.
