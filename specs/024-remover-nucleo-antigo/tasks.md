---

description: "Lista de tarefas da feature 024-remover-nucleo-antigo"
---

# Tasks: Remover o núcleo antigo

**Input**: Design documents from `specs/024-remover-nucleo-antigo/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo ou rede de segurança: o teste é escrito antes e falha primeiro. Entram aqui as
  assinaturas, a verificação na partida do Worker, o coordenador de migrations, a conversão da
  `main` e as iscas de arquitetura.
- Código movido: a prova é a suíte existente. As mudanças permitidas pelo FR-020 são só de
  referência: namespaces, projetos, acesso interno para testes e o schema `mensageria` no SQL de
  preparação.

**Organization**: as fases seguem a **ordem de implementação do plano** (etapas 1 a 7), não a
prioridade. Cada fase termina num commit verde.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `ski/` | `back/src/SharedKernel/Bank.SharedKernel.Infrastructure/` |
| `skm/` | `back/src/SharedKernel/Bank.SharedKernel.Mensageria/` |
| `mid/` | `back/src/Modulos/Identidade/Bank.Modulos.Identidade/` |
| `midc/` | `back/src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos/` |
| `mct/` | `back/src/Modulos/Contas/Bank.Modulos.Contas/` |
| `mtr/` | `back/src/Modulos/Transferencias/Bank.Modulos.Transferencias/` |
| `mca/` | `back/src/Modulos/Cartoes/Bank.Modulos.Cartoes/` |
| `mco/` | `back/src/Modulos/Cobrancas/Bank.Modulos.Cobrancas/` |
| `mno/` | `back/src/Modulos/Notificacoes/Bank.Modulos.Notificacoes/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `exe/` | `back/tests/Bank.ArchitectureTests.Exemplos/` |
| `fe/` | `src/frontend/` |

**Convenção para mover código**:

- usar `git mv`, para o histórico seguir o arquivo;
- trocar só o namespace (e `public` → `internal` quando o tipo entra num módulo ou no bloco de
  mensageria e não está na superfície pública do contrato);
- manter nomes de classe, membros, comentários, mensagens de log e `EventId`.

**Convenção para migrations**:

- `dotnet ef migrations add Inicial --project <projeto> --startup-project back/src/Bank.Api --context <Contexto> --output-dir Infrastructure/Persistencia/Migrations`
  (no bloco de mensageria, `--output-dir Persistencia/Migrations`);
- classe gerada `internal`;
- conferir com `dotnet ef migrations has-pending-model-changes`.

**Remoção de projeto do núcleo**: tirar do `back/Bank.slnx`, das `ProjectReference` dos hosts e dos
testes e do `back/Dockerfile` (linhas `COPY src/Bank.<X>/Bank.<X>.csproj`), e só então
`git rm -r` da pasta.

---

## Phase 1: Setup (script congelado da `main`)

**Purpose**: reproduzir nos testes o banco na versão da `main` antes de qualquer mudança de código
(research R9, plano etapa 1).

- [X] T001 Gerar `it/Migracao/BancoNaMain.sql` a partir do código em `1918b2e` (o HEAD atual, antes de qualquer mudança):
  - subir um PostgreSQL 18 descartável: `docker run -d --name bank-main -e POSTGRES_PASSWORD=bank -p 55432:5432 postgres:18`;
  - migrar com a API em `Testing`
    (`dotnet run --project back/src/Bank.Api --no-launch-profile`):
    - `ASPNETCORE_ENVIRONMENT=Testing`, porque `appsettings.Testing.json` já liga
      `Persistencia:AplicarMigracoesNaInicializacao` e `CriarLancamentosDeAberturaNaInicializacao`;
    - `ConnectionStrings__Bank=Host=localhost;Port=55432;Database=bank;Username=postgres;Password=bank`
      (criar antes o banco `bank` com `docker exec bank-main createdb -U postgres bank`);
    - `Jwt__ChaveAssinatura` com qualquer valor de 32+ caracteres, que `appsettings.json` não
      traz (é o que o `BankApiFactory` injeta);
    - esperar a API logar que está pronta e pará-la. Sem cadastros, nenhum lançamento de
      abertura é criado;
  - despejar com `pg_dump --no-owner --no-privileges --inserts --schema=public --schema=identidade --schema=contas --schema=transferencias --schema=cartoes --schema=cobrancas --schema=notificacoes`
    (de dentro do contêiner, `docker exec bank-main pg_dump -U postgres …`);
  - remover as linhas `\restrict`/`\unrestrict`, `SELECT pg_catalog.set_config('search_path', …)`
    e qualquer meta-comando do psql, que o Npgsql não executa;
  - remover o `CREATE SCHEMA public` se o dump o tiver;
  - cabeçalho com a origem (`specs/024-remover-nucleo-antigo`, research R9), o commit `1918b2e`, o
    comando usado e o aviso "não editar à mão; congelado".
- [X] T002 Conferir o script: aplicar `BancoNaMain.sql` num banco vazio do mesmo contêiner pelo
  Npgsql (um `NpgsqlCommand` com o texto inteiro), despejar de novo com o mesmo comando e comparar
  com o original (diferença zero, exceto o cabeçalho). Incluir `Migracao/BancoNaMain.sql` como
  `<None CopyToOutputDirectory="PreserveNewest" />` em `it/Bank.IntegrationTests.csproj`. Remover o
  contêiner. Commit `test(migracao): banco congelado na versão da main`.

**Checkpoint**: script versionado; nenhum código mudou.

---

## Phase 2: Foundational

Sem pré-requisito bloqueante além da Phase 1: cada história traz a própria fundação, na ordem do
plano. A Phase 4 cria as abstrações do Shared Kernel usadas pelas Phases 5 e 6.

---

## Phase 3: User Story 1 - Cadastro de usuário no módulo Identidade (Priority: P1) 🎯 MVP

**Goal**: o cadastro passa a ser um caso de uso interno de Identidade, com o endpoint mapeado pelo
módulo. `Bank.Application` sai da solução (FR-001 a FR-004; research R2; contrato
[registro-mensageria.md](contracts/registro-mensageria.md)).

**Independent Test**: `RegistrarTests`, `AtomicidadeCadastroTests`, `CadastroConcorrenteTests`,
`DadosBancariosCadastroTests`, `RegistrarUsuarioTests`, `CadastroIdentidadeTests`, `OpenApiTests` e
`ContratoHttpIdentidadeTests` verdes sem mudar asserções.

- [ ] T003 [US1] Referenciar o contrato de Contas em `mid/Bank.Modulos.Identidade.csproj`:
  `<ProjectReference Include="..\..\Contas\Bank.Modulos.Contas.Contratos\Bank.Modulos.Contas.Contratos.csproj" />`,
  com um comentário citando a spec 024, FR-004.
- [ ] T004 [US1] Tornar internos os tipos de cadastro:
  - `git mv midc/ICadastroIdentidade.cs mid/Application/Usuarios/ICadastroIdentidade.cs`;
  - namespace `Bank.Modulos.Identidade.Application.Usuarios`;
  - `ICadastroIdentidade`, `NovoUsuario` e `UsuarioPreparado` (e o que mais o arquivo declarar)
    passam a `internal`;
  - ajustar os `using` de `mid/Application/Usuarios/CadastroIdentidade.cs` e de
    `mid/ModuloIdentidade.cs`.
