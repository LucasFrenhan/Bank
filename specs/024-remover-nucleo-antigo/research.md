# Research: Remover o núcleo antigo

**Spec**: [spec.md](spec.md) | **Plan**: [plan.md](plan.md) | **Data**: 2026-11-30

Cada item registra a decisão, o motivo e as alternativas rejeitadas. Os números de FR e US são os
da spec.

## R1. Estado de partida (o que sobrou no núcleo antigo)

Levantamento em `1918b2e` (merge da spec 023):

- `Bank.Domain`: só `DomainAssemblyMarker`.
- `Bank.Application`: `Usuarios/RegistrarUsuario.cs` (comando, resposta e caso de uso) e
  `DependencyInjection.AddApplication` (registra o caso de uso e o `TimeProvider`).
- `Bank.Infrastructure`:
  - `Persistencia/`: `BankDbContext` (`EventoOutbox` e `EventoProcessado`, schema `public`),
    configurações das duas tabelas, `PersistenciaOptions`, `MigracoesNaInicializacao`,
    `SqlEmbutido`, 19 migrations e o snapshot;
  - `Persistencia/Sql/`: `Consultas/` (`RegistrarEventoProcessado.sql` e
    `ReservarEventosPendentes.sql`), `Migracoes/` (4 scripts de preenchimento) e `Procedures/`
    (6 scripts, todos usados só pelas migrations antigas);
  - `Mensageria/`: 19 arquivos (conexão, sessão, topologia, despachante, base de consumo, os dois
    consumidores de Notificações, política de nova tentativa, cabeçalhos, telemetria, estado,
    opções, `SaidaDeEventosOutbox`, `MensagemRabbitMq` e as entidades do outbox);
  - `DependencyInjection`: `AddInfrastructure` (API), `AddPersistencia` (API e Worker) e
    `AddMensageria` (Worker).
- Hosts: a API chama `AddApplication().AddInfrastructure()` e mapeia o cadastro em
  `Bank.Api/Endpoints/AutenticacaoEndpoints.cs`; o Worker chama `AddPersistencia().AddMensageria()`
  e usa `EstadoMensageria` (saúde) e `TelemetriaMensageria.Nome` (exportação).
- Objetos de banco no `public` na `main`: `outbox_eventos`, `eventos_processados`, o histórico
  `__EFMigrationsHistory` (19 linhas) e a função `impedir_alteracao_de_registro_imutavel()`, sem
  nenhum trigger que a use.
- Testes: 13 arquivos de integração, 13 de unidade e 6 de arquitetura citam o núcleo antigo
  (lista no plano).
- `ExcecoesConhecidas.Todas` já está vazia.

## R2. Cadastro de usuário no módulo Identidade (US1; FR-001 a FR-004)

**Decisão**:

- `RegistrarUsuario` (comando, resposta e caso de uso) vai para
  `Bank.Modulos.Identidade/Application/Usuarios/`, `internal`, registrado em
  `ModuloIdentidade.AddModuloIdentidadeApi`.
- O endpoint `POST /api/v1/autenticacao/registrar` sai do host e vai para
  `Bank.Modulos.Identidade/Endpoints/AutenticacaoEndpoints.cs`, no grupo que já mapeia login,
  renovação e saída. Rota, nome (`Registrar`), resumo, tags, respostas e `Location` iguais.
- A tradução de falhas usa `ResultadoHttp.ParaProblema(TitulosProblema)` de
  `Bank.SharedKernel.Web`, como os outros endpoints do módulo, nunca o
  `Bank.Api.ErrorHandling.ResultadoHttpExtensions` do host (MOD-03). Os títulos são os que o host
  combina hoje: `ErrosIdempotencia.Titulos.Combinar(ErrosIdentidade.Titulos).Combinar(ErrosContas.Titulos)`,
  para nenhum `title` mudar. `ErrosContas` vem do contrato de Contas. Se `ResultadoHttpExtensions`
  ficar sem uso no host, sai também.
- `Bank.Modulos.Identidade.csproj` ganha a referência a `Bank.Modulos.Contas.Contratos`
  (`IAberturaContas`, `NovaConta`, `CarteiraId`). Não há ciclo de projeto: Identidade →
  Contas.Contratos → Identidade.Contratos.
- `ICadastroIdentidade`, `NovoUsuario` e `UsuarioPreparado` saem do contrato público de Identidade
  e ficam internos em `Application/Usuarios/`, porque o único consumidor passa a ser o próprio
  módulo. O caso de uso continua chamando a abstração; só muda a visibilidade. Princípio V: o
  contrato público pode mudar sem versão, com todos os consumidores ajustados no mesmo PR.

**Motivo**: é o caso de uso de Identidade (cria o usuário) que precisa abrir a conta na mesma
transação (Princípio IV); a dependência Identidade → contrato de Contas é a mesma que Cobranças →
Contas já tem. Mantê-lo no host seria regra de aplicação fora de módulo.

**Alternativas rejeitadas**:

- Levar o cadastro para Contas: Contas teria que criar o usuário pelo contrato de Identidade, e a
  validação de e-mail, documento e senha é de Identidade. A spec já decidiu (Clarificação 1).
