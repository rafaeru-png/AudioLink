# Decisão 0002 — identidade e refresh do seletor Windows

## Contexto

O relatório histórico descreve um seletor baseado em Process.GetProcesses(),
com PIDs visíveis na lista e sem captura individual. A especificação exige
agrupar helpers, incluir aplicativos silenciosos, preservar a seleção no
refresh e não reconectar automaticamente um PID reutilizado.

## Escolha

- Agrupar por caminho normalizado do executável quando disponível; usar o nome
  do processo apenas como fallback quando o acesso ao módulo for negado.
- Excluir helpers e processos de infraestrutura conhecidos no modo normal.
- Exigir janela principal no modo normal; includeWindowless permanece uma
  opção explícita para um fluxo avançado.
- Emitir um ID estável derivado do grupo, sem expor PID na identidade da fonte.
- Guardar PID, caminho e horário UTC de início em ProcessInstanceIdentity; uma
  futura captura deve validar esses dados antes de usar a instância novamente.
- Manter a seleção separada do snapshot do catálogo em SourceSelectionState,
  para que um refresh não apague uma seleção válida.

## Impacto e limite

Esta etapa melhora a descoberta e o estado do seletor, mas não captura áudio.
ProcessSourceCatalog continua sendo somente catálogo. A Fase 2 ainda precisa
de Process Loopback real em Windows build 20348+ e de testes com dois
aplicativos reproduzindo sinais diferentes.