- [ ] T005 [US1] Mover o caso de uso:
  - `git mv app/Usuarios/RegistrarUsuario.cs mid/Application/Usuarios/RegistrarUsuario.cs`;
  - namespace `Bank.Modulos.Identidade.Application.Usuarios`;
  - `RegistrarUsuarioComando`, `UsuarioRegistrado` e `RegistrarUsuario` `internal`;
  - atualizar o resumo do XML doc: "caso de uso de Identidade que abre a conta pelo contrato de
    Contas (specs/024-remover-nucleo-antigo, R2)", sem mudar a lógica.
- [ ] T006 [US1] Registrar `services.AddScoped<RegistrarUsuario>()` em `ModuloIdentidade.AddModuloIdentidadeApi` (`mid/ModuloIdentidade.cs`).
- [ ] T007 [US1] Levar o endpoint de cadastro para o módulo:
  - mover o conteúdo de `api/Endpoints/AutenticacaoEndpoints.cs` para
    `mid/Endpoints/AutenticacaoEndpoints.cs`: `RegistrarAsync`, `RegistrarRequisicao`,
    `UsuarioRegistradoResposta` e a constante `RotaCarteiraDoTitular` = `"/api/v1/carteiras/minha"`;
  - mapear no mesmo grupo `/api/v1/autenticacao` (tag `Autenticação`) já usado por login,
    renovação e saída;
  - manter `.WithName("Registrar")`, `.WithSummary("Cadastra um usuário PF ou PJ e cria sua carteira.")`,
    `.Produces<UsuarioRegistradoResposta>(201)`, `.ProducesValidationProblem()` e
    `.ProducesProblem(409)`, e a ordem de mapeamento que mantém o documento OpenAPI idêntico;
  - tipos de requisição e resposta com a mesma forma, para o schema OpenAPI não mudar;
  - tradução das falhas pelo `ResultadoHttp.ParaProblema(TitulosProblema)` de
    `Bank.SharedKernel.Web` (o dos outros endpoints do módulo), nunca pelo
    `Bank.Api.ErrorHandling` do host (MOD-03). Usar os títulos que o host combina hoje,
    `ErrosIdempotencia.Titulos.Combinar(ErrosIdentidade.Titulos).Combinar(ErrosContas.Titulos)`,
    num campo estático do endpoint (research R2);
  - `git rm api/Endpoints/AutenticacaoEndpoints.cs` e tirar `MapAutenticacaoEndpoints` de
    `api/Program.cs`;
  - se `api/ErrorHandling/ResultadoHttpExtensions.cs` ficar sem uso
    (`git grep -n "ResultadoHttpExtensions\|ParaProblema()" back/src/Bank.Api`), `git rm`, e
    ajustar os testes que o citem só na referência.
- [ ] T008 [US1] Remover `Bank.Application`:
  - `api/Program.cs` sem `using Bank.Application` e sem `.AddApplication()`. O `TimeProvider` já
    é registrado pelo `AddBancoCompartilhado`; conferir;
  - `api/Bank.Api.csproj`, `wrk/Bank.Worker.csproj`, `infra/Bank.Infrastructure.csproj` e os
    `.csproj` de `ut/`, `it/` e `arq/` sem a referência;
  - `back/Bank.slnx` e `back/Dockerfile` sem o projeto;
  - `git rm -r app/`.
- [ ] T009 [P] [US1] Testes de unidade com as referências novas:
  - `git mv ut/Application/RegistrarUsuarioTests.cs ut/Modulos/Identidade/RegistrarUsuarioTests.cs`
    (ou a pasta onde ficam os testes de Identidade) com `using Bank.Modulos.Identidade.Application.Usuarios`;
  - `ut/Application/CadastroIdentidadeTests.cs` com o namespace novo de `ICadastroIdentidade`;
  - o mesmo para qualquer outro teste que use `NovoUsuario` ou `UsuarioPreparado`.
- [ ] T010 [P] [US1] Arquitetura sem `Bank.Application`:
  - `arq/LayerDependencyTests.cs`: sem `typeof(Bank.Application.DependencyInjection)` no carregador
    e sem as duas regras `Application_*`. As camadas globais saem de vez nas T028 e T053;
  - em `Regras_NaoSaoVazias`, tirar `^Bank\.Application$`;
  - `arq/Modulos/CarregadorArquitetura.cs` sem o assembly.
- [ ] T011 [US1] Rodar `dotnet build back/Bank.slnx -warnaserror` e `dotnet test back/Bank.slnx`.
  Se `ContratoHttpIdentidadeTests` falhar porque o recorte de Identidade passou a incluir o cadastro
  (research R2):
  - confirmar que `OpenApiTests` (documento completo) está verde;
  - regerar só `it/Contratos/openapi-identidade.main.json` pelo procedimento descrito no próprio
    teste e anotar no `research.md` (R2).

  Commit `refactor(identidade): cadastro de usuário no módulo Identidade`.

**Checkpoint**: US1 completa; `Bank.Application` não existe mais.

---

## Phase 4: User Story 2 (parte 1) - Assinaturas e consumidor genérico (Priority: P1)

**Goal**: Notificações declara as filas que consome, e a mensageria não conhece mais nenhum nome de
módulo. Tudo ainda dentro de `Bank.Infrastructure` (FR-006, FR-006a, FR-009; research R4; contrato
[assinatura-de-eventos.md](contracts/assinatura-de-eventos.md)).

**Independent Test**: `TopologiaTests`, `TopologiaMensageriaTests`, `ConsumoIdempotenteTests`,
`NovaTentativaEDlqTests`, `NotificacoesAuditoriaTests`, `NotificacoesCobrancaTests`,
`BrokerIndisponivelTests`, `RastreamentoMensageriaTests` e `DadosSensiveisMensageriaTests` verdes
sem mudar asserções, mais os testes novos abaixo.

### Testes primeiro

- [ ] T012 [P] [US2] Em `ut/SharedKernel/AssinaturaDeEventosTests.cs` (ou a pasta dos testes do Shared Kernel), testes do construtor de `AssinaturaDeEventos`:
  - campos vazios ou só com espaço lançam `ArgumentException`;
  - uma fila sem o sufixo `.fila` lança `ArgumentException`;
  - a assinatura válida guarda os quatro valores.

  Os testes falham (o tipo não existe).
- [ ] T013 [P] [US2] Em `ut/Infrastructure/TopologiaMensageriaTests.cs`, com uma assinatura de teste `("x-consumidor", "dominio.teste.fila", "teste.ocorrido", true)`, casos para os nomes derivados:
  - DLQ `dominio.teste.dlq`;
  - routing key da DLQ `teste.ocorrido.dlq`;
  - filas de espera `dominio.teste.espera.<ms>`;
  - argumentos da principal e das de espera iguais aos de hoje;
  - e as duas assinaturas de Notificações produzindo exatamente
    `notificacoes.transferencias.dlq`, `transferencia.concluida.dlq`, `notificacoes.cobrancas.dlq`
    e `cobranca.paga.dlq` (contrato, tabela "O que a mensageria deriva").

  Os casos existentes continuam, com a fonte trocada de `TopologiaMensageria.Transferencias` e
  `.Cobrancas` para as assinaturas de `AssinaturasNotificacoes` (acesso interno).
- [ ] T014 [P] [US2] Em `ut/Infrastructure/ConsumidorSemManipuladorTests.cs`, casos para a partida de `ConsumidoresDeEventos.StartAsync` com uma coleção de serviços montada no teste. Cada caso lança `InvalidOperationException` com o nome do consumidor na mensagem:
  - assinatura sem manipulador keyed (o caso atual, adaptado);
  - manipulador keyed sem assinatura;
  - duas assinaturas com o mesmo `NomeConsumidor`;
  - duas assinaturas com a mesma `Fila`;
  - e um caso de sucesso, com o par completo.