- Manter `ICadastroIdentidade` público: não sobra consumidor externo; manter contrato sem uso
  amplia a superfície que os outros módulos podem acoplar.

**Achados da implementação (Phase 3)**:

- `ICadastroIdentidade.cs` também declarava `ICarteiraDoTitular`, porta implementada pelo módulo Contas. Ela
  continua pública no contrato de Identidade, agora em arquivo próprio (`ICarteiraDoTitular.cs`); só os tipos de
  cadastro ficaram internos.
- `IdentificadoresTipadosTests.Application_AssinaturasPublicasNaoUsamGuidCruComoIdentificador` verificava os tipos
  públicos do assembly `Bank.Application`. Sem o assembly, o teste ficou sem objeto e saiu; o caso de uso, agora
  interno, continua usando `UsuarioId` e `CarteiraId`.
- O recorte `openapi-identidade.main.json` não precisou ser regerado: `ContratoHttpIdentidadeTests` e `OpenApiTests`
  passaram sem mudança.

**Atenção**: o documento OpenAPI tem de ficar idêntico (`OpenApiTests`). Se o recorte por módulo
dos testes de contrato HTTP (`Contratos/openapi-identidade.main.json`) for feito pelo assembly do
endpoint, o cadastro passa a aparecer no recorte de Identidade: a referência é regerada a partir
do documento completo da `main` (o documento completo não muda) e a mudança é registrada no PR.

## R3. Bloco técnico de mensageria (US2; FR-005, FR-006, FR-010)

**Decisão**: novo projeto `src/SharedKernel/Bank.SharedKernel.Mensageria`, namespace raiz
`Bank.SharedKernel.Mensageria`:

- `Persistencia/` (namespace `Bank.SharedKernel.Mensageria.Persistencia`):
  - `MensageriaDbContext` (schema `mensageria`), as configurações de `EventoOutbox` e
    `EventoProcessado` e `Migrations/`;
  - `LegadoDoNucleoAntigo` e `HistoricoDoNucleoAntigo` (R7);
  - `Sql/Consultas/`: os dois `.sql` atuais, agora com `mensageria.` explícito, e os dois de
    leitura do histórico legado;
  - `Sql/Migracoes/AssumirOutboxDoNucleoAntigo.sql`.
- `Transporte/` (namespace `Bank.SharedKernel.Mensageria.Transporte`): o conteúdo da pasta
  `Mensageria/` atual, sem renomear arquivos. São a conexão, a sessão, a topologia, o
  despachante, o consumo, a política, os cabeçalhos, a telemetria, o estado, as opções,
  `MensagemRabbitMq`, as entidades do outbox e `SaidaDeEventosOutbox`. O nome evita o namespace
  repetido `Mensageria.Mensageria`.
- `RegistroMensageria` (público, ponto de registro):
  - `AddMensageria(configuracao)`: API e Worker. Contexto de dados na conexão compartilhada e
    `ISaidaDeEventos`.
  - `AddMensageriaApi(configuracao)`: só API. Inscreve o contexto nas migrations da inicialização
    (R9).
  - `AddMensageriaWorker()`: só Worker. Opções, conexão, estado, telemetria, topologia,
    despachante e os consumidores das assinaturas (R4).
- Superfície pública, a mesma que o Worker usa hoje: `RegistroMensageria`, `MensageriaOptions`,
  `EstadoMensageria` e `TelemetriaMensageria.Nome`. O resto é `internal`, com `InternalsVisibleTo`
  para os três projetos de teste.
- Pacotes vindos de `Bank.Infrastructure`: `RabbitMQ.Client`, `OpenTelemetry.Api`, EF Core
  Relational, Npgsql EF e EF Design (privado). Nenhum pacote novo.
- Referências: `Bank.SharedKernel` e `Bank.SharedKernel.Infrastructure`. Nenhum módulo, host ou
  `.Contratos`.

**Justificativa de Shared Kernel (Princípio VIII)**: é infraestrutura técnica comum (transporte de
eventos e outbox), sem regra de um contexto, sem tipo de evento, fila ou consumidor de módulo
(R4). Fica separado de `Bank.SharedKernel.Infrastructure` porque só os hosts o referenciam: os
módulos usam `ISaidaDeEventos`, `IManipuladorDeEventos` e `AssinaturaDeEventos` do kernel puro e
o registro de `Bank.SharedKernel.Infrastructure`. Assim, um módulo não consegue alcançar o broker
nem o contexto do outbox, e a regra de arquitetura verifica isso (R11).

**Alternativas rejeitadas**:

- Um "módulo" `Modulos/Mensageria`: não é contexto de negócio, não tem contrato de domínio, e as
  regras MOD-01/MOD-02 tratariam o uso de `ISaidaDeEventos` como dependência entre módulos.
- Juntar em `Bank.SharedKernel.Infrastructure`: os módulos já referenciam esse projeto, e o
  RabbitMQ ficaria ao alcance deles.
- Manter `Bank.Infrastructure` só com a mensageria: o nome descreve uma camada que deixou de
  existir, e a spec pede a remoção (FR-017).

