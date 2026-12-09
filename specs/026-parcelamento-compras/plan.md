# Implementation Plan: Parcelamento de compras e adiantamento de fatura

**Branch**: `026-parcelamento-compras` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/026-parcelamento-compras/spec.md` (issue #69)

## Summary

O cliente passa a pagar uma cobrança com o cartão em 1 a 24 parcelas (parcela mínima de R$ 30,00, sem
juros até 12x e com 2% por parcela acima disso), vê as opções antes de pagar, acompanha as parcelas
nas faturas (inclusive futuras) e pode adiantar uma fatura não fechada para liberar limite. Tudo fica
no módulo Cartões. Cobranças só repassa a quantidade de parcelas, e a bandeira não muda.

Abordagem (research):

1. **Lançamento na aprovação** (R1): a compra aprovada vira lançamento(s) na mesma transação, uma
   parcela por fatura de competência. A rotina diária passa a só liberar faturas e a lançar as
   compras legadas.
2. **Parcela = lançamento** (R2): `LancamentoFatura` ganha número e quantidade da parcela; não há
   tabela nova.
3. **Cálculo no Domain** (R3): `PlanoParcelamento` e `OpcoesParcelamento`, com arredondamento
   bancário nos juros e uma varredura exaustiva em teste.
4. **Várias faturas por competência** (R4): coluna `sequencia`, índice único parcial "uma não paga por
   competência" e `?sequencia=` opcional na API.
5. **Adiantamento** (R5): o `PagarFatura` existente aceita fatura `Aberta` com valor, sem juros,
   bloqueado se houver fatura vencida (FR-016a). O aviso à bandeira é o mesmo `cartoes.fatura-paga`.
6. **Concorrência** (R6): o bloqueio do cartão que já existe serializa aprovação, pagamento e rotina.
7. **Contratos** (R7, R8, R9): contrato público de Cartões 1.2.0, parâmetro `parcelas` no pagamento de
   cobrança, rota de opções e campos novos nas faturas, tudo aditivo. A bandeira continua igual e
   recebe o total com juros.
8. **Telas** (R12): escolha de parcelas no pagamento, faturas por período, parcelas e adiantamento na
   fatura.

## Technical Context

**Language/Version**: C# / .NET 10 (backend); TypeScript / React (frontend).

**Primary Dependencies**: as que já existem (specs 002 a 025). **Nenhuma dependência nova.**

**Storage**: PostgreSQL 18, schema `cartoes`, migration `Parcelamento` (R11): colunas novas em
`faturas`, `compras_cartao`, `autorizacoes_cartao` e `lancamentos_fatura`, troca de dois índices
únicos e um `.sql` de preenchimento. Cobranças e a bandeira não têm migration.

**Testing**: xUnit v3, Testcontainers (PostgreSQL e RabbitMQ), `WebApplicationFactory` com a bandeira
simulada, exemplos de contrato compartilhados, ArchUnitNET, Vitest e Playwright (R13).

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (Bank) e web app (frontend).

**Performance Goals**:

- A aprovação parcelada acrescenta até 24 `INSERT`s de lançamento, até 24 faturas abertas ou criadas
  e os `UPDATE`s de total, todos na transação que já existe. A meta é ficar abaixo de 100 ms de
  banco no p95 para 24x, medido no teste de integração.
- Opções de parcelamento: cálculo em memória (24 planos), sem consulta além do cartão.
- SC-007: escolher e pagar em até 1 minuto (tela).

**Constraints**:

- Nenhuma parcela < R$ 30,00, e a soma das parcelas é exatamente o total (FR-002, FR-004).
- Valores da tela iguais aos lançados (SC-003): uma única função de cálculo.
- Nenhum lançamento em fatura paga (FR-018, SC-006): bloqueio do cartão e índice parcial.
- Contratos HTTP compatíveis (FR-021).
- Lista de exceções de arquitetura vazia.
- Concorrência (Princípio IV): bloqueio explícito do cartão (`BloquearCartao.sql`, `FOR UPDATE`) em
  aprovação, pagamento e rotina; nada de concorrência otimista.

**Scale/Scope**:

- Domain de Cartões: `PlanoParcelamento` e `OpcoesParcelamento` (novos); `Fatura`, `CompraCartao`,
  `AutorizacaoCartao`, `LancamentoFatura`, `CompetenciaFatura` e `ErrosFatura` alterados.
- Application de Cartões: `PagamentosCartoes`, `PagarFatura`, `ListarFaturas`/`ObterFatura`,
  `ProcessarCartoesDoDia` e `MetricasCartoes` alterados; `ConsultarOpcoesParcelamento` novo.
- Infrastructure de Cartões: configurações, repositório, consultas, migration e 1 `.sql`.
- Endpoints de Cartões: 1 rota nova (opções) e campos/parâmetros novos nas faturas.
- Contrato de Cartões 1.2.0; Cobranças: `PagarCobranca` e a requisição/resposta do pagamento.
- Frontend: `PagarCobranca`, `Faturas`, `Fatura` e testes; e2e.
- 5 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 5 clarificações (2026-12-09); issue #69; branch = pasta | ✅ |
| II. Camadas | Regras no Domain (`PlanoParcelamento`, `Fatura`); orquestração na Application; endpoints só transportam | ✅ |
| III. ProblemDetails | 400 por campo (`parcelas`, `valor`); novo `type` `fatura-vencida-pendente` (422) documentado em [bank-api.md](contracts/bank-api.md) | ✅ |
| IV. Integridade financeira | `numeric(18,2)`; aprovação com parcelas e adiantamento (débito em Contas pelo contrato) numa transação cada; idempotência por chave, com divergência de parcelas; lançamentos imutáveis; bloqueio explícito do cartão; avisos pelo outbox | ✅ |
| V. Contratos explícitos | HTTP do Bank só com acréscimos; eventos sem mudança de schema; contrato público de Cartões 1.2.0 com Cobranças ajustado no mesmo PR; contrato da bandeira sem mudança (exemplo novo) | ✅ |
| VI. Observabilidade | Métrica `bank.cartoes.compras_parceladas` e tag `tipo` em `faturas_pagas`; logs estruturados sem dado de cartão (R10) | ✅ |
| VII. Qualidade verificável | Unitários (incluindo a varredura exaustiva), integração com Testcontainers (incluindo concorrência, 401/403 e ProblemDetails da rota nova), contrato, arquitetura e e2e (R13) | ✅ |
| VIII. Módulo dono | Cartões | ✅ |
| VIII. Só o contrato público de outro módulo | Cobranças → `IPagamentosCartoes` (1.2.0: `ValidarParcelas`, `Parcelas`, `Total`); Cartões → Contas (débito), como antes | ✅ |
| VIII. Dados próprios | Só o schema `cartoes`; sem FK, join ou navegação novos entre módulos | ✅ |
| VIII. Síncrono quando o IV exige; eventos pelo outbox | Autorização e lançamento síncronos na transação do pagamento; liberação na bandeira pelo outbox | ✅ |
| VIII. Shared Kernel mínimo | Nada novo no Shared Kernel (as regras de parcelamento são do contexto Cartões) | ✅ |
| Restrições: SQL em `.sql` | `PreencherTotaisParcelamento.sql` em `Sql/Procedures/`, executado pela migration, com cabeçalho citando a spec; check constraints e índices pelo mapeamento do EF | ✅ |
| Restrições: identificadores tipados | Sem identificador novo; `LancamentoFaturaId`, `CompraCartaoId` e `FaturaId` existentes | ✅ |
| Restrições: dependência nova justificada | Nenhuma | ✅ |
| Restrições: telas desktop e mobile | US5 validada nas duas larguras (R12) | ✅ |
| Fluxo: branch e commits | Branch `026-parcelamento-compras`; Conventional Commits | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Cartões.
- **Contrato usado e acrescentado**: Cobranças → `IPagamentosCartoes` (`ValidarParcelas` novo;
  `PedidoAutorizacao.Parcelas`; `DecisaoBandeira`/`PagamentoAprovadoCartao` com `Parcelas` e
  `Total`). Cartões → `IMovimentacaoContas`/`IConsultasContas` (sem mudança).
- **Dados**: schema `cartoes`. Cobranças guarda só o id da compra; nenhuma FK, join ou navegação
  entre módulos.
- **Comunicação**: síncrona (contrato público) na transação do pagamento de cobrança e do
  pagamento de fatura; eventos do próprio módulo pelo outbox para a bandeira.
- **Shared Kernel**: nenhum acréscimo.
- **Exceções**: nenhuma.

**Resultado pré-pesquisa**: aprovado.
**Re-check pós-design**: aprovado. O design não introduz dependência, exceção de arquitetura nem
acréscimo ao Shared Kernel. A mudança de comportamento do lançamento em D+1 para a aprovação (R1) é
interna ao módulo e compatível com o contrato HTTP.

## Project Structure

### Documentation (this feature)

```text
specs/026-parcelamento-compras/
├── plan.md
├── research.md                      # R1–R13
├── data-model.md                    # schema cartoes, value objects e estados da fatura
├── quickstart.md                    # roteiro de validação
├── contracts/
│   ├── bank-api.md                  # mudanças no HTTP do Bank (cobranças, cartões, faturas)
│   ├── contrato-publico-cartoes.md  # contrato público de Cartões 1.2.0
│   └── bandeira-e-eventos.md        # bandeira e eventos: sem mudança de schema, semântica do valor
├── checklists/requirements.md
└── tasks.md                         # /speckit-tasks
```

### Source Code (repository root)

```text
src/backend/src/
├── Modulos/Cartoes/
│   ├── Bank.Modulos.Cartoes.Contratos/
│   │   └── IPagamentosCartoes.cs              # 1.2.0: ValidarParcelas, Parcelas, Total
│   └── Bank.Modulos.Cartoes/
│       ├── Domain/
│       │   ├── PlanoParcelamento.cs           # novo (R3)
│       │   ├── OpcoesParcelamento.cs          # novo (R3)
│       │   ├── Fatura.cs                      # sequência, adiantamento, Lancar por parcela
│       │   ├── CompraCartao.cs                # parcelas, juros, total
│       │   ├── AutorizacaoCartao.cs           # parcelas, total
│       │   ├── LancamentoFatura.cs            # número e quantidade da parcela
│       │   ├── CompetenciaFatura.cs           # Somar(meses)
│       │   └── ErrosFatura.cs                 # fatura-vencida-pendente
│       ├── Application/
│       │   ├── Cartoes/PagamentosCartoes.cs   # plano, total na bandeira, N lançamentos
│       │   ├── Cartoes/ConsultarOpcoesParcelamento.cs   # novo
│       │   ├── Faturas/PagarFatura.cs         # adiantamento e FR-016a
│       │   ├── Faturas/ConsultarFaturas.cs    # período, sequência, restante, adiantamento
│       │   ├── Processamento/ProcessarCartoesDoDia.cs   # só libera (e lança legado)
│       │   ├── Abstracoes/IFaturaRepositorio.cs, IFaturaConsultas.cs
│       │   └── Observabilidade/MetricasCartoes.cs
│       ├── Infrastructure/Persistencia/
│       │   ├── Configuracoes/                 # Fatura, CompraCartao, AutorizacaoCartao, LancamentoFatura
│       │   ├── FaturaRepositorio.cs, FaturaConsultas.cs, CartaoRepositorio.cs
│       │   ├── Sql/Procedures/PreencherTotaisParcelamento.sql   # novo
│       │   └── Migrations/<data>_Parcelamento.cs
│       └── Endpoints/
│           ├── CartoesEndpoints.cs            # GET /meu/opcoes-parcelamento
│           └── FaturasEndpoints.cs            # ?sequencia, campos novos
└── Modulos/Cobrancas/Bank.Modulos.Cobrancas/
    ├── Application/Cobrancas/PagarCobranca.cs # repassa e valida parcelas
    └── Endpoints/CobrancasEndpoints.cs        # parcelas na requisição; parcelas e total na resposta