### Implementação

- [ ] T015 [US2] Em `sk/Aplicacao/EntradaDeEventos.cs`, acrescentar:

  ```csharp
  public sealed record AssinaturaDeEventos(string NomeConsumidor, string Fila, string RoutingKey, bool ComFilasEspera)
  ```

  - validação no construtor primário: `ArgumentException.ThrowIfNullOrWhiteSpace` nos três
    textos e `Fila` terminando em `.fila` (`StringComparison.Ordinal`), com mensagem clara;
  - XML doc citando a spec 024, R4, e o contrato `assinatura-de-eventos.md`.
- [ ] T016 [US2] Criar `ski/Mensageria/EntradaDeEventosRegistro.cs`:

  ```csharp
  public static IServiceCollection AddEntradaDeEventos<TManipulador>(this IServiceCollection servicos, AssinaturaDeEventos assinatura)
      where TManipulador : class, IManipuladorDeEventos
  ```

  Registra `AddKeyedScoped<IManipuladorDeEventos, TManipulador>(assinatura.NomeConsumidor)` e
  `AddSingleton(assinatura)`.
- [ ] T017 [US2] Em `mno/Infrastructure/Mensageria/AssinaturasNotificacoes.cs` (internal static), declarar:
  - `Transferencias = new(NomesConsumidores.Transferencias, "notificacoes.transferencias.fila", "transferencia.concluida", ComFilasEspera: true)`;
  - `Cobrancas = new(NomesConsumidores.Cobrancas, "notificacoes.cobrancas.fila", "cobranca.paga", ComFilasEspera: true)`.

  Em `mno/ModuloNotificacoes.cs`, trocar as duas linhas `AddKeyedScoped<IManipuladorDeEventos, …>`
  por `AddEntradaDeEventos<ManipuladorTransferenciaConcluida>(AssinaturasNotificacoes.Transferencias)`
  e `AddEntradaDeEventos<ManipuladorCobrancaPaga>(AssinaturasNotificacoes.Cobrancas)`.
- [ ] T018 [US2] Topologia pelas assinaturas, em `infra/Mensageria/TopologiaMensageria.cs`:
  - remover `DescritorFila`, `Transferencias`, `Cobrancas` e `Filas`;
  - acrescentar `FilaDlq(AssinaturaDeEventos)` (raiz + `.dlq`) e
    `RoutingKeyDlq(AssinaturaDeEventos)` (routing key + `.dlq`), ao lado de `FilaEspera`;
  - `ArgumentosFilaPrincipal`, `ArgumentosFilaEspera` e
    `DeclararAsync(IChannel, IReadOnlyList<AssinaturaDeEventos>, IReadOnlyList<int>, CancellationToken)`
    passam a receber a assinatura;
  - `PoliticaNovaTentativa`, `TopologiaNaInicializacao` e `DespachanteOutbox` recebem as
    assinaturas por `IEnumerable<AssinaturaDeEventos>` no construtor e repassam;
  - ajustar `ut/Infrastructure/PoliticaNovaTentativaTests.cs` e `DespachanteOutboxTests.cs` só na
    construção.
- [ ] T019 [US2] Consumidor genérico:
  - `infra/Mensageria/ConsumidorEventos.cs`: deixa de ser abstrato e recebe a
    `AssinaturaDeEventos` no construtor no lugar de `protected abstract DescritorFila Fila`.
    Lógica, logs, spans, métricas e `ArquivoRegistro` iguais; o `StartAsync` com a verificação
    sai;
  - novo `infra/Mensageria/ConsumidoresDeEventos.cs` (BackgroundService):
    - `StartAsync` faz as verificações da T014. A lista de keyed `IManipuladorDeEventos` vem de
      `ServicosRegistrados`, um singleton que guarda a `IServiceCollection` (o mesmo objeto, lido
      depois do `Build`), registrado por `AddMensageria`;
    - chama `estado.Registrar` para cada assinatura;
    - `ExecuteAsync` roda um `ConsumidorEventos` por assinatura com `Task.WhenAll`, cada um em
      `SessaoMensageria.ExecutarAsync(nome, …)`;
  - logger: `ILogger<ConsumidoresDeEventos>` repassado aos consumidores (research R4);
  - `git rm` de `ConsumidorNotificacoesTransferencia.cs` e `ConsumidorNotificacoesCobranca.cs`;
  - em `infra/DependencyInjection.AddMensageria` (o registro do Worker, que vira
    `AddMensageriaWorker` na T023): as duas linhas `AddHostedService<ConsumidorNotificacoes…>`
    saem e entram `AddSingleton(new ServicosRegistrados(services))` e
    `AddHostedService<ConsumidoresDeEventos>()`.
- [ ] T020 [US2] Rodar a suíte. Confirmar que T012 a T014 passam e que os testes de integração do Worker continuam verdes sem mudar asserções. Se algum teste localizar o log pela categoria antiga (`ConsumidorNotificacoesTransferencia`/`…Cobranca`), trocar só a categoria (edge case da spec). Commit `refactor(mensageria): assinaturas de eventos declaradas pelo módulo`.

**Checkpoint**: a mensageria não cita nenhum nome de fila, consumidor ou tipo de Notificações.

---

## Phase 5: User Story 2 (parte 2) - Bloco técnico de mensageria (Priority: P1)

**Goal**: o que resta de `Bank.Infrastructure` vai para `Bank.SharedKernel.Mensageria`, só como
mudança de lugar. O `BankDbContext` vai junto, ainda em `public` e com as 19 migrations.
`Bank.Infrastructure` e `Bank.Domain` saem (FR-005, FR-017; research R3 e R10; plano etapa 4).

**Independent Test**: suíte inteira verde, sem mudar asserções; só referências mudam.

- [ ] T021 [US2] Criar `skm/Bank.SharedKernel.Mensageria.csproj`:
  - copiar de `infra/Bank.Infrastructure.csproj` as `PackageReference` de `RabbitMQ.Client`,
    `OpenTelemetry.Api`, `Npgsql.EntityFrameworkCore.PostgreSQL`,
    `Microsoft.EntityFrameworkCore.Relational`, `Microsoft.EntityFrameworkCore.Design`
    (`PrivateAssets="all"`), `Microsoft.Extensions.DependencyInjection.Abstractions` e
    `Microsoft.Extensions.Options.ConfigurationExtensions`, sem `Identity.Core` nem `JwtBearer`
    (R13);
  - `ProjectReference` para `sk/` e `ski/`;
  - `<EmbeddedResource Include="Persistencia/Sql/**/*.sql" />`;
  - `InternalsVisibleTo` para `Bank.UnitTests`, `Bank.IntegrationTests` e `Bank.ArchitectureTests`;
  - comentário de cabeçalho com a justificativa do R3;
  - incluir em `back/Bank.slnx` (pasta `/src/SharedKernel/`) e em `back/Dockerfile`, um `COPY` ao
    lado do de `Bank.SharedKernel.Infrastructure`.