## R4. Assinaturas de eventos declaradas pelo módulo (FR-006, FR-006a, FR-009)

**Decisão**:

- No kernel puro (`Bank.SharedKernel/Aplicacao/EntradaDeEventos.cs`), novo record
  `AssinaturaDeEventos(string NomeConsumidor, string Fila, string RoutingKey, bool ComFilasEspera)`.
  Ver [contracts/assinatura-de-eventos.md](contracts/assinatura-de-eventos.md).
- Em `Bank.SharedKernel.Infrastructure/Mensageria/EntradaDeEventosRegistro.cs`, a extensão
  `AddEntradaDeEventos<TManipulador>(AssinaturaDeEventos)`. Ela registra o manipulador keyed
  scoped pelo `NomeConsumidor` e a assinatura como singleton. Notificações troca as duas linhas
  `AddKeyedScoped` por duas chamadas e declara as assinaturas em
  `Infrastructure/Mensageria/AssinaturasNotificacoes.cs`, junto de `NomesConsumidores`.
- A mensageria deriva os nomes derivados com as mesmas regras de hoje:
  - DLQ: raiz da fila (sem `.fila`) + `.dlq`;
  - routing key da DLQ: routing key + `.dlq`;
  - filas de espera: raiz + `.espera.<ms>`.

  Com isso, `notificacoes.transferencias.fila` gera `notificacoes.transferencias.dlq` e
  `transferencia.concluida.dlq`, iguais aos de hoje. `TopologiaTests` e
  `TopologiaMensageriaTests` provam a igualdade.
- `TopologiaMensageria.DeclararAsync` recebe as assinaturas (`IEnumerable<AssinaturaDeEventos>`
  injetado) em vez da lista estática `Filas`. `Transferencias` e `Cobrancas` saem do bloco.
- Os dois consumidores específicos somem. Um único `ConsumidoresDeEventos` (BackgroundService)
  roda uma sessão por assinatura, com a lógica atual de `ConsumidorEventos`, que passa a receber a
  assinatura em vez de `protected abstract DescritorFila Fila`.
- Verificação na partida (`StartAsync` de `ConsumidoresDeEventos`), com mensagem clara:
  - cada assinatura tem um `IManipuladorDeEventos` keyed com o mesmo nome;
  - cada `IManipuladorDeEventos` keyed registrado tem uma assinatura. A lista vem dos descritores
    da coleção de serviços, guardada por `AddMensageriaWorker` como `ServicosRegistrados`. A
    coleção é a mesma instância lida depois do `Build`, então inclui o que os módulos registraram
    depois;
  - não há nome de consumidor nem fila repetidos.
- Logs: `EventId`, nomes, mensagens e campos iguais. A categoria do logger passa a ser
  `Bank.SharedKernel.Mensageria.…ConsumidoresDeEventos`, a mesma para os dois consumidores (antes
  era um tipo por consumidor). É o caso previsto no edge case "categoria acompanha o namespace". O
  consumidor continua identificado por `{Consumidor}` e pelo span `"{fila} process"`.

**Motivo**: o bloco não pode conhecer nomes de módulos (FR-006). A associação continua pelo nome
do consumidor, como na spec 023. Derivar DLQ e espera mantém a assinatura mínima e impede nomes
inconsistentes.

**Alternativas rejeitadas**:

- Assinatura com DLQ e routing key da DLQ explícitas: duplica uma regra que já é a mesma para
  todas as filas, e um erro de digitação mudaria a topologia em silêncio.
- Um `BackgroundService` por assinatura registrado pelo módulo: o módulo teria que conhecer o tipo
  do consumidor (interno da mensageria), ou a mensageria exporia um tipo genérico público.
- Descobrir manipuladores por `KeyedService.AnyKey`: devolve as instâncias, não as chaves.

## R5. Outbox e eventos processados no schema `mensageria` (FR-007, FR-008, FR-010)

**Decisão**:

- `MensageriaDbContext` com `HasDefaultSchema("mensageria")`, histórico
  `mensageria.__EFMigrationsHistory` e inscrito na unidade de trabalho compartilhada
  (`AddContextoDeDados`).
- As tabelas, colunas, chaves, índices (`ix_outbox_eventos_pendentes`) e o filtro parcial do
  índice ficam como estão. O SQL de consulta passa a qualificar `mensageria.`.
- `SaidaDeEventosOutbox` e o registro do evento processado (`ConsumidorEventos`) usam o
  `MensageriaDbContext` do escopo. Como é o mesmo `NpgsqlConnection` e a mesma transação dos
  módulos, o evento continua no commit da operação (Princípio IV) e o processado no commit do
  consumo.
- Tabelas compartilhadas, sem coluna de módulo (Clarificação 2, RN-03).

**Ordem dos participantes da unidade**: a unidade grava na ordem de registro. Hoje o
`BankDbContext` é registrado primeiro (`AddPersistencia` antes de `AddModulos`). Os hosts mantêm
`AddMensageria` antes de `AddModulos`, para a ordem de gravação não mudar.

