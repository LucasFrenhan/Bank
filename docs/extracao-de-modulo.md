# Extração de um módulo como serviço

Roteiro para tirar um módulo do monólito e rodá-lo como serviço próprio, com o módulo
**Notificações** como exemplo
([`specs/024-remover-nucleo-antigo`](../specs/024-remover-nucleo-antigo/spec.md), FR-022). Nenhuma
extração foi feita: o documento mostra o caminho e o que já está pronto para ele.

Para a parte síncrona (contrato HTTP, resiliência, TLS, reserva com confirmação), o primeiro serviço fora do processo
é a bandeira de cartão: veja [integração com serviços externos](integracao-servicos-externos.md).

## 1. Objetivo e o que já está pronto

Notificações é o melhor candidato: não movimenta saldo, só consome eventos e não tem rota HTTP. As
specs 017 a 024 deixaram pronto:

- **Módulo isolado** (spec 023): todo o código em `src/backend/src/Modulos/Notificacoes/`, `internal`,
  com um único ponto de registro (`ModuloNotificacoes`). As regras de fronteira (MOD-01 a MOD-07)
  garantem que nenhum outro módulo usa o interno dele.
- **Dados próprios**: o schema `notificacoes`, sem chave estrangeira, join nem SQL para outro
  schema, com contexto (`NotificacoesDbContext`) e histórico de migrations próprios.
- **Migration própria** (spec 024): a `Inicial` de Notificações cria o schema num banco vazio, sem
  depender de nenhum outro contexto.
- **Contrato público**: Notificações não expõe tipos de negócio; ele usa só o contrato de Identidade
  (`IConsultasIdentidade`) e os formatos dos eventos, que estão nos contratos de Transferências
  (`TransferenciaConcluidaV1`) e de Cobranças (`CobrancaPagaV1`).
- **Entrada de eventos por assinatura** (spec 024): o módulo declara as filas que consome
  (`AssinaturasNotificacoes`) e registra os manipuladores com `AddEntradaDeEventos`. A mensageria não
  conhece nenhum nome do módulo.
- **Idempotência em duas camadas**: o evento processado (`eventos_processados`, pelo nome do
  consumidor) e o índice único `ux_notificacoes_auditoria_evento_tipo` na tabela do módulo.
- **Rastreamento**: o `traceparent` viaja nos cabeçalhos das mensagens, e o consumo continua o trace
  da operação que publicou o evento.

## 2. Dados

- O serviço ganha um **banco próprio** (ou um servidor PostgreSQL próprio). O schema `notificacoes`
  é criado pela `Inicial` do módulo; os dados existentes são copiados uma vez, com
  `pg_dump --schema=notificacoes` do banco do monólito e restauração no banco novo, numa janela em
  que o consumo do monólito está parado.
- O serviço tem a **sua tabela de eventos processados**, com a mesma estrutura de
  `mensageria.eventos_processados`. Para não reprocessar eventos já tratados, copie as linhas com
  `nome_consumidor` de Notificações (`notificacoes-transferencias` e `notificacoes-cobrancas`).
- Depois da extração, o monólito apaga o schema `notificacoes` numa migration de limpeza, e o
  coordenador de migrations deixa de inscrever o `NotificacoesDbContext`.

## 3. Entrada de eventos

- O serviço consome as **mesmas filas** (`notificacoes.transferencias.fila` e
  `notificacoes.cobrancas.fila`) com as **mesmas `AssinaturaDeEventos`**. Topologia, DLQ, filas de
  espera e contagem de tentativas não mudam, porque derivam da assinatura.
- O serviço precisa do mesmo transporte (conexão, sessão, política de nova tentativa e consumidor
  genérico). O caminho mais curto é referenciar `Bank.SharedKernel.Mensageria` no host do serviço,
  como o Worker faz hoje.
- O monólito **para de registrar** as assinaturas de Notificações (sai a linha do módulo nos
  `RegistroModulos`). Como as filas são duráveis, as mensagens publicadas durante a troca esperam na
  fila e são consumidas pelo serviço.
- Ordem: pare o consumo no monólito, copie os dados (seção 2) e suba o serviço.

## 4. Dependência síncrona: os destinatários em Identidade

Hoje, antes de gravar, o caso de uso verifica em Identidade se os destinatários existem
(`IConsultasIdentidade`, chamada em processo). Fora do monólito há duas opções:

| Opção | Prós | Contras |
| --- | --- | --- |
| **Chamada HTTP** a um endpoint interno de Identidade | Dado sempre atual; pouca mudança no caso de uso | O consumo passa a depender da disponibilidade de Identidade; uma falha vira nova tentativa ou DLQ |
| **Réplica alimentada por evento** (Identidade publica `usuario.cadastrado`) | O serviço funciona com Identidade fora do ar | Consistência eventual: um evento pode chegar antes do cadastro replicado; exige evento novo e tratamento de ordem |

Com a política de novas tentativas que já existe, a chamada HTTP é a opção mais simples: uma
indisponibilidade curta de Identidade é absorvida pelas filas de espera.

## 5. Transação

- Hoje, o evento processado e as notificações são gravados **num único commit**, na
  `IUnidadeDeTrabalho` compartilhada, antes do ACK.
- No serviço, o mesmo commit acontece **no banco dele**: a tabela de eventos processados e a de
  notificações ficam no mesmo banco, e a unidade de trabalho continua uma só.
- **Nenhuma saga**: Notificações não movimenta saldo nem devolve nada a outro contexto. Uma falha só
  leva a mensagem à nova tentativa ou à DLQ.

## 6. Observabilidade

- Os mesmos nomes: a fonte e o medidor de mensageria (`Bank.Mensageria`) e o medidor do módulo
  (`Bank.Notificacoes`). Painéis e alertas continuam valendo, só com outro `service.name`.
- O trace segue da operação que publicou o evento até o consumo no serviço, pelo `traceparent` dos
  cabeçalhos.
- O serviço exporta por OTLP, como a API e o Worker.

## 7. Implantação

- **Contêiner** próprio, no molde do Worker: SDK Web só para os endpoints de saúde, sem rotas de
  negócio.
- **Serviço no Compose** (`notificacoes`), dependente do PostgreSQL do serviço e do RabbitMQ.
- **Healthchecks**: `/health` (vivo) e `/health/pronto` (consumidores inscritos), como no Worker.
- **Configuração**: `ConnectionStrings:Bank` (o banco do serviço), seção `Mensageria` (broker),
  `Persistencia:AplicarMigracoesNaInicializacao` e a exportação OTLP.

## 8. Passo a passo resumido

1. Criar o host do serviço com `AddMensageria`, `AddMensageriaWorker` e o registro do módulo
   Notificações; trocar `IConsultasIdentidade` pela implementação escolhida (seção 4).
2. Criar o banco do serviço e aplicar a `Inicial` de Notificações e a da mensageria.
3. Parar o consumo de Notificações no monólito e copiar o schema `notificacoes` e os eventos
   processados dos dois consumidores.
4. Subir o serviço e conferir `/health/pronto`, as filas e o trace de uma transferência.
5. Remover o módulo do monólito (registro, projetos e schema) num PR próprio.

**Fora deste documento**: fazer a extração, separar o outbox por módulo e mudar o formato dos
eventos.