- [ ] T022 [US2] Mover o código:
  - `git mv infra/Mensageria skm/Transporte` (research R3);
  - `git mv infra/Persistencia skm/Persistencia`, com `BankDbContext`, `Configuracoes/`,
    `Migrations/` (19 + snapshot), `Sql/`, `SqlEmbutido`, `PersistenciaOptions` e
    `MigracoesNaInicializacao`;
  - namespaces `Bank.Infrastructure.Mensageria` → `Bank.SharedKernel.Mensageria.Transporte`
    e `Bank.Infrastructure.Persistencia` → `Bank.SharedKernel.Mensageria.Persistencia`, inclusive
    nos `.Designer.cs`, no snapshot e nos atributos `[DbContext(typeof(…))]`;
  - o prefixo do recurso embutido muda com o namespace raiz. Ajustar `SqlEmbutido` e
    `LeitorSqlEmbutido` se o nome do recurso for montado a partir de texto fixo.
- [ ] T023 [US2] Criar `skm/RegistroMensageria.cs` (public static), substituindo `infra/DependencyInjection.cs` (`git mv` e reescrita), com os métodos do contrato [registro-mensageria.md](contracts/registro-mensageria.md):
  - `AddMensageria(cfg)` = o antigo `AddPersistencia`;
  - `AddMensageriaApi(cfg)` = o registro de `MigracoesNaInicializacao`;
  - `AddMensageriaWorker()` = o antigo `AddMensageria`, inclusive o
    `AddSingleton(new ServicosRegistrados(services))` e o `AddHostedService<ConsumidoresDeEventos>()`
    da T019.

  Tipos públicos só `RegistroMensageria`, `MensageriaOptions`, `EstadoMensageria` e
  `TelemetriaMensageria` (com `Nome`). Todo o resto `internal`. O que já era `internal` continua.
- [ ] T024 [US2] Hosts:
  - `api/Program.cs`: `using Bank.SharedKernel.Mensageria` e
    `.AddMensageria(builder.Configuration).AddMensageriaApi(builder.Configuration)` no lugar de
    `.AddInfrastructure(...)`, na mesma posição (antes de `AddModulos`);
  - `wrk/Program.cs`: `.AddMensageria(builder.Configuration).AddMensageriaWorker().AddModulos(...)`;
  - `wrk/Saude/SaudeEndpoints.cs` e `wrk/Observability/TelemetriaWorker.cs`: `using Bank.SharedKernel.Mensageria.Transporte`;
  - `api/Bank.Api.csproj` e `wrk/Bank.Worker.csproj`: `ProjectReference` para `skm/` no lugar de
    `Bank.Infrastructure` e `Bank.Domain`;
  - comentários dos dois `RegistroModulos.cs` sem "núcleo antigo".
- [ ] T025 [US2] Remover `Bank.Domain` e `Bank.Infrastructure`:
  - tirar de `back/Bank.slnx`, `back/Dockerfile` e dos `.csproj` de teste (trocar por `skm/`);
  - `git rm -r dom/ infra/`;
  - conferir `ski/Persistencia/LeitorSqlEmbutido.cs`, que tem uma menção ao núcleo antigo em
    comentário ou nome de recurso, e atualizá-la.
- [ ] T026 [P] [US2] Testes de unidade com as referências novas:
  - `ut/Infrastructure/*.cs` (`CabecalhosMensagem`, `ConsumidorSemManipulador`, `ContratoEventos`,
    `DespachanteOutbox`, `EventoOutbox`, `MensagemRabbitMq`, `MensageriaOptions`,
    `PoliticaNovaTentativa` e `TopologiaMensageria`) passam para `ut/Mensageria/` com `git mv`, e
    os `using` vão para `Bank.SharedKernel.Mensageria.*`;
  - `ut/Infrastructure/Notificacoes/Leitor*Tests.cs` vão para a pasta de Notificações já
    existente em `ut/Modulos/Notificacoes/`.
- [ ] T027 [P] [US2] Testes de integração com as referências novas: `BankDbContext` continua com o mesmo nome nesta fase, só o namespace muda. Arquivos:
  - `AtomicidadeCadastroTests` e `AtomicidadeMovimentacaoTests`;
  - `BankApiFactory`;
  - `NotificacoesAuditoriaTests` e `ProcessamentoDiarioTests`;
  - `RestricoesCartoesTests`;
  - os `Migracao*Tests` e `*MigracaoTests`.
- [ ] T028 [P] [US2] Arquitetura:
  - `arq/LayerDependencyTests.cs`: sem `DomainAssemblyMarker` nem `Bank.Infrastructure` no
    carregador, com o assembly de `RegistroMensageria`;
  - as regras `Domain_*`, `Infrastructure_*` e `DomainEApplication_*` saem;
  - em `Worker_NaoAcessaBancoNemBrokerDiretamente`, trocar `^Bank\.Infrastructure\.Persistencia`
    por `^Bank\.SharedKernel\.Mensageria\.Persistencia`;
  - `Regras_NaoSaoVazias` sem `^Bank\.Domain$` e `^Bank\.Infrastructure$`;
  - `arq/Modulos/CarregadorArquitetura.cs`, `arq/IdentificadoresTipadosTests.cs`, `arq/SqlEmbutidoTests.cs`
    e `arq/Bank.ArchitectureTests.csproj` com o assembly e o namespace novos.

- [ ] T029 [P] [US2] Em `arq/Modulos/RegrasFronteira.cs`, classificar o bloco de mensageria já nesta fase (research R11, "Momento"):
  - `KernelMensageria` (`^Bank\.SharedKernel\.Mensageria(\.|$)`) e `KernelMensageriaRegex`;
  - `KernelPuro` passa a excluir `KernelMensageria`, como já exclui `KernelInfra` e
    `KernelWeb`;
  - MOD-05 para a origem `KernelMensageria`: destino módulo ou host. Para o kernel puro, a infra
    comum e a web comum, destino `KernelMensageria` também é MOD-05;
  - descrição de MOD-05: "Shared Kernel depende de módulo, host ou framework proibido".

  Sem isso, o regex do kernel puro casaria com o bloco, e o uso de EF Core, Npgsql e RabbitMQ
  viraria MOD-05 no `FronteirasTests`. O resto das regras (núcleo antigo, MOD-03, MOD-06, MOD-07)
  muda na Phase 7. O regex do núcleo antigo não casa mais com nada, e `ExcecoesConhecidas`
  continua vazia.
- [ ] T030 [US2] Rodar build com `-warnaserror` e a suíte inteira. Commit `refactor(mensageria): bloco técnico Bank.SharedKernel.Mensageria`.

**Checkpoint**: `Bank.Domain`, `Bank.Application` e `Bank.Infrastructure` não existem. O banco
ainda é igual ao da `main`.

---

## Phase 6: User Story 3 - Banco novo e banco existente migram sem o núcleo antigo (Priority: P1)

**Goal**: uma `Inicial` por contexto, o outbox em `mensageria`, um coordenador que converte o banco
da `main` em transação única e falha num banco desatualizado (FR-007, FR-011 a FR-015, FR-020a;
research R6 a R9; contrato [migracoes-na-inicializacao.md](contracts/migracoes-na-inicializacao.md);
[data-model.md](data-model.md)).

**Independent Test**: `MigracaoBancoTests` (banco vazio, banco existente, banco desatualizado,
estrutura igual e segunda inicialização) e a suíte inteira verdes.

### Testes primeiro