## R6. Uma migration por contexto, gerada do modelo (FR-011, FR-013, FR-014)

**Decisão**: o histórico de cada um dos seis módulos é trocado por uma migration nova, `Inicial`,
gerada pelo EF a partir do modelo atual (`dotnet ef migrations add Inicial` depois de apagar a
pasta `Migrations/`). O bloco de mensageria nasce com a sua `Inicial`. Cada `Inicial` cria o schema
e tudo o que é do contexto:

- tabelas, colunas, chaves, índices, checks, sequências e `HasData` (`bancos` em Contas e
  `bandeiras` em Cartões), gerados pelo EF;
- funções e triggers por `migrationBuilder.Sql(...)`, lendo os `.sql` do módulo:
  - Contas: `CriarFuncaoDigitoConta.sql`, **antes** das tabelas, porque os checks de dígito a
    citam, e `ProtegerLancamentosEmContas.sql`;
  - Transferências: `ProtegerTransferencias.sql`;
  - Cartões: `ProtegerRegistrosDeCartao.sql`.
- `Down` com `DropSchema` em cascata não é necessário. O `Down` gerado pelo EF basta, mais o
  `DROP FUNCTION` dos objetos criados por SQL.

Saem os `.sql` usados só pelas migrations antigas:

- Contas: `MoverFuncaoDigitoParaContas`, `DevolverFuncaoDigitoParaPublic` e
  `RemoverProtecaoLancamentosEmContas`;
- Transferências: `RemoverProtecaoTransferencias`;
- Cartões: `RemoverProtecaoRegistrosDeCartao`;
- todo `Bank.Infrastructure/Persistencia/Sql/Migracoes` e `Procedures`.

`LancamentosDeAberturaNaInicializacao` (Contas) continua igual.

**Motivo**: as linhas de base de hoje não criam nada (R1 da spec 018 a 023), e reconstruir num
banco vazio a sequência antiga (19 migrations do núcleo intercaladas com 12 dos módulos) exigiria
manter o `BankDbContext` e o SQL de `public`. Uma migration por contexto, do modelo, é
independente de qualquer outro contexto (FR-011).

**Riscos e como são cobertos**:

- Diferença de nome entre o que o EF gera hoje e o que as migrations antigas criaram (por
  exemplo, um índice renomeado à mão). A comparação de estrutura do teste de FR-020a pega
  qualquer diferença em tabelas, colunas, tipos, nulidade, padrões, índices (com definição),
  restrições (com definição), sequências, funções (com corpo) e triggers.
- Ordem das colunas: as tabelas antigas cresceram por `ADD COLUMN`. A ordem física não é
  contrato. A comparação ordena as colunas por nome, e nenhum código depende da posição (as
  consultas `.sql` nomeiam as colunas).
- Valor atual de sequências: num banco existente nada é recriado (R7), então o valor é
  preservado.

**Alternativas rejeitadas**:

- Tornar as linhas de base atuais condicionais (`CREATE TABLE IF NOT EXISTS` no `public`, depois
  o `MoverParaSchema…` de hoje): cada linha de base teria que recriar o estado do `public` daquele
  momento, inclusive `public.impedir_alteracao_de_registro_imutavel()` compartilhada por três
  módulos, que é justamente o que a spec manda remover.
- Migration nova idempotente sobre o histórico atual (`IF NOT EXISTS` em tudo): o SQL do EF não
  é idempotente, e escrever toda a estrutura à mão duplicaria o modelo.

## R7. Banco existente: conversão do histórico (FR-012, FR-014, US3)

**Decisão**: antes das migrations, um passo de **conversão**, numa única transação do
PostgreSQL (DDL é transacional). Ele leva um banco na versão da `main` ao estado "todas as
`Inicial` aplicadas", sem recriar nada:

1. **Classificação** de cada contexto pelo próprio histórico, lido com o `IHistoryRepository` do
   EF (`ExistsAsync` e `GetAppliedMigrationsAsync`). A mensageria, sem histórico próprio, consulta
   o legado (`ILegadoDeMigracoes`), que lê `public.__EFMigrationsHistory` por `.sql` fixos:
   - **Atual**: todos os ids aplicados estão entre as migrations do assembly (hoje, `{Inicial}`;
     no futuro, podem existir pendentes);
   - **Na main**: os ids aplicados (ou os do legado) são exatamente o `historicoDaMain` do
     contexto (para a mensageria, as 19 migrations do núcleo antigo);
   - **Vazio**: não há histórico próprio nem legado;
   - **Desatualizado**: qualquer outro caso.
2. **Consistência**: só seguem dois casos. Ou todos os contextos são Vazio (banco novo), ou
   nenhum é Vazio nem Desatualizado (cada um Atual ou Na main). A transação impede estado misto
   no meio da conversão. Um Desatualizado, ou Vazio misturado com outros estados, falha antes de
   mudar qualquer coisa. A mensagem lista cada contexto, o estado e o que falta. Exemplo: banco
   anterior à spec 023, com o histórico de Notificações inexistente e o núcleo antigo em
   `AdicionarSessoes`.
