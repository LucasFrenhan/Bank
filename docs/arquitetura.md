# Arquitetura

Visão da arquitetura do Bank no [modelo C4](https://c4model.com), com diagramas em
[Mermaid](https://mermaid.js.org/syntax/c4.html) (o GitHub os renderiza direto no Markdown). Os níveis vão do mais
amplo ao mais detalhado:

1. [Contexto](#1-contexto): quem usa o Bank e com quais sistemas ele conversa.
2. [Containers](#2-containers): os processos e armazenamentos que compõem o sistema.
3. [Componentes da API](#3-componentes-da-api): os módulos do monólito modular e como eles dependem uns dos outros.
4. [Componentes do Worker](#4-componentes-do-worker): outbox, consumidores de eventos e rotinas em segundo plano.
5. [Eventos de integração](#5-eventos-de-integração): quem publica e quem consome cada evento.

O nível 4 do C4 (código) não está aqui: as classes estão no próprio código, e as regras de fronteira entre módulos são
verificadas pelos testes de arquitetura (`src/backend/tests/Bank.ArchitectureTests`).

> Mantenha este documento junto com o código: uma spec que cria um módulo, um container, um evento ou uma integração
> externa atualiza o diagrama correspondente no mesmo PR.

## 1. Contexto

```mermaid
C4Context
    title Bank: diagrama de contexto

    Person(pf, "Cliente pessoa física", "Abre conta, transfere, consulta extrato, usa o cartão de crédito, paga faturas e aprova ou recusa as cobranças que recebe.")
    Person(pj, "Cliente pessoa jurídica", "Além do que a PF faz, emite cobranças e acompanha os recebíveis.")

    System(bank, "Bank", "Contas e carteiras, transferências, cartão de crédito, cobranças e notificações.")

    System_Ext(bandeira, "Bandeira de cartão", "Serviço externo (simulado em src/bandeira): registra cartões, autoriza compras e decide estornos.")
    Person_Ext(operador, "Operador da bandeira", "Aprova ou recusa estornos na bandeira.")
    System_Ext(observabilidade, "Coletor de telemetria", "Aspire Dashboard: traces, métricas e logs via OTLP.")

    Rel(pf, bank, "Usa", "HTTPS")
    Rel(pj, bank, "Usa", "HTTPS")
    Rel(bank, bandeira, "Registra cartões, autoriza compras, pede estornos e busca avisos", "HTTPS + X-Api-Key")
    Rel(operador, bandeira, "Decide estornos", "HTTPS")
    Rel(bank, observabilidade, "Exporta telemetria", "OTLP")
    Rel(bandeira, observabilidade, "Exporta telemetria", "OTLP")

    UpdateLayoutConfig($c4ShapeInRow="3", $c4BoundaryInRow="1")
```

A bandeira é o único sistema fora do processo do Bank, e ele funciona sem ela: compras no cartão ficam indisponíveis
(503), mas o restante segue. Detalhes em [integração com serviços externos](integracao-servicos-externos.md).

## 2. Containers

```mermaid
C4Container
    title Bank: diagrama de containers

    Person(cliente, "Cliente PF ou PJ")

    System_Boundary(bank, "Bank") {
        Container(frontend, "Frontend", "React, TypeScript, Vite, nginx", "Telas desktop e mobile. O nginx serve o SPA e encaminha /api e /otlp.")
        Container(api, "API", ".NET 10, Minimal APIs", "Endpoints HTTP dos módulos, autenticação JWT e gravação do outbox na mesma transação.")
        Container(worker, "Worker", ".NET 10, Worker Service", "Despacha o outbox, consome eventos e executa as rotinas em segundo plano.")
        ContainerDb(postgres, "Banco do Bank", "PostgreSQL 18", "Um schema por módulo: identidade, contas, transferencias, cartoes, cobrancas, notificacoes e mensageria.")
        ContainerQueue(rabbitmq, "Broker", "RabbitMQ 4", "Exchanges e filas por assinatura, com filas de espera e DLQ.")
    }

    System_Boundary(bandeiraSistema, "Bandeira de cartão (externa)") {
        Container(bandeira, "Bandeira API", ".NET 10, HTTPS na 8443", "Cartões, autorizações com reserva, estornos e avisos.")
        ContainerDb(bandeiraDb, "Banco da bandeira", "PostgreSQL 18", "Dados próprios da bandeira.")
    }

    System_Ext(aspire, "Aspire Dashboard", "Coletor OTLP")

    Rel(cliente, frontend, "Usa", "HTTPS")
    Rel(frontend, api, "Chama", "JSON/HTTP em /api")
    Rel(frontend, aspire, "Envia telemetria do navegador", "OTLP/HTTP em /otlp")
    Rel(api, postgres, "Lê e grava, aplica as migrations na partida", "EF Core, Npgsql")
    Rel(api, bandeira, "Autoriza compras, pede estornos", "HTTPS")
    Rel(worker, postgres, "Lê o outbox e grava efeitos dos eventos", "EF Core, Npgsql")
    Rel(worker, rabbitmq, "Publica e consome eventos", "AMQP")
    Rel(worker, bandeira, "Confirma reservas, envia avisos, registra pendentes, busca decisões de estorno", "HTTPS")
    Rel(bandeira, bandeiraDb, "Lê e grava", "Npgsql")
    Rel(api, aspire, "Traces, métricas e logs", "OTLP")
    Rel(worker, aspire, "Traces, métricas e logs", "OTLP")

    UpdateLayoutConfig($c4ShapeInRow="3", $c4BoundaryInRow="1")
```

| Container | Pasta | Serviço no Compose | Porta local |
| --- | --- | --- | --- |
| Frontend | `src/frontend` | `frontend` | 3000 |
| API | `src/backend/src/Bank.Api` | `api` | 8080 (`/scalar/v1`) |
| Worker | `src/backend/src/Bank.Worker` | `worker` | sem porta publicada |
| Banco do Bank | — | `postgres` | 5432 |
| Broker | — | `rabbitmq` | 5672 e 15672 (management) |
| Bandeira API | `src/bandeira` | `bandeira` | 8443 |
| Banco da bandeira | — | `bandeira-postgres` | sem porta publicada |
| Aspire Dashboard | `docker/aspire-dashboard` | `aspire-dashboard` | 18888 (UI), 4317 e 4318 (OTLP) |

A API não publica no RabbitMQ: ela grava o evento na tabela de outbox (schema `mensageria`) no mesmo commit da
operação, e o Worker o publica depois. Assim um evento nunca sai sem a operação ter sido gravada, nem fica perdido se o
broker estiver fora do ar.

## 3. Componentes da API

A API e o Worker hospedam os mesmos módulos (`src/backend/src/Modulos`), registrados em um ponto único
(`RegistroModulos`). Cada módulo tem um projeto interno (`Bank.Modulos.<Nome>`, tudo `internal`) e um projeto de
contrato público (`Bank.Modulos.<Nome>.Contratos`). Um módulo só conhece o contrato de outro, nunca o interno, e só
lê e grava o próprio schema.

```mermaid
C4Component
    title API: módulos e dependências entre eles

    Container(frontend, "Frontend", "React")
    System_Ext(bandeira, "Bandeira de cartão")

    Container_Boundary(api, "API (Bank.Api)") {
        Component(identidade, "Identidade", "Bank.Modulos.Identidade", "Cadastro PF/PJ, login, JWT, sessão com refresh token e permissões.")
        Component(contas, "Contas", "Bank.Modulos.Contas", "Carteiras, saldo, lançamentos, extrato e dados bancários.")
        Component(transferencias, "Transferências", "Bank.Modulos.Transferencias", "Transferências entre carteiras e limites PF.")
        Component(cartoes, "Cartões", "Bank.Modulos.Cartoes", "Cartão de crédito, faturas, pagamento parcial, estornos e cliente da bandeira.")
        Component(cobrancas, "Cobranças", "Bank.Modulos.Cobrancas", "Cobranças da PJ por link ou enviadas a uma pessoa, com prazo, aprovação e recusa; pagamento com cartão e recebíveis.")
        Component(notificacoes, "Notificações", "Bank.Modulos.Notificacoes", "Caixa de notificações do cliente: lista, contagem de não lidas e marcar como lida. Os eventos são consumidos no Worker.")
        Component(kernel, "SharedKernel", "Bank.SharedKernel.*", "Resultado, calendário, unidade de trabalho, outbox, base web e hospedagem.")
    }

    ContainerDb(postgres, "Banco do Bank", "PostgreSQL")

    Rel(frontend, identidade, "Cadastro, login, sessão", "HTTP")
    Rel(frontend, contas, "Carteira e extrato", "HTTP")
    Rel(frontend, transferencias, "Transferir", "HTTP")
    Rel(frontend, cartoes, "Cartão e faturas", "HTTP")
    Rel(frontend, cobrancas, "Cobranças e recebíveis", "HTTP")
    Rel(frontend, notificacoes, "Sino, painel e página de notificações", "HTTP")

    Rel(identidade, contas, "Abre a conta no cadastro", "IAberturaContas")
    Rel(transferencias, contas, "Consulta e movimenta carteiras", "IConsultasContas, IMovimentacaoContas")
    Rel(cartoes, contas, "Debita o pagamento da fatura", "IMovimentacaoContas")
    Rel(cobrancas, contas, "Debita o pagador e credita o recebedor", "IMovimentacaoContas")
    Rel(cobrancas, cartoes, "Paga cobrança com cartão, pede estorno", "IPagamentosCartoes, IConsultasCartoes")
    Rel(cartoes, bandeira, "Autoriza compras e estornos", "HTTPS, ClienteBandeira")
    Rel(transferencias, identidade, "Consulta titulares", "IConsultasIdentidade")
    Rel(notificacoes, cartoes, "Localiza a fatura de cada notificação", "IConsultasCartoes")

    Rel(identidade, postgres, "schema identidade")
    Rel(contas, postgres, "schema contas")
    Rel(transferencias, postgres, "schema transferencias")
    Rel(cartoes, postgres, "schema cartoes")
    Rel(cobrancas, postgres, "schema cobrancas")
    Rel(notificacoes, postgres, "schema notificacoes")
    Rel(kernel, postgres, "schema mensageria (outbox)")

    UpdateLayoutConfig($c4ShapeInRow="3", $c4BoundaryInRow="1")
```

Para não poluir o diagrama, ficaram de fora o uso de `IConsultasIdentidade` (autorização e titulares) por todos os
módulos e o uso do `SharedKernel` por todos eles. Mapa completo dos contratos consumidos:

| Módulo | Contratos de outros módulos que usa |
| --- | --- |
| Identidade | Contas (`IAberturaContas`) |
| Contas | Identidade (`IConsultasIdentidade`, `ICarteiraDoTitular`) |
| Transferências | Identidade (`IConsultasIdentidade`); Contas (`IConsultasContas`, `IMovimentacaoContas`) |
| Cartões | Identidade (`IConsultasIdentidade`); Contas (`IConsultasContas`, `IMovimentacaoContas`) |
| Cobranças | Identidade (`IConsultasIdentidade`); Contas (`IConsultasContas`, `IMovimentacaoContas`); Cartões (`IConsultasCartoes`, `IPagamentosCartoes`) |
| Notificações | Identidade (`IConsultasIdentidade`); Cartões (`IConsultasCartoes`, para a competência e a sequência da fatura na leitura); formatos dos eventos de Transferências, Cobranças e Cartões |

Nenhum ciclo: Cartões não conhece Cobranças, e nenhum módulo conhece Notificações.

## 4. Componentes do Worker

```mermaid
C4Component
    title Worker: mensageria e rotinas em segundo plano

    ContainerDb(postgres, "Banco do Bank", "PostgreSQL")
    ContainerQueue(rabbitmq, "Broker", "RabbitMQ")
    System_Ext(bandeira, "Bandeira de cartão")

    Container_Boundary(worker, "Worker (Bank.Worker)") {
        Component(topologia, "TopologiaNaInicializacao", "SharedKernel.Mensageria", "Declara exchanges, filas, filas de espera e DLQ a partir das assinaturas dos módulos.")
        Component(despachante, "DespachanteOutbox", "SharedKernel.Mensageria", "Lê o outbox e publica no broker, levando o traceparent nos cabeçalhos.")
        Component(consumidores, "ConsumidoresDeEventos", "SharedKernel.Mensageria", "Consumidor genérico: idempotência por eventos_processados, nova tentativa e DLQ.")
        Component(notificacoes, "Notificações", "Bank.Modulos.Notificacoes", "Grava as notificações de transferência, cobrança (emitida, paga, recusada, expirada e cancelada) e fatura (fechada e perto do vencimento).")
        Component(cartoesEventos, "Cartões: avisos à bandeira", "Bank.Modulos.Cartoes", "Confirma reservas e repassa faturas pagas/vencidas, estornos e limite liberado.")
        Component(rotinasCartoes, "Cartões: rotinas", "Bank.Modulos.Cartoes", "Processamento diário (compras e faturas), registro de cartões pendentes, avisos de estorno e expiração.")
        Component(rotinasCobrancas, "Cobranças: rotinas", "Bank.Modulos.Cobrancas", "Processamento dos recebíveis e expiração das cobranças enviadas a uma pessoa.")
        Component(limpezaSessoes, "Identidade: limpeza de sessões", "Bank.Modulos.Identidade", "Remove sessões encerradas.")
    }

    Rel(topologia, rabbitmq, "Declara a topologia", "AMQP")
    Rel(despachante, postgres, "Lê eventos pendentes", "schema mensageria")
    Rel(despachante, rabbitmq, "Publica", "AMQP")
    Rel(rabbitmq, consumidores, "Entrega", "AMQP")
    Rel(consumidores, notificacoes, "transferencia.concluida, cobranca.emitida, cobranca.paga, cobranca.recusada, cobranca.expirada, cobranca.cancelada, cartoes.fatura-liberada, cartoes.lembrete-vencimento-gerado")
    Rel(consumidores, cartoesEventos, "cartoes.*")
    Rel(cartoesEventos, bandeira, "Confirma e avisa", "HTTPS")
    Rel(rotinasCartoes, bandeira, "Registra pendentes, busca avisos de estorno", "HTTPS")
    Rel(notificacoes, postgres, "schema notificacoes")
    Rel(rotinasCartoes, postgres, "schema cartoes")
    Rel(rotinasCobrancas, postgres, "schema cobrancas")
    Rel(limpezaSessoes, postgres, "schema identidade")

    UpdateLayoutConfig($c4ShapeInRow="3", $c4BoundaryInRow="1")
```

As rotinas diárias de Cartões, dos recebíveis e da expiração de cobranças herdam de `RotinaDiariaHospedada`: rodam na
partida, à 00:00 de Brasília e a cada intervalo, cada uma em seu serviço hospedado, para que a falha de uma não afete as
outras. A de expiração roda também em fins de semana e feriados; antes dela, a API já trata a cobrança vencida como
expirada, e a rotina grava a situação e publica o aviso ao lojista.

## 5. Eventos de integração

Todo evento sai pelo outbox, é versionado (`V1`) e é consumido com idempotência (tabela
`mensageria.eventos_processados`, pelo nome do consumidor).

```mermaid
flowchart LR
    transferencias["Transferências"] -- transferencia.concluida --> notificacoes["Notificações"]
    cobrancas["Cobranças"] -- "cobranca.emitida<br/>cobranca.paga<br/>cobranca.recusada<br/>cobranca.expirada<br/>cobranca.cancelada" --> notificacoes
    cartoes["Cartões"] -- "cartoes.fatura-liberada<br/>cartoes.lembrete-vencimento-gerado" --> notificacoes
    cartoes -- "cartoes.compra-registrada<br/>cartoes.fatura-paga<br/>cartoes.fatura-vencida<br/>cartoes.estorno-solicitado<br/>cartoes.limite-liberado" --> cartoesWorker["Cartões no Worker"]
    cartoesWorker -- HTTPS --> bandeira[("Bandeira")]
```

| Evento | Publicado por | Fila | Consumido por | Efeito |
| --- | --- | --- | --- | --- |
| `transferencia.concluida` | Transferências | `notificacoes.transferencias.fila` | Notificações | Notifica origem e destino |
| `cobranca.emitida` | Cobranças | `notificacoes.cobrancas-emitidas.fila` | Notificações | "Nova cobrança" para a destinatária da cobrança direcionada (a por link não gera notificação) |
| `cobranca.paga` | Cobranças | `notificacoes.cobrancas.fila` | Notificações | Notifica pagador e recebedor |
| `cobranca.recusada` | Cobranças | `notificacoes.cobrancas-recusadas.fila` | Notificações | "Cobrança recusada" para o lojista |
| `cobranca.expirada` | Cobranças (rotina de expiração) | `notificacoes.cobrancas-expiradas.fila` | Notificações | "Cobrança expirada" para o lojista |
| `cobranca.cancelada` | Cobranças | `notificacoes.cobrancas-canceladas.fila` | Notificações | "Cobrança cancelada" para a destinatária da cobrança direcionada (a por link não gera notificação) |
| `cartoes.fatura-liberada` | Cartões (rotina diária) | `notificacoes.faturas-liberadas.fila` | Notificações | "Fatura fechada" para o titular |
| `cartoes.lembrete-vencimento-gerado` | Cartões (rotina diária) | `notificacoes.lembretes-vencimento.fila` | Notificações | "Fatura perto do vencimento" para o titular |
| `cartoes.compra-registrada` | Cartões | `cartoes.bandeira.compra-registrada.fila` | Cartões (Worker) | Confirma a reserva na bandeira |
| `cartoes.fatura-paga` | Cartões | `cartoes.bandeira.fatura-paga.fila` | Cartões (Worker) | Avisa a bandeira do limite liberado pela fatura |
| `cartoes.fatura-vencida` | Cartões | `cartoes.bandeira.fatura-vencida.fila` | Cartões (Worker) | Avisa a bandeira da fatura vencida |
| `cartoes.estorno-solicitado` | Cartões | `cartoes.bandeira.estorno-solicitado.fila` | Cartões (Worker) | Pede o estorno na bandeira |
| `cartoes.limite-liberado` | Cartões | `cartoes.bandeira.limite-liberado.fila` | Cartões (Worker) | Avisa a bandeira do limite liberado por estorno |

As filas de Cartões usam uma política de nova tentativa longa (até cerca de 24 h), porque o que se espera é a bandeira
voltar, não a correção de um erro de processamento.

## Documentos relacionados

- [Guia de desenvolvimento](desenvolvimento.md)
- [Integração com serviços externos](integracao-servicos-externos.md)
- [Extração de um módulo como serviço](extracao-de-modulo.md)
- Topologia da mensageria: [`specs/010-mensageria-rabbitmq/contracts/topologia-e-mensagens.md`](../specs/010-mensageria-rabbitmq/contracts/topologia-e-mensagens.md)