- [ ] T031 [US3] Criar `it/MigracaoBancoTests.cs` (classe com `IClassFixture<AmbienteMensageria>`, cada teste num banco próprio de `PostgresCompartilhado.CriarConnectionStringAsync()`). Auxiliares:
  - `AplicarBancoNaMainAsync(cs)`: executa `Migracao/BancoNaMain.sql`;
  - `PopularAsync(cs)`: SQL de teste nos schemas da `main`. Insere 2 usuários (PF e PJ), as
    carteiras, os lançamentos de abertura, 1 transferência com os lançamentos, 1 cartão com
    fatura, compra e autorização, 1 cobrança paga com recebível, 2 notificações, 2 eventos em
    `public.outbox_eventos` (1 com `publicado_em` e 1 pendente) e 1 linha em
    `public.eventos_processados` com o `evento_id` do publicado e
    `nome_consumidor = 'notificacoes-transferencias'`. Os valores precisam respeitar os checks,
    inclusive o dígito da conta, calculado pela função do schema `contas`;
  - `MigrarAsync(cs)`, em `it/Migracao/MigracoesDeTeste.cs`:
    - monta um `ServiceCollection` com `AddLogging()` e um `IConfiguration` em memória:
      `ConnectionStrings:Bank`, `Persistencia:AplicarMigracoesNaInicializacao=true` e as chaves
      que os `AddModulo<X>` validarem na construção;
    - registra só a persistência e as migrations:
      `AddMensageria(cfg).AddMensageriaApi(cfg)` e, para cada módulo na ordem de
      `api/Modulos/RegistroModulos.cs`, `AddModulo<X>(cfg).AddModulo<X>Api(cfg)`;
    - constrói o provider e chama `StartAsync` só do serviço hospedado `MigracoesNaInicializacao`
      (filtrar `GetServices<IHostedService>()` pelo tipo, por acesso interno);
    - não usa o `BankApiFactory`: evita JWT e RabbitMQ e deixa a exceção do coordenador sair
      direto para o teste;
  - `FotografarLinhasAsync(cs, mapa)`: para cada tabela, as linhas serializadas e ordenadas pela
    PK;
  - `EstruturaAsync(cs)`: listas normalizadas e ordenadas, consultando `pg_catalog`/`information_schema`
    nos schemas `identidade`, `contas`, `transferencias`, `cartoes`, `cobrancas`, `notificacoes`,
    `mensageria` e `public`:
    - tabelas;
    - colunas (nome, `format_type`, `attnotnull`, padrão);
    - `pg_get_indexdef`;
    - `pg_get_constraintdef` com nome;
    - sequências (com tipo, início e incremento);
    - funções (`pg_get_functiondef`);
    - triggers (`pg_get_triggerdef`);
    - linhas de cada `__EFMigrationsHistory`;
    - conteúdo de `contas.bancos` e `cartoes.bandeiras`.

  Os testes falham até a T047.
- [ ] T032 [US3] Teste `BancoVazio_CriaOsSeteSchemas`:
  - migra um banco vazio;
  - confere que os sete schemas existem e que cada `__EFMigrationsHistory` tem só a `Inicial` do
    contexto;
  - confere que `public` não tem tabela, função, sequência nem trigger: zero linhas em
    `pg_class` com `relkind in ('r','S','v','m')` e em `pg_proc` no `public`, excluindo
    extensões (SC-005).
- [ ] T033 [US3] Teste `BancoExistente_PreservaTudoEMoveOOutbox` (FR-012, SC-004):
  - `AplicarBancoNaMainAsync` e `PopularAsync`;
  - fotografar as linhas de todas as tabelas dos seis módulos, de `public.outbox_eventos` e de
    `public.eventos_processados`, e o `last_value` de `contas.seq_numero_conta_one_bank`;
  - migrar;
  - linhas dos módulos iguais;
  - outbox e processados com as mesmas linhas em `mensageria`, com `pk_outbox_eventos`,
    `ix_outbox_eventos_pendentes` e `pk_eventos_processados` em `mensageria`;
  - sequência com o mesmo valor;
  - `public` vazio, como na T032;
  - cada histórico só com a `Inicial`.
- [ ] T034 [US3] Teste `BancoExistente_EventoPendentePublicadoEDuplicadoDescartado` (US3, cenário 4):
  - depois da T033, subir o Worker (`BankWorkerFactory`) contra o banco migrado e o RabbitMQ do
    `AmbienteMensageria`;
  - esperar `publicado_em` preenchido no evento pendente;
  - republicar na exchange o evento já processado e conferir que nenhuma notificação nova
    aparece e que `eventos_processados` continua com uma linha para ele. Reaproveitar os
    auxiliares de `ConsumoIdempotenteTests`.
- [ ] T035 [US3] Teste `BancoDesatualizado_FalhaSemMigrar` (FR-014):
  - `AplicarBancoNaMainAsync`;
  - `DELETE FROM public."__EFMigrationsHistory" WHERE "MigrationId" LIKE '%_RemoverNotificacoesDoNucleo'`;
  - guardar `EstruturaAsync`;
  - migrar e esperar `InvalidOperationException` com a mensagem contendo `mensageria`,
    `Desatualizado` e `RemoverNotificacoesDoNucleo`;
  - `EstruturaAsync` igual ao guardado.

  Segundo caso, no mesmo teste ou num `[Theory]`: apagar a linha `_MoverParaSchemaNotificacoes` do
  histórico de `notificacoes`.
- [ ] T036 [US3] Teste `BancoVazioEExistente_TemAMesmaEstrutura` (FR-013, SC-004):
  - `EstruturaAsync` do banco vazio migrado igual ao do banco existente migrado (este sem
    `PopularAsync`, para os valores de sequência coincidirem);
  - em caso de diferença, a mensagem lista os itens que só existem de um lado.
- [ ] T037 [US3] Teste `SegundaInicializacao_NaoAplicaNada` (FR-015, US3 cenário 5): migrar duas vezes; na segunda, nenhuma linha nova em nenhum histórico e `GetPendingMigrationsAsync` vazio para os sete contextos.

### Implementação

- [ ] T038 [US3] Criar `ski/Persistencia/MigracoesRegistro.cs` conforme o contrato:
  - `AddMigracoesNaInicializacao<TContexto>(IReadOnlyCollection<string> historicoDaMain, ILegadoDeMigracoes<TContexto>? legado = null)`;
  - interface pública `ILegadoDeMigracoes<in TContexto>`, com
    `Task<IReadOnlyCollection<string>?> LerHistoricoAsync(TContexto, CancellationToken)` e
    `Task AssumirAsync(TContexto, CancellationToken)`;
  - registro interno `ContextoMigravel` (tipo do contexto, `historicoDaMain` e o legado
    adaptado para `DbContext`), adicionado como singleton enumerável na ordem das chamadas;
  - na primeira chamada, `TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, MigracoesNaInicializacao>())`
    e `AddOptions<OpcoesMigracoes>().BindConfiguration("Persistencia")`, com a propriedade
    `AplicarMigracoesNaInicializacao`.
- [ ] T039 [US3] Criar `ski/Persistencia/MigracoesNaInicializacao.cs` (internal sealed, `IHostedService`), com os passos do contrato:
  - com a opção desligada, retorna;
  - abre um escopo, a `NpgsqlConnection` do escopo e uma transação;
  - resolve cada contexto e o associa à transação (`Database.UseTransactionAsync`);
  - classifica cada contexto pela tabela de estados do contrato:
    - histórico próprio pelo `IHistoryRepository` (`ExistsAsync` e `GetAppliedMigrationsAsync`),
      comparado com `Database.GetMigrations()` e `historicoDaMain`;
    - sem histórico próprio e com legado, `legado.LerHistoricoAsync` (null = Vazio);
  - aceita só os casos do contrato: todos Vazio, ou nenhum Vazio nem Desatualizado. Caso
    contrário, `InvalidOperationException` com uma linha por contexto,
    `<Contexto>: <Estado> (aplicadas: …; esperadas: …)`, e a frase "o banco precisa estar na main
    imediatamente anterior à spec 024";
  - para cada Na main, em ordem:
    - `legado.AssumirAsync`, se houver;
    - `GetCreateIfNotExistsScript`;
    - um `GetDeleteScript` por id antigo do histórico próprio;
    - `GetInsertScript(new HistoryRow(id, ProductInfo.GetVersion()))` para cada migration do
      assembly (hoje, só a `Inicial`);
    - tudo por `ExecuteSqlRawAsync`;
  - commit;
  - `MigrateAsync` de cada contexto, na ordem de registro;
  - **nenhum SQL escrito à mão no coordenador** e nenhum identificador montado por string. O
    que for específico de `public` fica no legado da mensageria (T041).