3. **Conversão** de cada contexto Na main, em ordem, na mesma transação:
   - mensageria primeiro, por `ILegadoDeMigracoes.AssumirAsync`, que executa o `.sql` fixo
     `Sql/Migracoes/AssumirOutboxDoNucleoAntigo.sql`:
     - `CREATE SCHEMA mensageria`;
     - `ALTER TABLE public.outbox_eventos SET SCHEMA mensageria` e o mesmo para
       `eventos_processados`;
     - `DROP FUNCTION public.impedir_alteracao_de_registro_imutavel()`;
     - `DROP TABLE public."__EFMigrationsHistory"`;
   - em todos os contextos, o histórico próprio passa a ter só a `Inicial`, com o SQL do
     `IHistoryRepository`:
     - `GetCreateIfNotExistsScript` cria o histórico onde ele não existe (na mensageria);
     - `GetDeleteScript` apaga as linhas antigas;
     - `GetInsertScript` insere a `Inicial`.
4. Commit. Depois, `MigrateAsync` de cada contexto, na ordem de registro: num banco convertido
   ou atual, nada é pendente (FR-015); num banco vazio, cada `Inicial` cria o próprio schema.

O coordenador não executa SQL escrito à mão nem monta identificadores por string. Todo o SQL
específico do `public` fica em `.sql` fixos do bloco de mensageria, com `public` escrito
literalmente (regra de SQL puro da constituição).

As linhas antigas são removidas, e não só complementadas, para o histórico refletir as migrations
do assembly. Também evita que uma `Inicial` futura seja comparada com ids que não existem mais.

**Motivo**: `ALTER TABLE … SET SCHEMA` move as tabelas do outbox sem cópia, com linhas, índices e
restrições (FR-012), como nas specs 018 a 023. Os dados dos módulos nem são tocados, só os
históricos. A transação única garante "falha sem migrar nada" (FR-014). O SQL de histórico vem do
próprio EF, sem SQL escrito à mão por contexto.

**Alternativas rejeitadas**:

- Conversão escrita como migration de cada contexto: uma migration não sabe em que estado está o
  banco antes de rodar, e falharia num banco vazio ou existente.
- Script único que conhece todos os schemas, num lugar só: tocaria o schema de todos os módulos,
  contra a regra "o SQL de um módulo só toca o schema dele". Com o `IHistoryRepository`, cada
  contexto mexe só no próprio histórico; só os três `.sql` do legado citam `public`, e o bloco de
  mensageria é o herdeiro desses objetos.
- Coordenador com o schema e a tabela do legado como parâmetros: identificadores não são
  parâmetros de SQL, e montá-los por string no C# viola a regra de SQL puro.
- Exigir que quem opera rode um script manual antes do deploy: viola o critério de subir a
  aplicação nos dois casos (US3).

**Achados da implementação (Phase 6)**:

- **Classificação fora da transação**: no EF 10, a verificação do histórico consulta a tabela de
  histórico e trata o erro "relação não existe" como resposta. Dentro de uma transação do
  PostgreSQL, esse erro aborta a transação (25P02). Por isso a classificação, que só lê, roda
  antes; a transação é aberta só para a conversão, e só quando há contexto Na main. A garantia do
  FR-014 se mantém: todos os contextos são classificados antes de qualquer mudança, e a conversão
  é atômica.
- **Banco inexistente**: os testes (e um ambiente novo sem `POSTGRES_DB`) partem de um banco que
  ainda não existe, e quem o cria é o `MigrateAsync` do EF. O coordenador trata esse caso como
  "todos Vazio" e vai direto às migrations.
- **`Down` das `Inicial`**: o `DROP FUNCTION` das funções criadas por SQL fica em `.sql` do módulo
  (`RemoverFuncoesDeContas.sql`, `RemoverFuncaoDeTransferencias.sql`,
  `RemoverFuncaoDeCartoes.sql`), e não como texto no C# (regra de SQL puro). Os `.sql` de remoção
  antigos religavam os triggers à função do `public` e não serviam.
- **Código gerado**: as pastas `Migrations/` dos seis módulos ganharam o mesmo `.editorconfig` da
  mensageria (`generated_code = true`), porque a `Inicial` gerada usa matrizes constantes (CA1861).

## R8. Onde fica a ordem das migrations (FR-015)

**Decisão**: os sete serviços `Migracoes<X>NaInicializacao` e o do núcleo antigo são substituídos
por um único coordenador em `Bank.SharedKernel.Infrastructure/Persistencia/`:

- `MigracoesNaInicializacao`, serviço hospedado registrado uma vez (`TryAddEnumerable`), que lê
  `Persistencia:AplicarMigracoesNaInicializacao` (mesma chave);
- `AddMigracoesNaInicializacao<TContexto>(historicoDaMain, legado)`, chamado por cada
  `AddModulo<X>Api` e por `AddMensageriaApi`. Ele inscreve o contexto como `ContextoMigravel`:
  tipo, ids da `main` e, só na mensageria, o `ILegadoDeMigracoes` que lê e assume o `public`. A
  assinatura está em
  [contracts/migracoes-na-inicializacao.md](contracts/migracoes-na-inicializacao.md).

