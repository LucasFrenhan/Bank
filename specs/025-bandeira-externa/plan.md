# Implementation Plan: API externa de bandeira

**Branch**: `025-bandeira-externa` | **Date**: 2026-11-30 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/025-bandeira-externa/spec.md` (issue #68)

## Summary

A decisão sobre compras no cartão sai do `AutorizadorBandeira` interno e vai para um serviço de
bandeira separado, em `src/bandeira/`, chamado por HTTPS. A bandeira passa a ser dona do limite e
decide nesta ordem: cartão registrado, não bloqueado, sem inadimplência, limite. O Bank continua
sendo o emissor: deriva número e CVV, confere os dados, guarda faturas e compras e mantém só uma
cópia do limite para exibir.

Abordagem (research):

1. **Bandeira** (R1 a R3): solução .NET própria, com PostgreSQL próprio no Compose e contrato REST
   `/v1`. Ela não compartilha nenhum projeto com o Bank.
2. **Autorização com reserva** (R4): a aprovação reserva o limite. O Bank confirma a reserva depois
   de gravar a compra; a reserva vale 14 min e a rotina de expiração (a cada 60 s) devolve o
   limite em até 15 min. A chamada acontece
   dentro da transação do pagamento de cobrança, como hoje, limitada pelo orçamento do cliente HTTP.
3. **Cliente resiliente** (R5): `Microsoft.Extensions.Http.Resilience` com tempo limite, 1 nova
   tentativa e circuit breaker. Toda falha vira "serviço de pagamento indisponível" (503).
4. **Registro** (R6): o cartão nasce pendente. O registro é tentado na hora, e uma rotina do Worker
   registra os pendentes, inclusive os cartões existentes, com o consumo e a inadimplência deles.
5. **Avisos pelo outbox** (R7): `cartoes.compra-registrada`, `cartoes.fatura-paga` e
   `cartoes.fatura-vencida`, consumidos pelo próprio módulo no Worker. A política de nova tentativa
   dessas filas é longa (≈ 24 h).
6. **Cópia do limite versionada** (R8), **motivos novos** (R9), **TLS com AC própria** (R10),
   **chave de API** (R11), **trace e métricas** (R12), **testes de contrato por exemplos** (R13) e
   **telas** (R14).
7. **Pré-requisito**: emenda 1.5.0 da constituição em PR próprio (R15).

## Technical Context

**Language/Version**: C# / .NET 10 (Bank e bandeira); TypeScript / React (frontend).

**Primary Dependencies**:

- Bank: as das specs 002 a 024, mais **`Microsoft.Extensions.Http.Resilience`** (nova, R5), só na
  Infrastructure de Cartões.
- Bandeira: ASP.NET Core Minimal APIs, `Npgsql.EntityFrameworkCore.PostgreSQL`, OpenAPI e Scalar,
  OpenTelemetry (hosting, OTLP, ASP.NET Core) e, nos testes, xUnit v3, `Microsoft.AspNetCore.Mvc.Testing`,
  `Testcontainers.PostgreSql` e ArchUnitNET. Todos já justificados nas specs 002, 003 e 017; as
  versões ficam repetidas no `Directory.Packages.props` próprio da bandeira (R1).

**Storage**:

- Bank: PostgreSQL 18.
  - Migration `BandeiraExterna` em Cartões: estado do cartão, cópia do limite, tabela
    `registro_inicial_bandeira`, aviso de inadimplência na fatura, colunas novas e motivos em
    autorizações.
  - Migration `MotivosBandeiraExterna` em Cobranças: só o check constraint.
- Bandeira: PostgreSQL 18 em contêiner próprio (`bandeira-postgres`), schema `bandeira` com 4
  tabelas ([data-model.md](data-model.md)).

**Testing**: xUnit v3, ArchUnitNET, Testcontainers, `WebApplicationFactory` (com Kestrel no teste de
TLS), bandeira simulada em processo para o Bank, exemplos de contrato compartilhados e Playwright
(R13).

**Target Platform**: contêineres Linux (Compose) e SDK local.

**Project Type**: web-service + worker (Bank), web-service (bandeira) e web app (frontend).

**Performance Goals**:

- Recusa por indisponibilidade em até 5 s e em menos de 1 s com o circuito aberto (SC-002).
- Um pagamento aprovado acrescenta uma ida HTTPS à bandeira e um `INSERT` no outbox.

**Constraints**:

- Nenhuma compra aprovada sem aprovação da bandeira (FR-019).
- A falha da bandeira não afeta transferências, consultas nem pagamento de fatura (FR-028).
- Número completo e CVV fora de logs e telemetria; o CVV nunca sai do Bank (FR-031).
- Só HTTPS, com validação contra a AC configurada (FR-031a).
- Contratos HTTP do Bank compatíveis (FR-036).
- Lista de exceções de arquitetura vazia.
- Concorrência no limite da bandeira (Princípio IV): bloqueio explícito do cartão
  (`SELECT ... FOR UPDATE`) em autorização, confirmação, expiração e avisos; nada de concorrência
  otimista ([data-model.md](data-model.md), §2).

**Scale/Scope**:

- Bandeira: 1 solução, 2 projetos (`Bandeira.Api`, `Bandeira.Tests`), cerca de 6 rotas, 4 tabelas e
  1 rotina de expiração.
- Bank, módulo Cartões:
  - `Cartao`, `AutorizacaoCartao` e `Fatura` alterados; `AutorizadorBandeira` e `CodigoAutorizacao`
    removidos;
  - `PagamentosCartoes`, `SolicitarCartao`, `PagarFatura` e `ProcessarCartoesDoDia` alterados;
  - novos: `IBandeira`, `ClienteBandeira` com as opções e a validação de TLS,
    `RegistrarCartoesPendentes` com a hospedagem, 3 eventos, 3 manipuladores e as métricas da
    bandeira.
- Bank, Shared Kernel: `TipoErro.Indisponivel` e `AssinaturaDeEventos.IntervalosNovaTentativaMs`.
- Bank, Cobranças: 1 migration.
- Hosts: o Worker registra os manipuladores, a rotina, a instrumentação HTTP e o medidor de Cartões.
- Infra: Compose (2 serviços e a variável de certificados), script de certificados, CI (job
  `bandeira` e passo de certificados no e2e).
- Frontend: 4 telas ajustadas.
- 6 histórias.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constituição | Avaliação | Status |
| --- | --- | --- |
| I. Specification-First | Spec com 4 clarificações; issue #68; branch = pasta | ✅ |
| II. Camadas e testes de arquitetura | Bank: mudanças dentro das camadas de Cartões (`IBandeira` na Application, `ClienteBandeira` na Infrastructure). Bandeira: camadas por namespace num projeto, com ArchUnitNET (R2) | ✅ |
| III. ProblemDetails | Novos `type` documentados ([cartoes-api.md](contracts/cartoes-api.md)); 503 com `traceId`. A bandeira também responde `ProblemDetails` | ✅ |
| IV. Integridade financeira | Dinheiro do Bank: a compra, a fatura e o pagamento continuam numa transação, e os avisos saem pelo outbox. A reserva e a confirmação são do limite da bandeira, não do saldo do Bank (R4, R15). `numeric(18,2)`, moeda `BRL` no contrato, idempotência por chave em todas as operações | ✅ |
| V. Contratos explícitos | Contrato HTTP da bandeira `/v1` com OpenAPI; eventos novos nomeados no passado e com versão; mudanças compatíveis no HTTP do Bank; contrato público de Cartões 1.1.0 | ✅ |
| VI. Observabilidade | Trace W3C pelo HTTP e pelo outbox; métricas de latência, recusas e circuito; bandeira com OTLP; teste de dados sensíveis (R12) | ✅ |
| VII. Qualidade verificável | Unitários, integração (Testcontainers), contrato, TLS, 401 na bandeira, arquitetura nos dois serviços, job de CI novo (R13) | ✅ |
| VIII. Módulo dono | Cartões. Cobranças só ganha a migration do check constraint | ✅ |
| VIII. Só o contrato público de outro módulo | Cobranças continua usando `IPagamentosCartoes`; nada novo entre módulos | ✅ |
| VIII. Dados próprios | Schema `cartoes`. A bandeira está fora do processo, com banco próprio | ✅ |
| VIII. Síncrono quando o IV exige; eventos pelo outbox | A autorização continua síncrona na transação do pagamento; os efeitos posteriores vão pelo outbox | ✅ |
| VIII. Shared Kernel mínimo | **Acréscimos**: `TipoErro.Indisponivel` (R9) e `AssinaturaDeEventos.IntervalosNovaTentativaMs` (R7). Os dois são técnicos e estão justificados | ✅ |
| Restrições: estrutura do repositório | `src/bandeira/` entrou na estrutura obrigatória pela emenda 1.5.0 (issue #88, PR #89, R15), já na `main`; a T001 a traz para a branch | ✅ |
| Restrições: SQL em `.sql` | Bank: o preenchimento de dados da migration `BandeiraExterna` em `Sql/Procedures/` (executado pela migration, como `ProtegerRegistrosDeCartao.sql`); `BloquearCartao.sql` atualizado e a listagem de pendentes, se precisar, em `Sql/Consultas/`. Bandeira: os bloqueios `FOR UPDATE` em `Infrastructure/Persistencia/Sql/Consultas/`. Todos com cabeçalho citando a spec | ✅ |
| Restrições: identificadores tipados | Bank: `CartaoId` e `FaturaId` nos eventos, serializados como UUID nas fronteiras. Bandeira: abstração própria (`IIdentificador<TSelf>` em `Domain/Comum/`, sem referência ao Shared Kernel do Bank), com `CartaoBandeiraId`, `AutorizacaoBandeiraId` e `FaturaEmissorId`, verificada por teste de arquitetura | ✅ |
| Restrições: dependência nova justificada | `Microsoft.Extensions.Http.Resilience` (R5) | ✅ |
| Restrições: segredos fora do repositório | Chave de API, chave HMAC da bandeira e certificados por variável de ambiente ou arquivo gerado; padrões só de desenvolvimento no Compose, como a chave JWT (R10, R11) | ✅ |
| Restrições: telas desktop e mobile | US6 validada nas duas larguras (R14) | ✅ |
| Fluxo: branch e commits | Branch `025-bandeira-externa`; emenda em `docs/<issue>-constituicao-bandeira` | ✅ |

**Gate do Princípio VIII (template)**:

- **Módulo dono**: Cartões.
- **Contrato usado**: Cobranças → `IPagamentosCartoes` (sem mudança de assinatura); Cartões →
  Identidade e Contas, como antes.
- **Dados**: schema `cartoes`, mais o check constraint em `cobrancas`, sem FK, join ou navegação
  novos. A ligação com a bandeira é o id que ela gera no registro (`cartao_bandeira_id`).
- **Comunicação**: síncrona com a bandeira (fora do processo) na autorização e no registro;
  eventos do próprio módulo pelo outbox para os avisos.
- **Shared Kernel**: dois acréscimos técnicos, justificados no R7 e no R9.
- **Exceções**: nenhuma.

**Resultado pré-pesquisa**: aprovado, condicionado à emenda 1.5.0 (estrutura do repositório).
**Re-check pós-design**: aprovado. A emenda 1.5.0 foi mesclada (PR #89) e resolve a única
divergência, como a governança manda; não há violação a justificar em Complexity Tracking.

## Project Structure

### Documentation (this feature)

```text
specs/025-bandeira-externa/
├── plan.md
├── research.md                         # R1–R15
├── data-model.md                       # Bank (cartoes, cobrancas) e bandeira
├── quickstart.md                       # roteiro de validação
├── contracts/
│   ├── bandeira-api.md                 # contrato HTTP da bandeira v1
│   ├── eventos-cartoes-bandeira.md     # 3 eventos e assinaturas
│   ├── cartoes-api.md                  # mudanças no HTTP do Bank
│   ├── contrato-publico-cartoes.md     # contrato público de Cartões 1.1.0
│   └── exemplos/                       # pares requisição/resposta dos testes de contrato
├── checklists/requirements.md
└── tasks.md                            # /speckit-tasks
```

### Source Code (repository root)

```text
src/bandeira/                                   # novo (R1, R2)
├── Bandeira.slnx
├── Directory.Build.props
├── Directory.Packages.props
├── Dockerfile
├── src/Bandeira.Api/
│   ├── Domain/          # CartaoBandeira, AutorizacaoBandeira, decisão, reserva, inadimplência
│   ├── Application/     # registrar, autorizar, confirmar, pagamento de fatura, inadimplência, expirar
│   ├── Infrastructure/  # BandeiraDbContext, migrations, HMAC do número, rotina de expiração
│   ├── Endpoints/       # /v1/... , autenticação por chave de API, ProblemDetails
│   └── Program.cs
└── tests/Bandeira.Tests/                       # unitários, integração, contrato, arquitetura

