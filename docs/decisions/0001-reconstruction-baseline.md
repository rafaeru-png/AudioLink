# Decisão 0001 — baseline funcional sem inventar o Starter v2

**Data:** 2026-12-24  
**Status:** proposta reversível

## Contexto

A pasta recebida não contém o código histórico descrito no relatório. Não há projeto .NET, solução, ZIP, testes ou manifesto NuGet; há apenas especificação, documentação e mockups. A máquina também não possui SDK .NET, e o Windows é build 19045.

## Opções consideradas

1. Declarar o Starter v2 como recuperado, embora os arquivos não existam.
2. Criar somente telas estáticas para reproduzir os mockups.
3. Criar um núcleo de mixagem verificável, uma demo local interativa e a estrutura C# que preserva a direção Windows/WPF/NAudio.

## Escolha

Escolhida a opção 3. A demo usa fixtures apenas onde o modo está explicitamente rotulado e usa Web Audio API para que faders e medidores processem áudio de verdade. O núcleo C# repete a mesma política de mixagem, mas seu build fica pendente até existir SDK.

## Impacto

- O usuário consegue entender e experimentar o conceito central imediatamente.
- Não há alegação de captura isolada, pareamento ou gravação mobile.
- O código original do amigo continua ausente; esta implementação deve ser tratada como reconstrução guiada por requisitos.