O coordenador executa os passos 1 a 4 do R7. O registro do coordenador acontece na primeira
chamada, a da mensageria (antes de `AddModulos`). Por isso ele continua antes de
`LancamentosDeAberturaNaInicializacao` (Contas), que precisa das tabelas. Os serviços hospedados
partem em sequência.

A lista "histórico da `main`" de cada contexto fica numa constante do contexto
(`HistoricoDaMain`), em `Infrastructure/Persistencia/Migrations/HistoricoDaMain.cs` do módulo.
Ela só serve para a conversão e pode ser apagada, numa spec futura, quando não houver mais banco
na versão anterior.

**Motivo**: a verificação de todos os contextos precisa acontecer antes de qualquer mudança (FR-014),
então alguém precisa ver todos. O coordenador é técnico, não conhece nenhum módulo: recebe a
lista por DI. O Worker continua sem migrar.

**Alternativas rejeitadas**:

- Manter um serviço por contexto, em ordem: o primeiro converteria o próprio contexto antes de o
  último descobrir que o banco está desatualizado.
- Coordenador no bloco de mensageria: misturaria persistência de todos os módulos com o
  transporte de eventos.

## R9. Banco na versão da `main` para os testes (FR-020, FR-020a)

**Decisão**:

- `tests/Bank.IntegrationTests/Migracao/BancoNaMain.sql`: script congelado, gerado uma vez a
  partir de `1918b2e`. O banco vazio é migrado pela `main` (API em `Testing` contra um contêiner) e
  despejado com
  `pg_dump --no-owner --no-privileges --inserts --schema=public --schema=identidade … --schema=notificacoes`.
  Inclui estrutura, dados semeados e os sete históricos. Linhas `\restrict`/`\unrestrict` (pg_dump
  18) e `SET` de sessão incompatíveis com execução pelo Npgsql são removidos. O cabeçalho registra
  a origem, o comando e o commit.
- **Achado da T002**: reaplicado pelo Npgsql e despejado de novo, o script dá o mesmo dump, exceto
  o texto de 13 `CHECK … IN (…)`, que o PostgreSQL reescreve de forma equivalente na ida e volta
  (`ANY ((ARRAY[…])::text[])` vira `ANY (ARRAY[(…)::text, …])`). A comparação de estrutura do
  `MigracaoBancoTests` normaliza as duas formas. Na mesma conferência, o histórico do núcleo
  antigo tem 19 migrations, e não 21 como estava no levantamento; os documentos foram corrigidos.
- `MigracaoBancoTests` (FR-020a) com quatro testes:
  1. **Banco vazio**: migra; confere os sete schemas e que `public` não tem objeto de aplicação
     (SC-005).
  2. **Banco existente**: aplica `BancoNaMain.sql` e popula, por SQL de teste, usuários, carteiras,
     lançamentos, transferências, cartões, faturas, cobranças, recebíveis, notificações, eventos
     do outbox (publicado e pendente) e eventos processados. Fotografa as linhas por tabela, migra
     e confere: linhas iguais, outbox e processados em `mensageria`, valor das sequências igual,
     `public` vazio. Depois sobe o Worker e confere que o pendente é publicado e que o processado
     reentregue é descartado (US3, cenário 4).
  3. **Banco desatualizado**: aplica `BancoNaMain.sql`, apaga a última linha do histórico
     `public`, migra e espera a exceção com a mensagem. Depois confere que a estrutura e os
     históricos continuam iguais ao script.
  4. **Estrutura igual**: banco vazio migrado × banco existente migrado. Compara as tabelas, as
     colunas (nome, tipo, nulidade, padrão), as definições de índices e de restrições, as
     sequências, as funções (assinatura e corpo), os triggers, os históricos e o conteúdo das
     tabelas semeadas, nos sete schemas e em `public` (FR-013, SC-004).
  - E a segunda inicialização não aplica nada: `GetPendingMigrations` vazio e os históricos
    iguais (US3, cenário 5).
- Saem os testes de migração por módulo e das migrations antigas, cujo estado final passa a ser
  coberto pelo teste 4 e pelos testes de restrições e imutabilidade que já existem:
  - `MigracaoIdentidadeTests`, `MigracaoContasTests`, `MigracaoTransferenciasTests`,
    `MigracaoCartoesTests`, `MigracaoCobrancasTests` e `MigracaoNotificacoesTests`;
  - `MigracaoOrigemLancamentoTests`, `CodigoCobrancaMigracaoTests`, `DadosBancariosMigracaoTests`
    e `ScriptsDadosBancariosTests`.

  Antes de remover cada um, confere-se que toda asserção sobre o estado final tem equivalente em
  outro teste. As asserções de restrições e triggers estão em `DadosBancariosRestricoesTests`,
  `RestricoesCartoesTests` e `RazaoEImutabilidadeTests`. O que faltar é levado para
  `MigracaoBancoTests`.

**Motivo**: sem as migrations antigas, não dá mais para "migrar até a `main`" no teste. O script
congelado é o único jeito de reproduzir fielmente o banco de produção.