src/backend/tests/                             # unitários, integração, contrato, arquitetura
specs/025-bandeira-externa/contracts/exemplos/autorizar.aprovada-parcelada.json   # exemplo novo

src/frontend/src/paginas/
├── cobrancas/PagarCobranca.tsx (+ testes)     # escolha de parcelas
├── faturas/Faturas.tsx, Fatura.tsx (+ testes) # períodos, parcelas, adiantamento
└── comum.ts                                   # tipos da API
src/frontend/e2e/                              # pagamento parcelado e adiantamento (desktop e mobile)
```

**Structure Decision**: tudo dentro do módulo Cartões, na estrutura do monólito modular, mais o ajuste
mínimo em Cobranças pelo contrato público. Nenhum projeto novo, e a bandeira não muda.

## Ordem de implementação sugerida

1. Domain: `PlanoParcelamento`/`OpcoesParcelamento` com a varredura de testes (US1, US2).
2. Modelo e migration: sequência, colunas de parcela, índices e o `.sql` (R4, R11).
3. Lançamento na aprovação e rotina diária só liberando (R1), com os testes da spec 014 ajustados.
4. Contrato 1.2.0 e Cobranças: `parcelas` no pagamento, total na bandeira, idempotência (US1).
5. Rota de opções com `acimaDoLimiteDisponivel` (US2).
6. Faturas: sequência, período, parcela e "restante" (US3).
7. Adiantamento e FR-016a, com o teste de concorrência (US4).
8. Métricas e logs (R10).
9. Frontend e e2e (US5).
10. Documentação: nota no contrato da bandeira da 025 sobre o FR-023 e a validação manual pelo
    quickstart.

## Complexity Tracking

Nenhuma violação a justificar.