- [ ] T040 [US3] Mensageria no schema `mensageria`:
  - `git mv skm/Persistencia/BankDbContext.cs skm/Persistencia/MensageriaDbContext.cs`;
  - classe `internal sealed class MensageriaDbContext` com `public const string Schema = "mensageria"`
    e `modelBuilder.HasDefaultSchema(Schema)`;
  - registro com `npgsql.MigrationsHistoryTable("__EFMigrationsHistory", MensageriaDbContext.Schema)`
    em `RegistroMensageria.AddMensageria`;
  - trocar todas as referências (`ConsumidorEventos`, `DespachanteOutbox`,
    `SaidaDeEventosOutbox`, testes);
  - nas duas consultas `skm/Persistencia/Sql/Consultas/*.sql`, qualificar `mensageria.outbox_eventos`
    e `mensageria.eventos_processados` e citar a spec 024 no cabeçalho.
- [ ] T041 [US3] Legado do núcleo antigo na mensageria (contrato, seção "Legado da mensageria"):
  - três `.sql` fixos, com cabeçalho citando a spec 024, R7, e `public` escrito literalmente:
    - `skm/Persistencia/Sql/Consultas/ExisteHistoricoDoNucleoAntigo.sql`:
      `SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS "Value"`;
    - `skm/Persistencia/Sql/Consultas/LerHistoricoDoNucleoAntigo.sql`:
      `SELECT "MigrationId" AS "Value" FROM public."__EFMigrationsHistory" ORDER BY "MigrationId"`;
    - `skm/Persistencia/Sql/Migracoes/AssumirOutboxDoNucleoAntigo.sql`, com:
      - `CREATE SCHEMA IF NOT EXISTS mensageria`;
      - os dois `ALTER TABLE public.… SET SCHEMA mensageria`;
      - `DROP FUNCTION public.impedir_alteracao_de_registro_imutavel()`;
      - `DROP TABLE public."__EFMigrationsHistory"`;
  - `skm/Persistencia/HistoricoDoNucleoAntigo.cs` (internal static `Ids`): os 19 ids copiados dos
    nomes de arquivo das migrations em `1918b2e`, de `20261117163212_CriarUsuariosECarteiras` a
    `20261130115244_RemoverNotificacoesDoNucleo`;
  - `skm/Persistencia/LegadoDoNucleoAntigo.cs` (internal sealed, `ILegadoDeMigracoes<MensageriaDbContext>`):
    - `LerHistoricoAsync`: executa o primeiro `.sql` com `SqlQueryRaw<bool>` e, se verdadeiro,
      o segundo com `SqlQueryRaw<string>`; senão, devolve null;
    - `AssumirAsync`: executa o terceiro com `ExecuteSqlRawAsync`;
  - em `RegistroMensageria.AddMensageriaApi`, trocar o registro antigo por
    `AddMigracoesNaInicializacao(HistoricoDoNucleoAntigo.Ids, new LegadoDoNucleoAntigo())`;
  - remover `skm/Persistencia/MigracoesNaInicializacao.cs` e `PersistenciaOptions.cs`.
- [ ] T042 [US3] Migrations da mensageria:
  - `git rm` de `skm/Persistencia/Migrations/*` (19 migrations, `.Designer` e snapshot);
  - `git rm -r skm/Persistencia/Sql/Procedures skm/Persistencia/Sql/Migracoes/Preencher*.sql`;
  - gerar a `Inicial` do `MensageriaDbContext` (convenção de migrations, `--output-dir Persistencia/Migrations`)
    e conferir que ela só cria o schema `mensageria`, as duas tabelas, as PKs e
    `ix_outbox_eventos_pendentes` com o filtro.
- [ ] T043 [P] [US3] Identidade: `git rm` de `mid/Infrastructure/Persistencia/Migrations/*`, gerar `Inicial` do `IdentidadeDbContext` e criar `mid/Infrastructure/Persistencia/Migrations/HistoricoDaMain.cs` (internal static) com `["20261128205743_LinhaDeBase", "20261128211622_MoverParaSchemaIdentidade"]`. Em `ModuloIdentidade.AddModuloIdentidadeApi`, trocar `AddHostedService<MigracoesIdentidadeNaInicializacao>()` e as opções por `AddMigracoesNaInicializacao<IdentidadeDbContext>(HistoricoDaMain.Ids)`, e `git rm` de `MigracoesIdentidadeNaInicializacao.cs`.
- [ ] T044 [P] [US3] Contas:
  - `git rm` de `mct/Infrastructure/Persistencia/Migrations/*`;
  - `HistoricoDaMain` com `["20261129033410_LinhaDeBase", "20261129051451_MoverParaSchemaContas"]`;
  - criar `mct/Infrastructure/Persistencia/Sql/Procedures/CriarFuncaoDigitoConta.sql`: a função
    `contas.calcular_digito_conta(text, text)` com o corpo idêntico ao que está no banco da `main`
    (copiar de `BancoNaMain.sql`), com cabeçalho;
  - `git rm` de `MoverFuncaoDigitoParaContas.sql`, `DevolverFuncaoDigitoParaPublic.sql` e
    `RemoverProtecaoLancamentosEmContas.sql`;
  - gerar `Inicial` do `ContasDbContext` e editar:
    - no início do `Up`, `EnsureSchema("contas")` e
      `migrationBuilder.Sql(SqlContas.Ler("Procedures/CriarFuncaoDigitoConta.sql"))`, antes das
      tabelas;
    - no fim do `Up`, `migrationBuilder.Sql(SqlContas.Ler("Procedures/ProtegerLancamentosEmContas.sql"))`;
    - no `Down`, depois do gerado, `DROP FUNCTION` das duas funções;
  - `AddMigracoesNaInicializacao<ContasDbContext>(HistoricoDaMain.Ids)` registrado em
    `AddModuloContasApi` **antes** de `LancamentosDeAberturaNaInicializacao`. O
    `PersistenciaContasOptions` fica só com `CriarLancamentosDeAberturaNaInicializacao`;
  - `git rm` de `MigracoesContasNaInicializacao.cs` (a classe de opções vai para o arquivo de
    `LancamentosDeAberturaNaInicializacao`, se morar no arquivo removido).
- [ ] T045 [P] [US3] Transferências:
  - `git rm` das migrations;
  - `HistoricoDaMain` `["20261129144200_LinhaDeBase", "20261129144940_MoverParaSchemaTransferencias"]`;
  - `git rm` de `RemoverProtecaoTransferencias.sql`;
  - gerar `Inicial` e acrescentar no fim do `Up` o `ProtegerTransferencias.sql`, e no `Down` o
    `DROP FUNCTION` correspondente;
  - registro pelo coordenador e `git rm` de `MigracoesTransferenciasNaInicializacao.cs`.