**Alternativa rejeitada**: manter as migrations antigas num projeto só de teste. Seria o
`BankDbContext` de volta, com o SQL de `public`.

**Achados da implementação (Phase 6)**:

- **`ScriptsDadosBancariosTests` fica**: ele não testa migration, e sim os scripts operacionais de
  `scripts/sql/dados-bancarios` contra o banco migrado; os scripts só usam os schemas `identidade`
  e `contas`. Removê-lo tiraria cobertura de comportamento (FR-020). Saíram 9 arquivos, não 10.
- **Fins de linha do script congelado**: o `pg_dump` sai em LF, mas o `Out-File` do PowerShell,
  usado para gravá-lo, trocou por CRLF. Isso mudava o corpo das funções em relação ao banco real
  (a comparação de estrutura apontou a diferença). O arquivo voltou a LF, a saída fiel do
  `pg_dump`; nenhuma linha de conteúdo mudou.
- **Worker no cenário 4**: o teste sobe o `BankWorkerFactory` contra o banco convertido e um vhost
  próprio do RabbitMQ, sem a API do `AmbienteMensageria`.

## R10. Hosts, build e container (FR-017)

**Decisão**:

- API (`Program.cs`): `AddMensageria(cfg).AddMensageriaApi(cfg)` no lugar de
  `AddApplication().AddInfrastructure(cfg)`. `MapAutenticacaoEndpoints` sai (R2), e o
  `TimeProvider` já é registrado pelos módulos e pelo `AddBancoCompartilhado`.
- Worker: `AddMensageria(cfg).AddMensageriaWorker()`, antes de `AddModulos`. `SaudeEndpoints` e
  `TelemetriaWorker` passam a usar `Bank.SharedKernel.Mensageria`.
- `Bank.slnx`: saem os três projetos e entra `Bank.SharedKernel.Mensageria` na pasta
  `/src/SharedKernel/`.
- `Dockerfile`: saem os três `COPY` de `.csproj` e entra o do projeto novo.
- `.csproj` dos hosts e dos testes: referências trocadas.
- Pastas `src/Bank.Domain`, `src/Bank.Application` e `src/Bank.Infrastructure` removidas por
  `git rm -r` depois do `git mv` do que muda de lugar, para o histórico seguir os arquivos.

## R11. Verificação de arquitetura (FR-018, US4)

**Decisão**:

- `RegrasFronteira`:
  - sai `NucleoAntigo` (e os dois regexes);
  - entra `KernelMensageria` (`^Bank\.SharedKernel\.Mensageria(\.|$)`), fora de `KernelPuro`;
  - MOD-03 passa a ser "Módulo depende de um host ou da mensageria": o módulo não pode usar
    nenhum tipo de `Bank.SharedKernel.Mensageria`;
  - MOD-05 passa a cobrir `KernelMensageria`: não depende de módulo nem de host. O kernel puro, a
    infra comum e a web comum também não dependem dela;
  - MOD-06 fica "Host usa interno de módulo";
  - MOD-07 perde a parte do núcleo antigo.

  As descrições mudam junto, e `DeteccaoRegrasTests` ganha iscas novas em
  `Bank.ArchitectureTests.Exemplos/Violacoes`: um módulo usando a mensageria e a mensageria usando
  um módulo.
- `LayerDependencyTests`:
  - saem as regras do núcleo antigo (Domain, Application e Infrastructure);
  - ficam as dos hosts: endpoints da API sem EF ou Npgsql; Worker sem EF, Npgsql, RabbitMQ ou a
    persistência da mensageria; ninguém depende do Worker;
  - `Regras_NaoSaoVazias` passa a listar `Bank.Api.Endpoints`, `Bank.Worker` e
    `Bank.SharedKernel.Mensageria`.
- `CarregadorArquitetura`, `IdentificadoresTipadosTests` e `SqlEmbutidoTests`: trocam os
  assemblies do núcleo pelo da mensageria. `SqlEmbutidoTests` passa a varrer o `.sql` do bloco.
- `ExcecoesConhecidas.Todas` continua vazia (SC-003).

**Momento**: a classificação `KernelMensageria`, e a regra MOD-05 que vale para ela, entram na
etapa 4 do plano, junto com o projeto. Sem isso, o regex `^Bank\.SharedKernel(\.|$)` trataria o
bloco como kernel puro, e o uso de EF Core, Npgsql e RabbitMQ seria violação MOD-05, o que deixa
o build vermelho sem exceção possível. A etapa 6 fica com o resto: remoção do núcleo antigo,
MOD-03, MOD-06, MOD-07 e as iscas.

## R12. Documentação e emenda (FR-019, FR-022)

**Decisão**:

- **Constituição** (emenda MINOR, 1.3.0 → 1.4.0). Pelo processo de governança, vai em
  issue, branch `docs/<issue>-constituicao-fim-transicao` e PR próprios, mesclados antes do PR
  desta spec:
  - sai o parágrafo "Período de transição", substituído por "Transição concluída (#58)";
  - a estrutura do repositório cita `SharedKernel/Bank.SharedKernel.Mensageria`;
  - a regra de SQL puro ganha o bloco de mensageria como dono do outbox e perde o caminho do
    núcleo antigo;
  - o Princípio II perde as camadas globais `Api → Application → Domain` e passa a falar só das
    camadas dentro de cada módulo;
  - o racional do VIII perde o "hoje".
