# Implementation Plan: Notificações para clientes PF e PJ (backend)

**Branch**: `028-notificacoes-clientes` | **Date**: 2026-12-12 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/028-notificacoes-clientes/spec.md` (issue #71)

## Summary

O cliente passa a ter uma caixa de notificações, que lista, conta e marca como lidas. Cinco
gatilhos a alimentam, todos por eventos do outbox consumidos no Worker. Para o último gatilho, a
spec cria a cobrança direcionada.

1. **Notificação ao cliente** (R1, R2, R9, R10): entidade e tabela novas em Notificações, idempotência
   em três camadas, quatro rotas e índices para o sino.
2. **Consumidores** (R3): os dois existentes também gravam a notificação ao cliente; três novos.
3. **Faturas** (R4): Cartões publica `cartoes.fatura-liberada` na liberação e `cartoes.lembrete-vencimento-gerado`
   numa etapa nova da rotina diária, com marcador na fatura.
4. **Cobrança direcionada** (R5, R6, R8): destinatário opcional na emissão (PF com cartão ativo),
   acesso só do lojista e da destinatária, e evento `cobranca.emitida`.
5. **Aprovação** (R7): rota `aprovar` com o cartão da própria PF; contrato de Cartões 1.3.0.
6. **Retenção** (R11): filtro de 90 dias na leitura e limpeza em lotes no Worker.

## Technical Context

**Language/Version**: C# / .NET 10

**Primary Dependencies**: as existentes; **nenhuma nova**

**Storage**: PostgreSQL. Uma migration em cada um de `notificacoes` (tabela `notificacoes_cliente`),
`cobrancas` (`destinatario_usuario_id`) e `cartoes` (`lembrete_vencimento_em`), sem preenchimento de
dados

**Testing**: xUnit v3, Testcontainers (PostgreSQL e RabbitMQ), exemplos de contrato compartilhados
e ArchUnitNET (R13). Sem frontend nem e2e: as telas são da #72

**Target Platform**: contêineres Linux (Compose) e SDK local

**Project Type**: web-service + worker (monólito modular)

**Performance Goals**: contagem de não lidas e primeira página em menos de 1 s com 10.000
notificações do usuário (SC-004; alvo interno de 200 ms no banco); notificação visível em até
1 minuto da operação (SC-003); a etapa de lembretes acrescenta uma leitura por índice à rotina
diária

**Constraints**: nenhuma operação financeira nem a rotina diária espera pelas notificações ou falha
por causa delas (FR-015); uma notificação por evento, destinatário e tipo; textos sem dados
sensíveis; contratos HTTP, de eventos e públicos só com acréscimos; nenhuma chamada à bandeira fora
da autorização que já existe; textos de auditoria idênticos aos de hoje

**Scale/Scope**: 5 histórias; 3 módulos (Notificações, Cobranças, Cartões); 4 rotas novas em
Notificações, 1 rota nova e 4 alteradas em Cobranças; 3 eventos e 3 consumidores novos

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec esclarecida (4 respostas em 2026-12-12); issue #71; branch = pasta; ajuste do plano (um cartão por PF, sem estados de bloqueio) já na spec | ✅ |
| II. Camadas | Textos e leitura no Domain (`NotificacaoCliente`); acesso no Domain (`Cobranca.PodeSerVistaPor`); endpoints só transportam | ✅ |
| III. ProblemDetails | 400 por campo; 4 `type` novos documentados em [bank-api.md](contracts/bank-api.md) | ✅ |
| IV. Integridade financeira | Eventos pelo outbox na transação de origem, todo valor com `moeda` (`BRL`); aprovação reaproveita o caminho atômico do pagamento (bloqueio cobrança → cartão, idempotência por chave); nenhum saldo muda nas notificações | ✅ |
| V. Contratos | HTTP, eventos e contratos públicos só com acréscimos; eventos novos no passado e versionados; consumidores internos no mesmo PR | ✅ |
| VI. Observabilidade | Métricas e logs novos (R12), sem nome, documento ou texto | ✅ |
| VII. Qualidade | Unidade, integração, contrato e arquitetura (R13), com reentrega, isolamento e desempenho | ✅ |
| VIII. Módulos | Ver abaixo | ✅ |
| SQL em `.sql`, ids tipados | `NotificacaoClienteId`; limpeza e "marcar todas" por `ExecuteUpdate`/`ExecuteDelete` ou `.sql` do módulo, no padrão vigente | ✅ |

**Princípio VIII**:

- **Módulos donos**: Notificações (notificações ao cliente e API), Cobranças (cobrança direcionada,
  aprovação, `cobranca.emitida`), Cartões (eventos de fatura, autorização com o cartão do titular).
- **Contratos**: acréscimos em Cartões 1.3.0 (`PossuiCartaoAtivoAsync`,
  `AutorizarComCartaoDoTitularAsync`, `ObterAprovadoDoTitularPorChaveAsync`, `FaturaLiberadaV1`,
  `LembreteVencimentoGeradoV1`) e em Cobranças (`CobrancaEmitidaV1`). Ver
  [contratos-publicos.md](contracts/contratos-publicos.md).
- **Dados**: cada módulo no próprio schema; entre eles, só ids. Notificações não lê tabelas de
  Cobranças nem de Cartões: tudo vem no evento.
- **Comunicação**: síncrona onde há dinheiro (aprovação → Cartões); eventos para as notificações.
- **Shared Kernel** e **exceções de arquitetura**: nada novo.

**Pré-pesquisa**: aprovado. **Pós-design**: aprovado.

## Project Structure

### Documentation (this feature)

```text
specs/028-notificacoes-clientes/
├── spec.md, plan.md, research.md, data-model.md, quickstart.md
├── contracts/
│   ├── bank-api.md
│   ├── eventos.md
│   └── contratos-publicos.md
├── checklists/requirements.md
└── tasks.md                       # /speckit-tasks
```

### Source Code (repository root)

```text
src/backend/src/Modulos/
├── Notificacoes/Bank.Modulos.Notificacoes/
│   ├── Domain/                            # NotificacaoCliente, NotificacaoClienteId, TipoNotificacaoCliente (novos)
│   ├── Application/Notificacoes/          # NotificarTransferenciaConcluida, NotificarCobrancaPaga (alterados);
│   │                                      # NotificarCobrancaEmitida, NotificarFaturaLiberada, NotificarFaturaAVencer (novos)
│   ├── Application/Caixa/                 # ListarNotificacoes, ContarNaoLidas, MarcarLida, MarcarTodasLidas (novos)
│   ├── Application/Observabilidade/       # métricas novas
│   ├── Infrastructure/Mensageria/         # leitores, manipuladores e assinaturas dos 3 eventos novos
│   ├── Infrastructure/Persistencia/       # configuração, repositório, consultas e migration
│   ├── Infrastructure/Retencao/           # LimpezaNotificacoesHospedada, NotificacoesOptions
│   ├── Endpoints/NotificacoesEndpoints.cs # novo
│   └── ModuloNotificacoes.cs              # MapModuloNotificacoes, registro no Worker
├── Cobrancas/
│   ├── Bank.Modulos.Cobrancas.Contratos/  # CobrancaEmitidaV1
│   └── Bank.Modulos.Cobrancas/
│       ├── Domain/                        # Cobranca (destinatário, PodeSerVistaPor), CobrancaEmitida, erros
│       ├── Application/Cobrancas/         # EmitirCobranca, ConsultarCobranca(PorCodigo), PagarCobranca (alterados);
│       │                                  # AprovarCobranca e trecho comum de gravação do pagamento (novos)
│       ├── Infrastructure/Persistencia/   # coluna, consultas, EventoIntegracaoCobranca, migration
│       └── Endpoints/CobrancasEndpoints.cs
└── Cartoes/
    ├── Bank.Modulos.Cartoes.Contratos/    # IConsultasCartoes, IPagamentosCartoes, MotivoRecusa, ErrosCartoes,
    │                                      # FaturaLiberadaV1, LembreteVencimentoGeradoV1
    └── Bank.Modulos.Cartoes/
        ├── Domain/                        # Fatura (LembreteVencimentoEm)
        ├── Application/Cartoes/           # ConsultasCartoes, PagamentosCartoes (autorização do titular)
        ├── Application/Processamento/     # ProcessarCartoesDoDia: evento na liberação e etapa de lembretes
        └── Infrastructure/Persistencia/   # coluna, índice, seleção e migration