src/backend/src/
├── Modulos/Cartoes/
│   ├── Bank.Modulos.Cartoes.Contratos/         # MotivoRecusa, ErrosCartoes (R9)
│   └── Bank.Modulos.Cartoes/
│       ├── Domain/                             # Cartao (estado, cópia), AutorizacaoCartao, Fatura; sai AutorizadorBandeira
│       ├── Application/
│       │   ├── Abstracoes/IBandeira.cs         # novo
│       │   ├── Bandeira/                       # casos de uso: RegistrarCartoesPendentes, ConfirmarCompraNaBandeira,
│       │   │                                   # InformarPagamentoFatura, InformarInadimplencia, TraducaoMotivos
│       │   │   └── Eventos/                    # CompraRegistradaV1, FaturaPagaV1, FaturaVencidaV1
│       │   ├── Cartoes/                        # SolicitarCartao, PagamentosCartoes
│       │   ├── Faturas/PagarFatura.cs
│       │   └── Processamento/ProcessarCartoesDoDia.cs
│       ├── Infrastructure/
│       │   ├── Bandeira/                       # ClienteBandeira, opções, TLS, resiliência, rotina de pendentes
│       │   ├── Mensageria/                     # leitores, manipuladores e assinaturas (padrão de Notificações)
│       │   └── Persistencia/                   # configurações, SQL e migration BandeiraExterna
│       └── Endpoints/CartoesEndpoints.cs       # limite, estado, /limites
├── Modulos/Cobrancas/.../Persistencia/         # migration MotivosBandeiraExterna
├── SharedKernel/Bank.SharedKernel/             # TipoErro.Indisponivel; AssinaturaDeEventos
├── SharedKernel/Bank.SharedKernel.Web/         # 503 + Retry-After
├── SharedKernel/Bank.SharedKernel.Mensageria/  # intervalos por assinatura
└── Bank.Worker/                                # registro dos manipuladores, rotina, telemetria

