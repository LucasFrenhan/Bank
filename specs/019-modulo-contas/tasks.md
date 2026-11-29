---

description: "Lista de tarefas da feature 019-modulo-contas"
---

# Tasks: Módulo Contas

**Input**: Design documents from `specs/019-modulo-contas/`

**Prerequisites**: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md),
[data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: obrigatórios (constituição, Princípio VII).

- Comportamento novo (fases da origem, movimentação pelo contrato, migração de schema): o teste é
  escrito antes e falha primeiro.
- Código movido: a prova é a suíte existente, com as mudanças permitidas pelo FR-025 (research R15).

**Organization**: as fases seguem a ordem de execução do plano, não a prioridade.

- **US4 (origem em fases) roda primeiro**, ainda no núcleo antigo (research R1), com um commit por
  fase.
- **A fundação** cria os projetos e move os tipos de valor para o contrato.
- **US2** move Contas para o módulo. **US1** troca as movimentações pelo contrato. **US3** troca os
  demais consumidores e fecha a verificação de fronteira.
- **US2, US1 e US3 formam um único bloco de compilação**: a primeira verificação completa depois da
  fundação é a T067, no fim da US3.
- **US5** leva os dados para o schema `contas`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec atendida

## Path Conventions

| Prefixo | Caminho |
| --- | --- |
| `back/` | `src/backend/` |
| `sk/` | `back/src/SharedKernel/Bank.SharedKernel/` |
| `mc/` | `back/src/Modulos/Contas/Bank.Modulos.Contas/` |
| `mcc/` | `back/src/Modulos/Contas/Bank.Modulos.Contas.Contratos/` |
| `mic/` | `back/src/Modulos/Identidade/Bank.Modulos.Identidade.Contratos/` |
| `dom/` | `back/src/Bank.Domain/` |
| `app/` | `back/src/Bank.Application/` |
| `infra/` | `back/src/Bank.Infrastructure/` |
| `mig/` | `infra/Persistencia/Migrations/` |
| `api/` | `back/src/Bank.Api/` |
| `wrk/` | `back/src/Bank.Worker/` |
| `ut/` | `back/tests/Bank.UnitTests/` |
| `it/` | `back/tests/Bank.IntegrationTests/` |
| `arq/` | `back/tests/Bank.ArchitectureTests/` |
| `fe/` | `src/frontend/` |

**Convenção para mover código**:

- usar `git mv`;
- trocar o namespace para `Bank.Modulos.Contas.<Camada>.<Pasta>`;
- trocar `public` por `internal`;
- manter nomes, membros, comentários e mensagens.

**Convenção para migrations**:

- gerar com `dotnet ef migrations add <Nome> --project <projeto> --startup-project back/src/Bank.Api --context <Contexto>`;
- trocar a classe gerada para `internal`;
- SQL de dados em arquivo `.sql` embutido (`Sql/Migracoes/`), lido pelo leitor de SQL do assembly
  (constituição, Restrições Técnicas).

---

## Phase 1: Setup

**Purpose**: linha de base para provar "sem mudança".

- [X] T001 Registrar a linha de base na `main` (worktree `../bank-main`, quickstart):
  - contagem de testes por projeto com `dotnet test --solution src/backend/Bank.slnx -c Release`;
  - OpenAPI normalizado com `jq -S '.tags |= sort_by(.name)'`, salvo no scratchpad como
    `openapi-main.json`;
  - trecho normalizado de `/api/v1/carteiras/minha` e de `/api/v1/transferencias/extrato`, com os
    schemas referenciados, salvo como `it/Contratos/openapi-contas.main.json` (base da T068);
  - anotar tudo no rascunho do PR (SC-001, SC-002).

---

## Phase 2: User Story 4 - Origem do lançamento sem chave estrangeira, em fases (Priority: P1) — executada primeiro

**Goal**: cada lançamento registra a origem (tipo de origem + identificador). As 3 colunas e as 3
FKs para transferências, faturas e recebíveis saem em quatro fases. A suíte fica verde e há um
commit por fase (research R1, R2, R3).

**Independent Test**: `MigracaoOrigemLancamentoTests` aplica as migrations passo a passo sobre um
banco com lançamentos dos cinco tipos e confere a origem, as linhas, os saldos, o extrato e o
trigger em cada fase.

### Testes de apoio da US4

- [X] T002 [US4] Criar `it/MigracaoOrigemLancamentoTests.cs`, no padrão de `it/MigracaoIdentidadeTests.cs`:
  - banco próprio por teste (`PostgresCompartilhado.CriarConnectionStringAsync`);
  - migrar o núcleo antigo até `20261128205710_RemoverDependenciasDeIdentidade` (`IMigrator.MigrateAsync(alvo)`);
  - popular por SQL de teste: usuário, 2 carteiras, transferência, cartão, fatura paga, cobrança e
    2 recebíveis (um liquidado e um antecipado);
  - incluir um lançamento de cada tipo: `Abertura`, `Transferencia` (saída e entrada),
    `PagamentoFatura`, `LiquidacaoRecebivel` e `AntecipacaoRecebivel`;
  - auxiliares:
    - `FotografarAsync`: lançamentos ordenados por id, saldo por carteira (entradas menos saídas) e
      extrato de cada carteira (ordem `criado_em desc, id desc`);
    - `AssertTriggerAtivoAsync`: `pg_trigger.tgenabled = 'O'` para `tg_lancamentos_imutavel`;
    - `AssertOrigemAsync`: aplica a tabela "Preenchimento da origem" do data-model.
- [X] T003 [US4] Criar `it/OrigemLancamentoGravacaoTests.cs`:
  - faz pela API uma transferência, um pagamento de fatura, uma antecipação e uma liquidação (com
    os auxiliares de `ApiTransferencias` e `ApiCartoes`);
  - lê as colunas de origem dos lançamentos gravados;
  - a expectativa de cada fase é ajustada nas T010, T015 e T020.

### Fase 1 — expandir

- [X] T004 [US4] Em `MigracaoOrigemLancamentoTests`, escrever `Fase1_PreencheAOrigemSemPerderNada`
  (falha primeiro):
  - depois de `AdicionarOrigemAosLancamentos`, `AssertOrigemAsync` passa;
  - a fotografia é igual à de antes e o trigger está ativo;
  - o `Down` volta ao estado anterior, sem as colunas.
- [X] T005 [P] [US4] Criar o enum `TipoOrigem { Transferencia = 1, Fatura = 2, Recebivel = 3 }` em
  `dom/Transferencias/TipoOrigem.cs`. Em `dom/Transferencias/Lancamento.cs`, acrescentar `TipoOrigem?
  TipoOrigem` e `Guid? OrigemId`, sem preenchê-los nas fábricas.
- [X] T006 [US4] Em `infra/Persistencia/Configuracoes/LancamentoConfiguracao.cs`:
  - mapear `tipo_origem` (`HasConversion<string>().HasMaxLength(20)`, nulo) e `origem_id` (nulo);
  - criar o índice `ux_lancamentos_origem` sobre (`tipo_origem`, `origem_id`, `direcao`), com
    `IsUnique()` e `HasFilter("origem_id IS NOT NULL")`;
  - manter todas as restrições atuais.
- [X] T007 [US4] Gerar `mig/AdicionarOrigemAosLancamentos` e editar o `Up` nesta ordem:
  1. `AddColumn` das duas colunas;
  2. `migrationBuilder.Sql(SqlEmbutido.Ler("Migracoes/PreencherOrigemDosLancamentos.sql"))`, lendo
     `infra/Persistencia/Sql/Migracoes/PreencherOrigemDosLancamentos.sql` (novo, com o cabeçalho de
     origem). O próprio arquivo:
     - executa `ALTER TABLE lancamentos DISABLE TRIGGER tg_lancamentos_imutavel`;
     - copia `transferencia_id`, `fatura_id` ou `recebivel_id` para `origem_id`, com o
       `tipo_origem` da tabela do data-model;
     - termina com `ENABLE TRIGGER`;
  3. o índice.

  Nenhum SQL como string no C# (constituição, Restrições Técnicas). O `Down` remove o índice e as
  colunas. A T004 passa.
- [X] T008 [US4] Rodar `dotnet build back/Bank.slnx -warnaserror` e `dotnet test` (tudo verde) e
  fazer o commit `feat(contas): fase 1 da origem do lançamento (expandir)`.

### Fase 2 — gravar nos dois formatos

- [X] T009 [US4] Em `dom/Transferencias/Lancamento.cs`:
  - `DeTransferencia` preenche `TipoOrigem.Transferencia`/`transferenciaId`;
  - `DePagamentoFatura` preenche `Fatura`/`fatura.Id`;
  - `DeRecebivel` preenche `Recebivel`/`recebivel.Id`;
  - as colunas antigas continuam preenchidas e `Abertura` fica sem origem;
  - testes em `ut/Domain/LancamentoOrigemTests.cs` (novo).
- [X] T010 [US4] Em `it/OrigemLancamentoGravacaoTests.cs`: os lançamentos gravados têm origem **e**
  coluna antiga preenchidas, com o mesmo identificador.
- [X] T011 [US4] Em `infra/Persistencia/ExtratoConsultas.cs`, ler as transferências da página por
  `OrigemId` quando `TipoOrigem == Transferencia`, não mais por `TransferenciaId`. `ItemExtrato`
  continua com `TransferenciaId` (vindo da origem). `it/ExtratoTests.cs` passa sem mudança.
- [X] T012 [US4] Rodar a suíte verde e fazer o commit `feat(contas): fase 2 da origem do lançamento
  (gravar nos dois formatos)`.

### Fase 3 — parar de gravar nas colunas antigas

- [X] T013 [US4] Em `MigracaoOrigemLancamentoTests`, escrever `Fase3_DeixaDeExigirAsColunasAntigas`
  (falha primeiro):
  - um lançamento de transferência só com origem é aceito;
  - o `Down` preenche as colunas antigas a partir da origem (trigger desligado só dentro dele) e
    recria `ck_lancamentos_origem_coerente`.
- [X] T014 [US4] Em `LancamentoConfiguracao`, remover `ck_lancamentos_origem_coerente` e criar `ck_lancamentos_origem` e `ck_lancamentos_tipo_origem` (o texto da T019; antecipados da fase 4, ajuste da implementação no R2). Em
  `Lancamento`, as três fábricas deixam de preencher `TransferenciaId`, `FaturaId` e `RecebivelId`.
  As propriedades continuam mapeadas e marcadas com um comentário de "não gravadas desde a fase 3".
- [X] T015 [US4] Em `it/OrigemLancamentoGravacaoTests.cs`: as colunas antigas ficam nulas e a origem
  preenchida.
- [X] T016 [US4] Gerar `mig/DeixarDeExigirColunasAntigasDeOrigem` (troca a restrição antiga pelas duas novas).
  - O `Down` lê `infra/Persistencia/Sql/Migracoes/PreencherColunasAntigasDeOrigem.sql` (novo, o
    inverso do T007, com o `DISABLE`/`ENABLE TRIGGER` dentro do próprio arquivo) e recria a
    restrição com o texto atual.
  - Rodar a suíte verde e fazer o commit `feat(contas): fase 3 da origem do lançamento (parar de
    gravar nas colunas antigas)`.

### Fase 4 — contrair

- [X] T017 [US4] Em `MigracaoOrigemLancamentoTests`, escrever `Fase4_RemoveColunasEChaves_EValidaAOrigem`
  (falha primeiro):
  - sem `transferencia_id`, `fatura_id` e `recebivel_id`;
  - sem `fk_lancamentos_transferencias`, `fk_lancamentos_faturas` e `fk_lancamentos_recebiveis`;
  - com `ck_lancamentos_origem`, `ck_lancamentos_tipo_origem` e `ux_lancamentos_origem`;
  - recusas:
    - um `INSERT` de `Transferencia` sem origem viola `ck_lancamentos_origem`;
    - um `INSERT` de `PagamentoFatura` com `tipo_origem = 'Recebivel'` viola `ck_lancamentos_origem`;
    - uma segunda saída para a mesma fatura viola `ux_lancamentos_origem`;
  - fotografia igual em todas as fases, trigger ativo;
  - o `Down` recria colunas, FKs e índices antigos já preenchidos.
- [X] T018 [US4] Em `Lancamento`, remover `TransferenciaId`, `FaturaId` e `RecebivelId`. Ajustar as
  leituras restantes; `ItemExtrato.TransferenciaId` vem da origem.
- [X] T019 [US4] Em `LancamentoConfiguracao`:
  - remover as 3 propriedades, os índices `ix_lancamentos_transferencia_id`, `ux_lancamentos_fatura_id`
    e `ux_lancamentos_recebivel_id` e os 3 `HasOne` (transferência, fatura e recebível);
  - (já criadas na T014, ajuste do R2) `ck_lancamentos_tipo_origem`: `tipo_origem IS NULL OR tipo_origem IN ('Transferencia',
    'Fatura', 'Recebivel')`;
  - (já criada na T014) `ck_lancamentos_origem`:
    ```sql
    (tipo = 'Abertura') = (origem_id IS NULL)
    AND (tipo_origem IS NULL) = (origem_id IS NULL)
    AND (tipo = 'Transferencia') = (tipo_origem IS NOT DISTINCT FROM 'Transferencia')
    AND (tipo = 'PagamentoFatura') = (tipo_origem IS NOT DISTINCT FROM 'Fatura')
    AND (tipo IN ('LiquidacaoRecebivel', 'AntecipacaoRecebivel')) = (tipo_origem IS NOT DISTINCT FROM 'Recebivel')
    ```
    (research R3).
- [X] T020 [US4] Em `infra/Persistencia/Sql/Consultas/InserirLancamentoDeAbertura.sql`, tirar
  `transferencia_id` da lista de colunas. Em `it/OrigemLancamentoGravacaoTests.cs`, conferir só a
  origem.
- [X] T021 [US4] Gerar `mig/RemoverColunasAntigasDeOrigem`.
  - O `Up` remove FKs, índices e colunas e cria os dois checks.
  - O `Down` recria as colunas, lê `PreencherColunasAntigasDeOrigem.sql` (que desliga e religa o
    trigger internamente), recria índices e FKs e remove os checks novos. A T017 passa.
- [X] T022 [US4] Conferir com `rg "TransferenciaId|FaturaId|RecebivelId" back/src/Bank.Domain/Transferencias/Lancamento.cs back/src/Bank.Infrastructure/Persistencia/Configuracoes/LancamentoConfiguracao.cs`
  (zero). Rodar `has-pending-model-changes` do `BankDbContext` (limpo), a suíte verde e fazer o
  commit `feat(contas): fase 4 da origem do lançamento (contrair)`.

**Checkpoint**: nenhuma FK de `lancamentos` para outras tabelas além de `carteiras`. Ainda tudo no
núcleo antigo.

---

## Phase 3: Foundational (Blocking Prerequisites)

**Purpose**: projetos do módulo e tipos do contrato, dos quais todo o resto depende.

- [X] T023 [P] Criar `mcc/Bank.Modulos.Contas.Contratos.csproj`, só com `ProjectReference` para
  `sk/Bank.SharedKernel.csproj` e `mic/Bank.Modulos.Identidade.Contratos.csproj`, sem
  `PackageReference` (regra MOD-04 de `.Contratos`).
- [X] T024 [P] Criar `mc/Bank.Modulos.Contas.csproj`, copiado de
  `back/src/Modulos/Identidade/Bank.Modulos.Identidade/Bank.Modulos.Identidade.csproj`:
  - sem o pacote `JwtBearer`;
  - referências para `mcc/`, `mic/`, `sk/`, `Bank.SharedKernel.Infrastructure` e
    `Bank.SharedKernel.Web`;
  - `EmbeddedResource Infrastructure/Persistencia/Sql/**/*.sql`;
  - os mesmos `InternalsVisibleTo`.
- [X] T025 Incluir os 2 projetos em `back/Bank.slnx` (pasta `/src/Modulos/Contas/`) e em
  `back/Dockerfile` (COPY dos `.csproj` antes do `restore`). Acrescentar as referências:
  - `mcc` em `dom/`, `app/`, `infra/` e `api/`;
  - `mc` em `api/`, `wrk/` e nos três projetos de teste.
- [X] T026 Mover para o contrato, com namespace `Bank.Modulos.Contas.Contratos`:
  - `dom/Carteiras/CarteiraId.cs` → `mcc/CarteiraId.cs`;
  - `dom/Transferencias/LancamentoId.cs` → `mcc/LancamentoId.cs`;
  - `TipoLancamento` e `DirecaoLancamento` (de `Lancamento.cs`) → `mcc/TipoLancamento.cs`;
  - `dom/Transferencias/TipoOrigem.cs` e `dom/Transferencias/OrigemId.cs` → `mcc/`;
  - `dom/Bancos/TipoContaBancaria.cs` → `mcc/TipoContaBancaria.cs`;
  - ajustar os `using` em produção e nos testes.
- [X] T027 [P] Criar `mcc/OrigemLancamento.cs` (`OrigemLancamento(TipoOrigem Tipo, OrigemId Id)`) e
  `mcc/RestricoesContas.cs` (`OrigemDuplicada = "ux_lancamentos_origem"`).
- [X] T028 Criar `mcc/ErrosContas.cs`:
  - `SaldoInsuficiente`: `"saldo-insuficiente"`, "O saldo disponível não cobre o valor da
    transferência.", `RegraDeNegocio`;
  - `CarteiraNaoEncontrada`: `"carteira-nao-encontrada"`, "Carteira não encontrada para o usuário
    autenticado.", `NaoEncontrado`;
  - `Titulos` com "Saldo insuficiente" e "Carteira não encontrada".

  Depois:
  - remover `ErrosTransferencia.SaldoInsuficiente` e `dom/Carteiras/ErrosCarteira.cs`;
  - `Carteira.Debitar` passa a usar `ErrosContas.SaldoInsuficiente`;
  - `dom/Cartoes/ErrosFatura.cs` passa a usar `ErrosContas.SaldoInsuficiente.Codigo`;
  - `ObterMinhaCarteira` passa a usar `ErrosContas.CarteiraNaoEncontrada`;
  - em `api/ErrorHandling/ResultadoHttpExtensions.cs`, tirar os dois códigos de `TitulosNucleo` e
    combinar `.Combinar(ErrosContas.Titulos)`;
  - ajustar as referências em `ut/Application/ObterMinhaCarteiraTests.cs`.
- [X] T029 [P] Criar as interfaces e os DTOs do contrato, exatamente como em
  [contracts/contrato-publico-contas.md](contracts/contrato-publico-contas.md):
  - `mcc/IConsultasContas.cs`: `DadosContaBancaria`, `CarteiraDoUsuario`, `ItemRazao`, `PaginaRazao`;
  - `mcc/IMovimentacaoContas.cs`: `Movimentacao`, com `TamanhoMaximoDescricao = 200`, e
    `CarteiraBloqueada`;
  - `mcc/IAberturaContas.cs`: `NovaConta`, `ContaAberta`.
- [X] T030 Criar `mc/ModuloContas.cs`, com os quatro métodos vazios (`AddModuloContas`,
  `AddModuloContasApi`, `AddModuloContasWorker`, `MapModuloContas`). Registrar nos hosts:
  - `api/Modulos/RegistroModulos.cs`: `AddModuloContas(configuracao).AddModuloContasApi(configuracao)`
    depois de Identidade e `rotas.MapModuloContas()`;
  - `wrk/Modulos/RegistroModulos.cs`: `AddModuloContas(configuracao).AddModuloContasWorker(configuracao)`.
- [X] T031 [P] Em `arq/`, incluir os assemblies de Contas em `IdentificadoresTipadosTests`,
  `SqlEmbutidoTests` e `PontoDeRegistroTests` (único público fora do contrato: `ModuloContas`).
- [X] T032 Rodar build e suíte verdes e fazer o commit `feat(contas): projetos e contrato público do
  módulo Contas`.

**Checkpoint**: o contrato existe e os tipos de valor já moraram nele. Nenhum comportamento mudou.

---

## Phase 4: User Story 2 - Contas como módulo, sem mudança de comportamento (Priority: P1)

**Goal**: carteiras, lançamentos, bancos, contas externas, razão, abertura de conta e
`/carteiras/minha` dentro do módulo, ainda no schema `public` (research R4, R7 a R12).

**Independent Test**: a suíte existente verde, sem mudar asserções (a verificação acontece na
T067), e o OpenAPI igual ao da `main` (T068).

### Testes da US2 (escritos antes)

- [X] T033 [P] [US2] Criar `ut/Domain/Contas/CarteiraTests.cs`:
  - débito com saldo suficiente;
  - débito recusado com `saldo-insuficiente` sem alterar saldo nem `AtualizadoEm`;
  - crédito;
  - escala 2;
  - essas asserções saem de `ut/Domain/TransferenciaTests.cs` (unidade dividida, FR-025).
- [X] T034 [P] [US2] Criar `it/MovimentacaoContasTests.cs`, usando `IUnidadeDeTrabalho`,
  `IMovimentacaoContas` e `IAberturaContas` de um escopo do `BankApiFactory`:
  - débito e crédito confirmados juntos;
  - saldo insuficiente sem efeito;
  - falha depois do débito (exceção antes de `ConfirmarAsync`, depois `DesfazerAsync`) sem deixar
    nada (SC-005);
  - mesma origem e direção duas vezes → `Confirmacao.Duplicidade(RestricoesContas.OrigemDuplicada)`,
    sem lançamento novo e sem mudança de saldo;
  - sem unidade iniciada → `InvalidOperationException`;
  - `Abertura` em `Movimentacao` → `ArgumentException`;
  - `BloquearAsync` com uma carteira inexistente devolve só as existentes, em ordem de identificador.

### Domínio e aplicação no módulo

- [X] T035 [US2] Mover `dom/Carteiras/Carteira.cs` → `mc/Domain/Carteiras/Carteira.cs` e
  `dom/Transferencias/Lancamento.cs` → `mc/Domain/Carteiras/Lancamento.cs`. Em `Lancamento`:
  - manter `Abertura` e `DescricaoAbertura`;
  - criar `DeMovimentacao(Movimentacao movimentacao, DirecaoLancamento direcao)`, que deriva o
    `TipoOrigem` do tipo (`Transferencia`→`Transferencia`, `PagamentoFatura`→`Fatura`,
    `LiquidacaoRecebivel`/`AntecipacaoRecebivel`→`Recebivel`) e lança `ArgumentException` para
    `Abertura`;
  - remover `DeTransferencia`, `DePagamentoFatura` e `DeRecebivel`. As descrições vão para a T053 e
    a T054.
- [X] T036 [P] [US2] Mover `dom/Bancos/` (`Banco`, `ContaBancaria`, `ContaExterna`, `ContaExternaId`)
  → `mc/Domain/Bancos/`. Mover `ut/Domain/LancamentoAberturaTests.cs` e
  `ut/Domain/ContaBancariaTests.cs` para `ut/Domain/Contas/` (só as referências mudam).
- [X] T037 [US2] Em `mc/Application/Abstracoes/`:
  - `ICarteiraRepositorio` interno, com `BloquearAsync(IReadOnlyCollection<CarteiraId>)`,
    `Adicionar(Lancamento)` e `AdicionarNova(Carteira, Lancamento?)`;
  - mover `app/Abstracoes/IGeradorNumeroConta.cs` para cá.
- [X] T038 [US2] Criar `mc/Application/Movimentacao/MovimentacaoContas.cs` (`IMovimentacaoContas`):
  - valida `Movimentacao` (valor > 0 com até 2 casas, tipo diferente de `Abertura`, descrição ≤ 200);
  - exige transação em andamento no `ContasDbContext` (`Database.CurrentTransaction`), senão
    `InvalidOperationException`;
  - `BloquearAsync` delega ao repositório e mapeia para `CarteiraBloqueada`;
  - `DebitarAsync` bloqueia se a carteira ainda não estiver rastreada, chama `Carteira.Debitar` e,
    se der certo, adiciona `Lancamento.DeMovimentacao(…, Saida)`;
  - `CreditarAsync` faz o mesmo com `Entrada` (research R4).
- [X] T039 [US2] Criar `mc/Application/Abertura/AberturaContas.cs` (`IAberturaContas`), com a lógica
  que hoje está em `app/Usuarios/RegistrarUsuario.cs`:
  - próximo número;
  - `ContaBancaria.Nova(Banco.OneBank, AgenciaPadrao, numero, ContaCorrente)`;
  - saldo por perfil;
  - `Carteira.Criar` e `Lancamento.Abertura` (se saldo > 0);
  - `AdicionarNova`.

  Mover `app/Usuarios/SaldoInicialOptions.cs` (com o validador e a seção `Carteiras:SaldoInicial`)
  para `mc/Application/Abertura/`.
- [X] T040 [US2] Mover `app/Carteiras/ObterMinhaCarteira.cs` → `mc/Application/Carteiras/`. Ele
  compõe `IConsultasContas.ObterCarteiraDoUsuarioAsync` com `IConsultasIdentidade.ObterTitularAsync`
  (nome e tipo de conta) num `MinhaCarteira` interno, com os campos do antigo `DadosCarteira`.
  Ajustar `ut/Application/ObterMinhaCarteiraTests.cs` (dublês das duas interfaces).

### Infraestrutura e endpoints no módulo

- [X] T041 [US2] Criar `mc/Infrastructure/Persistencia/ContasDbContext.cs`:
  - `DbSet` de carteiras, lançamentos, bancos e contas externas;
  - a sequência `seq_numero_conta_one_bank` (mesma configuração de `infra/Persistencia/BankDbContext.cs`);
  - a convenção de identificadores tipados igual à de `IdentidadeDbContext`;
  - `const string Schema = "contas"`, sem `HasDefaultSchema` (US5).
- [X] T042 [US2] Mover para `mc/Infrastructure/Persistencia/Configuracoes/`:
  - `CarteiraConfiguracao`, `LancamentoConfiguracao`, `BancoConfiguracao` (com a semente),
    `ContaExternaConfiguracao` e `ConversoresBancarios`;
  - nada de mapeamento muda.
- [X] T043 [US2] Em `mc/Infrastructure/Persistencia/`:
  - mover `CarteiraRepositorio.cs` e `GeradorNumeroConta.cs`, que passam a usar `ContasDbContext`;
  - criar `SqlContas.cs` sobre `LeitorSqlEmbutido`, como `SqlIdentidade`;
  - mover para `Sql/Consultas/`: `BloquearCarteirasParaTransferencia.sql` (renomeado
    `BloquearCarteiras.sql`), `ObterProximoNumeroConta.sql`, `CarteirasSemAbertura.sql` e
    `InserirLancamentoDeAbertura.sql`.
- [X] T044 [US2] Criar `mc/Infrastructure/Persistencia/ConsultasContas.cs` (`IConsultasContas`):
  - `ObterCarteiraDoUsuarioAsync`: carteira + banco do mesmo contexto, como o join atual de
    `infra/Persistencia/CarteiraConsultas.cs`, sem Identidade;
  - `ObterUsuariosDasCarteirasAsync`: uma leitura pela chave primária;
  - `ObterRazaoAsync`: a consulta paginada de hoje de `infra/Persistencia/ExtratoConsultas.cs`
    (índice `ix_lancamentos_extrato`, total com o filtro de direção), devolvendo `OrigemLancamento`.
- [X] T045 [US2] Mover `infra/Persistencia/LancamentosDeAberturaNaInicializacao.cs` para o módulo,
  sobre `ContasDbContext`. Criar `PersistenciaContasOptions` (seção `Persistencia`:
  `AplicarMigracoesNaInicializacao` e `CriarLancamentosDeAberturaNaInicializacao`) e
  `MigracoesContasNaInicializacao.cs`, no padrão de `MigracoesIdentidadeNaInicializacao`.
- [X] T046 [US2] Mover `infra/Persistencia/CarteiraDoTitular.cs` →
  `mc/Infrastructure/Identidade/CarteiraDoTitular.cs`, sobre `ContasDbContext` (research R9).
- [X] T047 [US2] Mover `api/Endpoints/CarteirasEndpoints.cs` → `mc/Endpoints/CarteirasEndpoints.cs`
  (interno, `MapCarteiras`):
  - mesma rota, tag, `WithName`, `WithSummary`, `Produces` e records de resposta
    (`MinhaCarteiraResposta`, `ContaBancariaResposta`, `BancoResposta`);
  - erro por `ResultadoHttp.ParaProblema(resultado, ErrosContas.Titulos)`;
  - remover `MapCarteirasEndpoints` de `api/Program.cs`.
- [X] T048 [US2] Preencher `mc/ModuloContas.cs` conforme a research R12:
  - **comum**: `AddBancoCompartilhado`,
    `AddContextoDeDados<ContasDbContext>(npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory",
    ContasDbContext.Schema))`, `IConsultasContas`, `IMovimentacaoContas`, `IAberturaContas`,
    repositório, gerador e `SaldoInicialOptions` com `ValidateOnStart`. O validador é registrado por
    fábrica: `servicos.AddSingleton<IValidateOptions<SaldoInicialOptions>>(sp => new
    ValidadorSaldoInicialOptions(sp.GetRequiredService<IHostEnvironment>().IsProduction()))`. É a
    mesma regra de hoje, sem o parâmetro `ambienteDeProducao`, que sai de `AddApplication` se não
    sobrar outro uso;
  - **API**: `ObterMinhaCarteira`, `ICarteiraDoTitular`, `MigracoesContasNaInicializacao` e depois
    `LancamentosDeAberturaNaInicializacao`;
  - **Map**: `MapCarteiras`.

  Remover os registros correspondentes de `infra/DependencyInjection.cs` e de
  `app/DependencyInjection.cs`.

### Migrations da extração (o modelo e as migrations andam juntos)

- [X] T049 [US2] Ajustar o `BankDbContext`:
  - tirar de `infra/Persistencia/BankDbContext.cs` os `DbSet` de Contas e a sequência;
  - tirar `HasOne<Carteira>()` de `TransferenciaConfiguracao` (origem e destino),
    `CobrancaConfiguracao` e `RecebivelConfiguracao`, mantendo os índices.
  - Gerar `mig/RemoverDependenciasDeContas` e **editar** para manter só os 4 `DropForeignKey`
    (`fk_transferencias_carteira_origem`, `fk_transferencias_carteira_destino`,
    `fk_cobrancas_carteiras`, `fk_recebiveis_carteiras`). Saem os `DropTable`, `DropSequence` e
    `DeleteData` gerados.
  - O `Down` recria as 4 FKs (research R13).
- [X] T050 [US2] Gerar `LinhaDeBase` do `ContasDbContext` em `mc/Infrastructure/Persistencia/Migrations/`
  e esvaziar `Up` e `Down`, que só registram o modelo atual. Classes `internal`.
- [X] T051 [P] [US2] Em `it/BankApiFactory.cs`, criar `CriarContextoContas()`, como
  `CriarContextoIdentidade()`.

---

## Phase 5: User Story 1 - Movimentação de saldo pelo contrato de Contas (Priority: P1)

**Goal**: transferência, pagamento de fatura, antecipação e liquidação movimentam só pelo contrato,
na unidade compartilhada, com a mesma ordem de bloqueio (research R4, R5, R6).

**Independent Test**: os testes de integração de transferência, concorrência, fatura, antecipação e
processamento diário passam sem mudar asserções, e a `MovimentacaoContasTests` (T034) passa. A
verificação acontece na T067.

- [X] T052 [US1] Em `dom/Transferencias/Transferencia.cs`:
  - `Executar` passa a receber `CarteiraId` e `UsuarioId` da origem e do destino, no lugar de
    `Carteira`;
  - checa a autotransferência e cria a transferência e o evento;
  - `ExecucaoTransferencia` passa a ter só `Transferencia` e `Evento`;
  - ajustar `ut/Domain/TransferenciaTests.cs` (sem as asserções de saldo, que foram para a T033).
- [X] T053 [US1] (Implementado como `Fatura.DebitoDoPagamento(carteiraId, agora)`, que já devolve a `Movimentacao`.) Criar `Fatura.DescricaoPagamento()` em `dom/Cartoes/Fatura.cs`, com o texto atual
  ("Pagamento da fatura MM/AAAA"). Em `app/Faturas/PagarFatura.cs`, trocar bloqueio, débito e
  lançamento por:
  ```csharp
  contas.DebitarAsync(new Movimentacao(carteiraId, pagamento.ValorAPagar, TipoLancamento.PagamentoFatura, fatura.Id.Valor, fatura.DescricaoPagamento(), agora))
  ```
  A falha continua virando `ErrosFatura.SaldoInsuficiente`. Ajustar os dublês em
  `ut/Application/PagarFaturaTests.cs`.
- [X] T054 [US1] (Implementado como `Recebivel.CreditoNaCarteira(descricaoCobranca, agora)`, que já devolve a `Movimentacao`.) Criar `Recebivel.DescricaoLancamento(string descricaoCobranca)` em
  `dom/Recebiveis/Recebivel.cs`: "Recebimento: …" ou "Antecipação: …", cortado em
  `Movimentacao.TamanhoMaximoDescricao`. Em `app/Recebiveis/AnteciparRecebivel.cs` e
  `app/Processamento/ProcessarDia.cs`, trocar bloqueio, crédito e lançamento por
  `contas.CreditarAsync`:
  - tipo `AntecipacaoRecebivel` ou `LiquidacaoRecebivel`;
  - origem igual ao id do recebível.

  Ajustar `ut/Application/ProcessarDiaTests.cs`.
- [X] T055 [US1] Em `app/Abstracoes/ITransferencias.cs`, tirar `BloquearCarteirasAsync` de
  `IUnidadeDeTransferencia` e `Saida`/`Entrada` de `Adicionar`. Reescrever
  `infra/Persistencia/UnidadeDeTransferencia.cs` como adaptador de `Bank.SharedKernel.Aplicacao.IUnidadeDeTrabalho`,
  no padrão de `infra/Persistencia/UnidadeDeTrabalho.cs`:
  - `IniciarAsync`, `ConfirmarAsync` e `DesfazerAsync` pela genérica;
  - `Adicionar` grava transferência e outbox no `BankDbContext`;
  - `TransferenciaConfiguracao.IndiceChave` → `ResultadoConfirmacao.ChaveDuplicada`;
  - qualquer outra restrição → `InvalidOperationException`.
- [X] T056 [US1] Em `app/Transferencias/RealizarTransferencia.cs`, seguir a research R5:
  - `IConsultasContas` no lugar de `ICarteiraConsultas`;
  - o nome do pagador vem de `titular.NomeCompleto`;
  - dentro da transação:
    1. `contas.BloquearAsync([origem, destino])`: destino ausente → `DestinatarioNaoEncontrado`,
       como hoje;
    2. idempotência;
    3. limite diário;
    4. `Transferencia.Executar`;
    5. `contas.DebitarAsync` (falha → recusa com o erro);
    6. `contas.CreditarAsync`;
    7. `unidade.Adicionar`;
    8. `ConfirmarAsync`.

  Ajustar `ut/Application/RealizarTransferenciaTests.cs` e `ut/Application/DublesTransferencia.cs`
  com dublês de `IConsultasContas` e `IMovimentacaoContas`.
- [X] T057 [US1] Criar `it/AtomicidadeMovimentacaoTests.cs`, no padrão de
  `it/AtomicidadeCadastroTests.cs`. A falha é forçada no banco por um trigger de teste, criado e
  removido pelo próprio teste, que recusa o `INSERT` em `lancamentos`. Esse é o último
  participante a gravar (o `BankDbContext` grava antes do `ContasDbContext`). Assim, o teste prova
  que as gravações já enviadas pelo outro contexto são desfeitas.

  Um caso por operação (SC-005, US1 cenário 4): transferência, pagamento de fatura, antecipação e
  liquidação (`ProcessarDia`). Em todos:
  - a resposta é a de falha inesperada de hoje;
  - não há lançamento novo;
  - o saldo das carteiras não muda;
  - a operação de origem não fica gravada: transferência e `outbox_eventos`, fatura paga e limite do
    cartão, recebível antecipado ou liquidado.

  **Execução**:
  - escrever e rodar no fim da fundação, depois da T032. Ele passa com o comportamento atual (prova
    de que a linha de base é atômica);
  - tem de continuar passando na T067;
  - o SQL do trigger passa a usar `contas.lancamentos` na T074.

---

## Phase 6: User Story 3 - Outros contextos usam só o contrato de Contas (Priority: P1)

**Goal**: cadastro, limites, cobrança, comprovante e extrato pelo contrato. Verificação de fronteira
com a lista vazia (research R7, R8).

**Independent Test**: `FronteirasTests` passa com `ExcecoesConhecidas.Todas` vazia, e toda a suíte
fica verde (T067).

- [X] T058 [US3] Em `app/Usuarios/RegistrarUsuario.cs`:
  - `IAberturaContas.AbrirAsync(new NovaConta(usuario.UsuarioId, usuario.TipoConta, usuario.CriadoEm))`
    depois de `IniciarAsync`, no lugar do gerador, de `Carteira.Criar`, de `Lancamento.Abertura` e do
    repositório;
  - `UsuarioRegistrado` com `CarteiraId`, `Saldo` e `Moeda` de `ContaAberta`;
  - ajustar `ut/Application/RegistrarUsuarioTests.cs`.
- [X] T059 [P] [US3] Em `app/Transferencias/ConsultarLimites.cs` e `app/Cobrancas/EmitirCobranca.cs`,
  trocar `ICarteiraConsultas` por `IConsultasContas.ObterCarteiraDoUsuarioAsync`, mantendo os mesmos
  erros.
- [X] T060 [P] [US3] Em `infra/Persistencia/TransferenciaRepositorio.cs`, trocar os joins com
  `Carteiras` por `IConsultasContas.ObterUsuariosDasCarteirasAsync([origem, destino])`. Se faltar um
  dos dois, devolve `null`, como hoje.
- [X] T061 [US3] Em `infra/Persistencia/ExtratoConsultas.cs`, compor o extrato (research R8):
  1. a página vem de `IConsultasContas.ObterRazaoAsync`;
  2. as transferências das origens `Transferencia` vêm de `contexto.Transferencias`, em lote;
  3. a carteira da contraparte é a outra ponta;
  4. o usuário vem de `ObterUsuariosDasCarteirasAsync`;
  5. o titular vem de `IConsultasIdentidade.ObterTitularesAsync`.

  `IExtratoConsultas` e `ItemExtrato` não mudam de forma.
- [X] T062 [US3] Remover de `app/Abstracoes/` os arquivos `ICarteiraConsultas.cs`,
  `ICarteiraRepositorio.cs` e `IGeradorNumeroConta.cs`. Remover `infra/Persistencia/CarteiraConsultas.cs`.
  Conferir com `rg "Bank\.Domain\.(Carteiras|Bancos)|ICarteiraConsultas|ICarteiraRepositorio" back/src`
  (zero).
- [X] T063 [P] [US3] Ajustar só as referências em `ut/` e `it/`:
  - `UsuarioComCarteira`, `ContasDeTeste` e `AberturaNaInicializacaoTests` passam a usar
    `CriarContextoContas`;
  - `CarteiraDoTitularTests`, `MinhaCarteiraTests`, `ExtratoTests`, `RazaoEImutabilidadeTests` e
    `DadosBancariosMigracaoTests` só mudam de referência;
  - nenhuma asserção muda (FR-025).
- [X] T064 [P] [US3] Atualizar o comentário da porta em
  `specs/018-modulo-identidade/contracts/contrato-publico-identidade.md`, seção "Porta implementada
  fora do módulo": agora quem implementa é o módulo Contas (documentação viva, research R9). Corrigir
  também o XML doc de `AddModuloIdentidadeApi` em
  `back/src/Modulos/Identidade/Bank.Modulos.Identidade/ModuloIdentidade.cs`, que ainda diz
  "implementada pelo núcleo antigo".
- [X] T065 [US3] Rodar `dotnet ef migrations has-pending-model-changes` no `BankDbContext` e no
  `ContasDbContext` (os dois limpos).
- [X] T066 [US3] Conferir que `arq/Modulos/ExcecoesConhecidas.cs` continua vazio e que nenhum tipo
  do módulo além de `ModuloContas` é público fora de `mcc/`.
- [X] T067 [US3] **Primeira verificação completa da extração**:
  - `dotnet build back/Bank.slnx -warnaserror`;
  - `dotnet test --solution back/Bank.slnx -c Release` (tudo verde, inclusive T033, T034,
    concorrência, idempotência e atomicidade);
  - contagem igual à da T001 mais os testes novos;
  - os testes de mensageria (`LeitorTransferenciaConcluidaTests`, `PublicacaoOutboxTests` e
    `NotificacoesAuditoriaTests`) verdes sem mudança: são a prova do SC-002 para eventos;
  - commits `refactor(contas): …` em etapas, conforme a ordem do plano (etapas 6 e 7).
- [X] T068 [US3] Criar `it/ContratoHttpContasTests.cs`: o trecho normalizado do OpenAPI de
  `/api/v1/carteiras/minha` e `/api/v1/transferencias/extrato` é igual a
  `it/Contratos/openapi-contas.main.json` (T001), no padrão de `ContratoHttpIdentidadeTests`.

**Checkpoint**: Contas é módulo e os consumidores usam só o contrato. Os dados ainda estão em
`public`.

---

## Phase 7: User Story 5 - Dados de Contas num schema próprio (Priority: P2)

**Goal**: tabelas, sequência, função de dígito e proteção de lançamentos no schema `contas`, com
histórico próprio, sem FK nem consulta atravessando schemas (research R13, R14).

**Independent Test**: `MigracaoContasTests` (banco vazio e populado) e a suíte inteira verde.

### Testes da US5 (escritos antes, falham primeiro)

- [X] T069 [US5] Criar `it/MigracaoContasTests.cs`, no padrão de `it/MigracaoIdentidadeTests.cs`.

  **Banco populado**:
  - migrar até antes de `RemoverDependenciasDeContas`;
  - popular carteiras, lançamentos, conta externa, transferência, cobrança e recebível;
  - guardar `last_value` da sequência e fotografar;
  - migrar o núcleo, Identidade e Contas.

  **Conferências**:
  - as 4 tabelas, a sequência e as 2 funções estão em `contas`;
  - as linhas e o `last_value` são os mesmos;
  - nenhuma FK cruza schemas (consulta do quickstart);
  - `fk_carteiras_bancos_codigo_banco`, `fk_contas_externas_bancos_codigo_banco` e
    `fk_lancamentos_carteiras` continuam;
  - `tg_lancamentos_imutavel` está ativo e usa `contas.impedir_alteracao_de_lancamento`, e um
    `UPDATE` falha com "Registro imutável";
  - `ck_carteiras_digito_conta` e `ck_contas_externas_digito_conta` citam `contas.calcular_digito_conta`;
  - `tg_transferencias_imutavel` continua com a função de `public`;
  - um cadastro novo recebe o número seguinte;
  - `contas.__EFMigrationsHistory` tem `LinhaDeBase` e `MoverParaSchemaContas`.

  **Banco vazio**: tudo criado no schema certo. **`Down`**: o `Down` de `MoverParaSchemaContas`
  devolve tudo a `public`.

### Implementação da US5

- [X] T070 [US5] Em `ContasDbContext`, ligar `HasDefaultSchema(Schema)`. Em
  `ConversoresBancarios.CheckDigito`, usar `digito_conta = contas.calcular_digito_conta(agencia,
  numero_conta)`.
- [X] T071 [US5] Gerar `MoverParaSchemaContas` e conferir o `Up`:
  - `EnsureSchema("contas")`;
  - `RenameTable` com `newSchema: "contas"` para `bancos`, `carteiras`, `lancamentos` e
    `contas_externas`;
  - `RenameSequence("seq_numero_conta_one_bank", newSchema: "contas")`;
  - `Sql(SqlContas.Ler("Procedures/MoverFuncaoDigitoParaContas.sql"))`, com o arquivo em
    `mc/Infrastructure/Persistencia/Sql/Procedures/` (`ALTER FUNCTION public.calcular_digito_conta(text,
    text) SET SCHEMA contas`), **antes** da recriação dos checks;
  - recriação dos dois checks de dígito;
  - `Sql(SqlContas.Ler("Procedures/ProtegerLancamentosEmContas.sql"))`, que cria
    `contas.impedir_alteracao_de_lancamento()` e recria `tg_lancamentos_imutavel` com ela.

  O `Down` é o inverso, com `newSchema: "public"` explícito, como na spec 018. Ele lê dois arquivos
  novos em `Sql/Procedures/`:
  - `RemoverProtecaoLancamentosEmContas.sql`: trigger de volta para a função de `public` e remoção
    de `contas.impedir_alteracao_de_lancamento()`;
  - `DevolverFuncaoDigitoParaPublic.sql`.

  Os checks voltam sem schema. Nenhum SQL como string no C#. Classe `internal`. A T069 passa.
- [X] T072 [US5] Qualificar com `contas.` as 4 SQL de `mc/Infrastructure/Persistencia/Sql/Consultas/`,
  inclusive `nextval('contas.seq_numero_conta_one_bank')`.
- [X] T073 [P] [US5] Qualificar `scripts/sql/dados-bancarios/criar-conta-poupanca.sql` e
  `registrar-contas-outros-bancos.sql` (`contas.carteiras`, `contas.contas_externas`,
  `contas.bancos`, `contas.calcular_digito_conta`, `contas.seq_numero_conta_one_bank`).
  `it/ScriptsDadosBancariosTests.cs` passa.
- [X] T074 [P] [US5] Qualificar o SQL de teste em `it/` que cita `carteiras`, `lancamentos`,
  `bancos`, `contas_externas` ou `calcular_digito_conta` (cerca de 27 arquivos, por
  `rg -l "carteiras|lancamentos|contas_externas|bancos|calcular_digito_conta" back/tests --type cs`).
  Critério, verificado caso a caso: qualificar toda consulta que roda **depois** de
  `MoverParaSchemaContas`, o que inclui os testes de migração que migram até o fim (`null`), como
  `DadosBancariosMigracaoTests` e `MigracaoIdentidadeTests`. Fica sem qualificar só o SQL que roda
  num banco parado antes dessa migration (a preparação de `MigracaoOrigemLancamentoTests`,
  `MigracaoContasTests` e `CodigoCobrancaMigracaoTests`).
- [X] T075 [P] [US5] (Nada a mudar: o e2e só cita `lancamentos_fatura`, de Cartões, e as rotas HTTP.) Qualificar o SQL de apoio dos testes e2e em `fe/e2e/apoio.ts`,
  `fe/e2e/apoioCartao.ts`, `fe/e2e/inicio.spec.ts` e `fe/e2e/telemetria.spec.ts`.
- [X] T076 [US5] Verificar:
  - `has-pending-model-changes` nos três contextos (limpos);
  - `rg -n "FROM carteiras|JOIN carteiras|FROM lancamentos|INTO lancamentos" back/src` só com
    resultados qualificados ou em migrations históricas;
  - suíte verde.

  Fazer o commit `feat(contas): dados no schema contas`.

**Checkpoint**: todas as histórias funcionando. Falta a prova final.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T077 [P] Atualizar `docs/desenvolvimento.md`, seção de módulos:
  - Contas;
  - o contrato de movimentação na unidade de quem chama;
  - a ordem dos serviços hospedados;
  - o schema `contas`;
  - o padrão de fases (expandir e contrair) para trocar FKs por referência sem chave.
- [ ] T078 Seguir o [quickstart.md](quickstart.md), passos 3 e 4:
  - OpenAPI normalizado igual ao `openapi-main.json`;
  - `npm --prefix src/frontend run api:tipos`, com o diff de `fe/src/api/schema.d.ts` limitado à
    posição do bloco `/api/v1/carteiras/minha`;
  - commit `chore(frontend): …` se o arquivo mudar.
- [ ] T079 Banco populado (quickstart, passo 3):
  - Compose da `main` com dados de todos os fluxos;
  - subir a branch sobre o mesmo volume;
  - conferir saldos por carteira, `last_value` da sequência, schemas e FKs.
- [ ] T080 Testes e2e com os prazos de sessão do CI (quickstart, passo 5). O resultado deve ser o
  mesmo da spec 018: 119 testes passam e 13 são pulados.
- [ ] T081 Fechamento:
  - comentar na #67 o que foi migrado (quickstart, passo 6);
  - marcar na #63 os checkboxes efetivamente concluídos;
  - pôr `**Status**: Implemented` em `spec.md`;
  - commit `docs(contas): …`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **US4 (Phase 2)**: depende da T001. Roda inteira antes da fundação (research R1). Dentro dela, as
  fases 1 → 2 → 3 → 4 são estritamente sequenciais.
- **Foundational (Phase 3)**: depende da US4, porque `TipoOrigem` e `Lancamento` precisam estar no
  estado final antes de mover.
- **US2 → US1 → US3 (Phases 4–6)**: um único bloco de compilação, em sequência. A T067 é o primeiro
  ponto verde depois da T032.
- **US5 (Phase 7)**: depende da T067.
- **Polish (Phase 8)**: depende de todas.

### Within Each User Story

- Testes de comportamento novo antes da implementação: T004, T013, T017, T033, T034 e T069. A T057 (atomicidade) é escrita e roda verde logo depois da T032, antes do bloco US2–US3.
- Domínio → aplicação → infraestrutura → endpoints → registro.
- Migrations geradas só depois da mudança de modelo correspondente (T007 depois de T006; T016 depois
  de T014; T021 depois de T019; T049 e T050 depois de T041 a T048; T071 depois de T070).

### Parallel Opportunities

- T005 com T002 e T003.
- T023, T024, T027, T029 e T031 entre si.
- T033 e T034. T036 com T035, que são arquivos diferentes.
- T059, T060, T063 e T064.
- T073, T074 e T075.

## Parallel Example: Foundational

```text
T023 Criar mcc/Bank.Modulos.Contas.Contratos.csproj
T024 Criar mc/Bank.Modulos.Contas.csproj
T027 Criar OrigemLancamento e RestricoesContas
T029 Criar IConsultasContas, IMovimentacaoContas e IAberturaContas
T031 Incluir Contas nos testes de arquitetura
```

## Parallel Example: User Story 5

```text
T073 Scripts operacionais com schema contas
T074 SQL dos testes de integração com schema contas
T075 SQL de apoio do e2e com schema contas
```

## Implementation Strategy

### MVP First

O menor incremento entregável é a **US4** (Phase 2). Ela já cumpre o critério "nenhuma FK de
`lancamentos` para tabelas de outros módulos" e deixa o lançamento pronto para mudar de lugar, sem
mexer em mais nada.

### Incremental Delivery

1. Setup e US4: quatro commits verdes, um por fase.
2. Fundação: contrato e projetos, verde.
3. US2, US1 e US3 em sequência, com a primeira verificação completa na T067 e o contrato HTTP na
   T068.
4. US5: schema `contas`, verde.
5. Polish: OpenAPI, banco populado, e2e, #67 e #63.

## Notes

- Commits em Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- O PR só é aberto quando pedido, com `--assignee @me`.
- Os checkboxes da #63 só são marcados quando o item está efetivamente feito.
- Nenhuma asserção de comportamento muda. Quando um teste precisar mudar além de referências, o
  motivo tem de estar no FR-025 (unidade dividida).