src/backend/src/Bank.Api/Modulos/RegistroModulos.cs   # rotas.MapModuloNotificacoes()
src/backend/tests/                                    # unidade, integração, contrato, arquitetura
docker-compose.yml                                    # opções de retenção e antecedência, se expostas
```

**Structure Decision**: estrutura atual do monólito modular; nenhum projeto novo.

## Ordem de implementação sugerida

1. Notificações: entidade, migration, repositório e as quatro rotas (US1), testadas com dados
   gravados direto.
2. Transferência recebida e pagamento ao lojista nos consumidores existentes (US2, US3), com a
   regressão da auditoria. **Entregável sozinho junto com o passo 1.**
3. Cartões: coluna, eventos `fatura-liberada` e `lembrete-vencimento-gerado` na rotina; consumidores em
   Notificações (US4).
4. Cobranças: destinatário, acesso, `cobranca.emitida`; consumidor `NovaCobranca` (US5, emissão).
5. Cartões 1.3.0 e `AprovarCobranca` (US5, aprovação).
6. Retenção e métricas.
7. Desempenho (SC-004), resiliência (SC-005) e validação pelo quickstart.

## Riscos

| Risco | Tratamento |
| --- | --- |
| Mudar os consumidores existentes altera a auditoria | idempotência separada por tipo de registro; testes de regressão com os textos atuais |
| Duplicar a lógica do pagamento na aprovação | extrair o trecho comum (gravação, recusa, evento) antes de criar `AprovarCobranca`; testes do pagamento por link continuam verdes |
| Lembrete perdido em feriado prolongado | documentado em R4 e no SC-006; marcador garante que nunca duplica |
| Vazamento de notificação ou cobrança entre usuários | filtro por usuário no repositório e `PodeSerVistaPor` no Domain; testes de isolamento com dois usuários em todas as rotas |
| PR grande (3 módulos) | commits por etapa; os passos 1 e 2 podem virar um PR próprio |

## Complexity Tracking

Nenhuma violação a justificar.