src/backend/tests/                              # unitários, integração (BandeiraSimulada, TLS), contrato, arquitetura
src/frontend/src/paginas/{cartao,cobrancas}/    # SolicitarCartao, Cartao, PagarCobranca, ComprovanteCartao
docker-compose.yml                              # bandeira, bandeira-postgres, variáveis da API/Worker
scripts/gerar-certificados-bandeira.{ps1,sh}    # AC e certificado de desenvolvimento (R10)
.github/workflows/ci.yml                        # job bandeira; certificados no e2e
.gitignore                                      # docker/certs/
```

**Structure Decision**: o Bank segue a estrutura do monólito modular, com as mudanças dentro de
Cartões. A bandeira é uma solução independente em `src/bandeira/`, com a mesma forma da solução do
backend (`src/` e `tests/`) para ser familiar, mas sem nenhuma referência cruzada. Isso depende da
emenda 1.5.0 (R15).

## Ordem de implementação sugerida

0. **Emenda 1.5.0** (issue e PR próprios, mesclada antes).
1. Bandeira mínima (registro, autorização, confirmação, expiração, avisos), com testes e exemplos de
   contrato.
2. Bank: Shared Kernel (`Indisponivel`, intervalos por assinatura) e o cliente `ClienteBandeira`
   (resiliência, TLS, chave), com os testes de contrato do lado do Bank.
3. Bank: autorização pela bandeira (US1, US2), que tira o `AutorizadorBandeira`.
4. Bank: registro e pendentes, incluindo a migração dos cartões existentes (US3).
5. Bank: avisos de fatura paga e vencida (US4).
6. Compose, certificados, CI e observabilidade (US5).
7. Frontend (US6).
8. Documentação (guia de desenvolvimento e `docs/` sobre extração para serviços) e validação manual
   pelo quickstart.

## Complexity Tracking

Nenhuma violação a justificar. O desvio da estrutura do repositório é resolvido pela emenda 1.5.0
(R15), não por exceção.