- [ ] T046 [P] [US3] Cartões, Cobranças e Notificações, no mesmo molde:
  - Cartões: `HistoricoDaMain` `["20261129174617_LinhaDeBase", "20261129175413_MoverParaSchemaCartoes"]`,
    `git rm` de `RemoverProtecaoRegistrosDeCartao.sql` e `ProtegerRegistrosDeCartao.sql` no fim do
    `Up`;
  - Cobranças: `["20261129185621_LinhaDeBase", "20261129190607_MoverParaSchemaCobrancas"]`;
  - Notificações: `["20261130115249_LinhaDeBase", "20261130115915_MoverParaSchemaNotificacoes"]`;
  - nos três, `git rm` do `Migracoes<X>NaInicializacao.cs` e das opções de persistência do
    módulo, se ficarem sem uso, e registro pelo coordenador.
- [ ] T047 [US3] Conferir a ordem de registro na API: `AddMensageriaApi` antes de `AddModulos`. Os módulos na ordem de `api/Modulos/RegistroModulos.cs`. Rodar `dotnet ef migrations has-pending-model-changes` nos sete contextos (zero pendências). Rodar a T031 a T037: se a comparação de estrutura mostrar diferenças, corrigir na `Inicial` ou no `.sql` do contexto até zerar. Nunca editar `BancoNaMain.sql` (nomes de índice, padrões, corpo de função, ordem de colunas ignorada pela comparação).
- [ ] T048 [P] [US3] Testes de integração com o schema novo:
  - `BankDbContext` → `MensageriaDbContext` em `BankApiFactory` (`CriarContexto`),
    `AtomicidadeCadastroTests`, `AtomicidadeMovimentacaoTests`, `NotificacoesAuditoriaTests` e
    `ProcessamentoDiarioTests`;
  - SQL de preparação e asserção com `mensageria.outbox_eventos` e `mensageria.eventos_processados`
    em `AtomicidadeMovimentacaoTests`, `BrokerIndisponivelTests`, `ConsumoIdempotenteTests`,
    `EventoPendenteOutboxTests` e qualquer outro que `git grep -n "outbox_eventos\|eventos_processados" back/tests`
    mostrar;
  - os testes que migravam o banco chamando `MigrateAsync` de um contexto passam a usar o mesmo
    auxiliar `MigrarAsync` da T031, movido para `it/Migracao/MigracoesDeTeste.cs`.
- [ ] T049 [US3] Remover os testes das migrations antigas (research R9), depois de conferir, para cada asserção de estado final, um equivalente em `MigracaoBancoTests`, `DadosBancariosRestricoesTests`, `RestricoesCartoesTests` (restante) ou `RazaoEImutabilidadeTests`. O que faltar vai para `MigracaoBancoTests` antes da remoção. Arquivos:
  - `git rm it/MigracaoIdentidadeTests.cs it/MigracaoContasTests.cs it/MigracaoTransferenciasTests.cs it/MigracaoCartoesTests.cs it/MigracaoCobrancasTests.cs it/MigracaoNotificacoesTests.cs it/MigracaoOrigemLancamentoTests.cs it/CodigoCobrancaMigracaoTests.cs it/DadosBancariosMigracaoTests.cs it/ScriptsDadosBancariosTests.cs`;
  - remover de `it/RestricoesCartoesTests.cs` o teste `DownEUp_PreservamOsDadosAnteriores` e os
    auxiliares que só ele usa.
- [ ] T050 [US3] Rodar build com `-warnaserror` e a suíte inteira. Commit `feat(migracoes): uma migration por contexto e outbox no schema mensageria`.

**Checkpoint**: banco vazio, banco existente e banco desatualizado cobertos; `public` vazio.

---

## Phase 7: User Story 4 - Regras de fronteira sem exceções (Priority: P2)

**Goal**: a verificação de arquitetura não cita mais o núcleo antigo e cobre o bloco de mensageria
(FR-018; research R11).

**Independent Test**: `dotnet test back/tests/Bank.ArchitectureTests` verde com
`ExcecoesConhecidas.Todas` vazia. `DeteccaoRegrasTests` detecta as iscas novas.

- [ ] T051 [P] [US4] Iscas novas (o teste falha primeiro):
  - em `exe/Violacoes/`, um tipo de módulo fictício (`Bank.Modulos.Gama…`, seguindo o padrão de
    `Gama.cs`) que usa um tipo de `Bank.SharedKernel.Mensageria`;
  - um tipo em namespace `Bank.SharedKernel.Mensageria.Isca` que usa um tipo de módulo;
  - `exe/Bank.ArchitectureTests.Exemplos.csproj` referencia `skm/`;
  - remover de `exe/Violacoes/ForaDosModulos.cs`, `Gama.cs` e `Iscas.cs` as iscas do núcleo antigo
    (namespaces `Bank.Domain`, `Bank.Application` e `Bank.Infrastructure`) e os casos de
    `arq/Modulos/DeteccaoRegrasTests.cs` que as esperavam;
  - em `DeteccaoRegrasTests`, casos novos esperando MOD-03 (módulo → mensageria) e MOD-05
    (mensageria → módulo).
- [ ] T052 [US4] Em `arq/Modulos/RegrasFronteira.cs` (a classificação `KernelMensageria` e a MOD-05 dela já vieram na T029):
  - sair `NucleoAntigo`, `NucleoAntigoRegex` e `NucleoDomainOuApplication`, e as menções a
    `destino.NucleoAntigo` em MOD-03 e MOD-05;
  - MOD-03: módulo → host ou `KernelMensageria`, com a descrição "Módulo depende de um host ou
    da mensageria";
  - MOD-06: só hosts. Descrição "Host usa interno de módulo";
  - MOD-07: só pelas partes do módulo;
  - XML doc com a spec 024.
- [ ] T053 [US4] Em `arq/LayerDependencyTests.cs`, ficam só as regras dos hosts:
  - `Endpoints_NaoAcessamInfraestruturaNemDbContext`, com o regex
    `^Bank\.SharedKernel\.Mensageria(\..*)?$|` + EF;
  - `Endpoints_NaoAcessamODriverDoBanco`;
  - `Camadas_NaoDependemDoWorker`, com origem `^Bank\.(Api|SharedKernel)(\..*)?$`;
  - `Worker_NaoAcessaBancoNemBrokerDiretamente`;
  - `Regras_NaoSaoVazias`, com `^Bank\.Api\.Endpoints$`, `^Bank\.Worker$` e
    `^Bank\.SharedKernel\.Mensageria$` (ou o namespace que tiver `RegistroMensageria`);
  - resumo da classe atualizado (constituição 1.4.0, Princípio II);
  - conferir `arq/Modulos/PontoDeRegistroTests.cs` e `RegistroModuloTests.cs` por menções ao
    núcleo antigo.
- [ ] T054 [US4] Rodar `dotnet test back/tests/Bank.ArchitectureTests` e a suíte. Conferir `git grep -nE "Bank\.(Domain|Application|Infrastructure)\b|BankDbContext|DomainAssemblyMarker|núcleo antigo" -- src ":!specs"`: só sobram menções históricas em comentários que citam specs antigas, e essas são reescritas para o estado atual quando descrevem o presente. Commit `test(arquitetura): fronteiras sem o núcleo antigo e com a mensageria`.

**Checkpoint**: SC-002 e SC-003 atendidos.

---

## Phase 8: User Story 5 - Caminho documentado para extrair um módulo (Priority: P3)

**Goal**: documento de extração de Notificações como serviço (FR-022; research R12).

**Independent Test**: o documento existe, cita Notificações e cobre dados, comunicação, transação e
implantação.