- **Modelo do plano** (`.specify/templates/plan-template.md`): o comentário do gate do Princípio
  VIII perde "ou no núcleo antigo". Vai no mesmo PR da emenda.
- **`docs/desenvolvimento.md`**: sem núcleo antigo, com a seção "Mensageria" (onde ficam o
  outbox, o SQL e como um módulo declara uma assinatura) e "Migrations" (uma `Inicial` por
  contexto e a conversão da `main`).
- **`docs/extracao-de-modulo.md`** (FR-022): o roteiro para Notificações com banco próprio:
  - dados: banco próprio, cópia do schema `notificacoes`, `eventos_processados` próprio;
  - entrada de eventos: a mesma fila, consumida pelo serviço com a mesma assinatura;
  - verificação síncrona de destinatários em Identidade: vira consulta HTTP ou réplica por
    evento;
  - idempotência: as duas camadas continuam;
  - observabilidade: os mesmos nomes de medidor e fonte, mais o `traceparent` que já viaja;
  - implantação: um contêiner, um serviço no Compose e os healthchecks;
  - o que as specs 017 a 024 já deixaram pronto.

## R13. Dependências

Nenhum pacote novo. O projeto `Bank.SharedKernel.Mensageria` herda os pacotes que eram de
`Bank.Infrastructure`. `Microsoft.Extensions.Identity.Core` e
`Microsoft.AspNetCore.Authentication.JwtBearer` saem com `Bank.Infrastructure`, porque nenhum tipo
restante os usa: Identidade já os referencia.

## R14. Comentário na #67 (FR-016)

Ao abrir o PR, um comentário na #67 registra:

- o que foi para `mensageria` (2 tabelas, com linhas, índices e restrições);
- o que saiu de `public`: o histórico com 19 linhas e a função
  `impedir_alteracao_de_registro_imutavel()`;
- que cada contexto passou a ter uma `Inicial` gerada do modelo;
- como a conversão da `main` funciona, e que um banco desatualizado falha sem migrar;
- a sequência de deploy (R15).

## R15. Sequência de deploy e o Worker (edge case "Worker antes da API")

**Decisão**: documentar a sequência "parar o Worker, subir a API (migra), subir o Worker novo".
Ela vai em `docs/desenvolvimento.md`, no quickstart e no comentário da #67.

Fora dessa sequência:

- um Worker novo contra um banco ainda não convertido falha ao consultar
  `mensageria.outbox_eventos`;
- um Worker antigo contra um banco convertido falha ao consultar `public.outbox_eventos`.

Nos dois casos, `SessaoMensageria.ExecutarAsync` encerra a sessão do despachante ou do consumidor
e abre outra com espera crescente. Os eventos ficam no outbox e as mensagens na fila (sem ACK).
Nada se perde, e o Worker se recupera sozinho quando banco e código coincidem. A T058 confere
isso manualmente.

**Alternativa rejeitada**: o Worker esperar a migração (consultar os históricos na partida).
Seria um mecanismo novo só para este deploy, e o comportamento de hoje já é de recuperação.

**Resultado da T058** (Compose num projeto separado, `bank-t058`, com volumes próprios):

- Na sequência de deploy, a API converteu o banco da `main` (`public` vazio; `mensageria` com
  as duas tabelas e o histórico; cada histórico só com a `Inicial`). Saldo e cartão criados na
  `main` continuaram visíveis; filas, argumentos e bindings ficaram idênticos aos da `main`; o
  Worker ficou pronto com os dois consumidores; uma operação nova publicou o evento e gerou as
  notificações; reiniciar a API não aplicou nada.
- Fora da sequência, o Worker novo antes da API se recuperou sozinho: os 2 eventos pendentes
  foram publicados assim que a API migrou, sem perda.
- **Divergência**: a espera **não** é crescente nessa janela. A sessão do despachante chega a se
  estabelecer (o RabbitMQ responde) e só depois falha no banco; como foi estabelecida,
  `SessaoMensageria` zera a espera e reabre a cada ~16 ms, com um aviso "sessão perdida" por
  tentativa (cerca de 1.300 linhas em 30 s). É o comportamento da spec 010, que esta spec não
  muda; na sequência de deploy documentada a janela não existe. Fica como melhoria futura
  (espera mínima entre sessões perdidas).
- Na primeira partida sobre um banco sem `mensageria.__EFMigrationsHistory`, o EF registra a
  sondagem do histórico como `Failed executing DbCommand` (nível de erro). É a sondagem descrita
  no R7, não uma falha.
- O e2e (`npx playwright test`) passou: 119 verdes e 13 pulados por projeto. Os testes de faturas
  preparam dados com `docker compose exec postgres`, que usa o projeto `bank`; num projeto
  separado, rode com `COMPOSE_PROJECT_NAME=<projeto>`.