- [ ] T055 [US5] Criar `docs/extracao-de-modulo.md` em português, no tom de `docs/desenvolvimento.md`, com as seções:
  1. Objetivo e o que já está pronto (specs 017 a 024: módulo isolado, schema próprio,
     `Inicial` própria, contrato público, entrada de eventos por assinatura, idempotência em duas
     camadas, `traceparent` nas mensagens);
  2. Dados: banco próprio, cópia do schema `notificacoes` e `eventos_processados` próprio;
  3. Entrada de eventos: o serviço consome `notificacoes.transferencias.fila` e
     `notificacoes.cobrancas.fila` com as mesmas `AssinaturaDeEventos`; o monólito para de
     registrá-las;
  4. Dependência síncrona: a verificação de destinatários em Identidade vira chamada HTTP ou
     réplica alimentada por evento, com os prós e contras;
  5. Transação: hoje evento processado e notificações num commit; no serviço, o mesmo commit no
     banco dele. Nenhuma saga, porque Notificações não movimenta saldo;
  6. Observabilidade: os mesmos nomes de medidor e fonte;
  7. Implantação: contêiner, serviço no Compose, healthcheck e configuração;
  8. Passo a passo resumido e o que fica fora (nenhuma extração é feita).

  Commit `docs: caminho para extrair um módulo como serviço`.

---

## Phase 9: Polish & Cross-Cutting Concerns

- [ ] T056 Atualizar `docs/desenvolvimento.md` (FR-019):
  - remover as descrições do núcleo antigo;
  - seção "Mensageria": `Bank.SharedKernel.Mensageria`, o outbox e o SQL em
    `Persistencia/Sql/Consultas`, e como um módulo declara uma `AssinaturaDeEventos` com
    `AddEntradaDeEventos`;
  - seção "Migrations": uma `Inicial` por contexto, como gerar a próxima migration, o
    coordenador, a conversão da `main` e o erro de banco desatualizado;
  - seção "Deploy desta versão" (research R15): parar o Worker, subir a API (que migra) e subir
    o Worker novo; fora dessa ordem, o Worker falha nas sessões e se recupera sozinho, sem perder
    eventos;
  - "transição da #58 concluída";
  - link para `docs/extracao-de-modulo.md`.
- [ ] T057 Emenda da constituição em PR próprio (R12; Governança):
  - criar a issue "Constituição 1.4.0: fim do período de transição da #58" com `--assignee @me` e
    pôr no projeto BANK como "In progress";
  - a partir de `main` atualizada, criar a branch `docs/<issue>-constituicao-fim-transicao`;
  - editar `.specify/memory/constitution.md`:
    - versão 1.4.0 e `Last Amended` com a data;
    - "Período de transição" → "Transição concluída (#58, spec 024)";
    - estrutura com `SharedKernel/Bank.SharedKernel.Mensageria`;
    - regra de SQL puro sem o caminho do núcleo antigo e com o bloco de mensageria dono do
      outbox;
    - Princípio II sem as camadas globais `Api → Application → Domain`, só as camadas dentro de
      cada módulo e os hosts como raízes de composição;
    - racional do VIII sem "Hoje `Domain` e `Application` reúnem…";
  - editar `.specify/templates/plan-template.md`: o comentário do gate do VIII sem "ou no núcleo
    antigo";
  - commit `docs(constituicao): 1.4.0, fim do período de transição`;
  - PR com `Closes #<issue>` e `--assignee @me`.

  Esta spec só é mesclada depois dele. Pedir confirmação ao usuário antes de criar a issue e o PR.
- [ ] T058 Validação manual pelo [quickstart.md](quickstart.md):
  - passos 2 e 3;
  - passo 4: banco da `main` no Compose, depois esta branch sobre o mesmo volume, na sequência
    de deploy. Depois, repetir com o Worker novo subindo antes da API e conferir que ele se
    recupera e publica os pendentes (R15);
  - passo 6: filas, bindings e `/health/pronto`;
  - passo 7: `npx playwright test` em `fe/`.

  Registrar qualquer divergência na spec ou no plano.
- [ ] T059 Fechamento:
  - comentar na #67 o fechamento da migração, com a sequência de deploy (research R14 e R15;
    FR-016, SC-008);
  - marcar na #67 e na #58 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs: guia de desenvolvimento e fechamento da spec 024`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: primeiro, porque o script é gerado do código da `main` intacto.
- **US1 (Phase 3)**: depende só da Phase 1.
- **US2 parte 1 (Phase 4)**: independente da US1; feita depois para seguir o plano.
- **US2 parte 2 (Phase 5)**: depende das Phases 3 e 4 (`Bank.Application` já fora; consumidores já
  genéricos).
- **US3 (Phase 6)**: depende da Phase 5 (contexto no bloco de mensageria) e da Phase 1 (script).
- **US4 (Phase 7)**: depende da Phase 6 (nenhuma menção restante ao núcleo).
- **US5 (Phase 8)**: depende da Phase 4 (assinaturas existem para serem citadas); pode ser feita em
  paralelo às Phases 6 e 7.
- **Polish (Phase 9)**: T057 pode começar a qualquer momento depois do plano; T056, T058 e T059
  dependem de tudo.

### Within Each User Story

- Testes novos antes da implementação: T012 a T014 antes das T015 a T019; T031 a T037 antes das
  T038 a T047; T051 antes da T052.
- Shared Kernel → módulo → mensageria → hosts → testes existentes.
- Na Phase 6, as `Inicial` (T042 a T046) só depois do coordenador (T038, T039) e do contexto
  renomeado (T040).

### Parallel Opportunities

- T009 e T010.
- T012, T013 e T014.
- T026, T027, T028 e T029 (a T029 só toca `RegrasFronteira.cs`).
- T043, T044, T045 e T046 (um módulo cada).
- T048 com T047 (arquivos diferentes; rodar a suíte só depois das duas).
- T055 em paralelo às Phases 6 e 7; T057 em paralelo a tudo.

## Parallel Example: User Story 3 (uma `Inicial` por módulo)

```text
T043 Identidade: Inicial + HistoricoDaMain + registro no coordenador
T044 Contas: Inicial + CriarFuncaoDigitoConta.sql + HistoricoDaMain
T045 Transferências: Inicial + ProtegerTransferencias + HistoricoDaMain
T046 Cartões, Cobranças, Notificações
```

## Parallel Example: User Story 2 (testes)

```text
T012 AssinaturaDeEventosTests
T013 TopologiaMensageriaTests (nomes derivados)
T014 ConsumidorSemManipuladorTests (verificações da partida)
```

## Implementation Strategy

### MVP First

O MVP é a **Phase 3 (US1)**: o cadastro no módulo Identidade e `Bank.Application` removido, num
commit verde e entregável sozinho.

### Incremental Delivery

1. Phase 1: script congelado.
2. Phase 3: cadastro em Identidade (verde).
3. Phase 4: assinaturas (verde).
4. Phase 5: bloco de mensageria; `Bank.Domain` e `Bank.Infrastructure` fora (verde).
5. Phase 6: migrations sem o núcleo (verde); é a etapa de maior risco, protegida pela T031 a T037.
6. Phase 7: fronteiras.
7. Phase 8 e Phase 9: documentação, emenda, validação manual e #67.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #67 e da #58 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda (FR-020), exceto a remoção dos testes de migrations
  antigas (T049).
- `BancoNaMain.sql` nunca é editado depois da T002: uma diferença de estrutura se corrige no código.
- Fora de escopo: extrair um módulo, separar o outbox por módulo e mudar formatos de eventos.
