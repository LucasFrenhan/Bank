# Guia de desenvolvimento

Como executar, testar e evoluir o projeto Bank. As regras obrigatórias do projeto estão na
[constituição](../.specify/memory/constitution.md).

## Ambiente local

Infraestrutura de apoio ao desenvolvimento, definida em
[`specs/001-infra-local`](../specs/001-infra-local/spec.md).

**Pré-requisito:** Docker Desktop (Windows/macOS) ou Docker Engine (Linux) em execução,
com Docker Compose v2.

```bash
# (opcional) personalizar portas e credenciais — sem .env, valem os mesmos padrões
cp .env.example .env

# subir e aguardar até todos os serviços estarem saudáveis
docker compose up -d --wait

# ver o estado (todos devem estar "(healthy)")
docker compose ps

# parar mantendo os dados
docker compose down

# reset: parar e apagar todos os dados
docker compose down -v
```

| Serviço | Endereço | Credenciais padrão |
| --- | --- | --- |
| PostgreSQL | `localhost:5432`, banco `bank` | `bank` / `bank_dev_password` |
| RabbitMQ (AMQP) | `localhost:5672`, vhost `bank` | `bank` / `bank_dev_password` |
| RabbitMQ Management | <http://localhost:15672> | `bank` / `bank_dev_password` |
| Aspire Dashboard (traces, métricas e logs) | <http://localhost:18888> | sem login |
| OTLP gRPC / HTTP | `http://localhost:4317` / `http://localhost:4318` | sem autenticação |
| API (`/health`, `/scalar/v1`) | <http://localhost:8080> | sem autenticação |
| Worker de mensageria (`/health/pronto`) | sem porta publicada (`docker compose ps worker`) | usa as credenciais do RabbitMQ |
| Frontend | <http://localhost:3000> | conta criada na própria tela |

- O `docker compose up -d --wait` também constrói e sobe a API e o frontend (use `--build` após alterar
  o código). Para subir só a infraestrutura e rodar a API pelo SDK:
  `docker compose up -d --wait postgres rabbitmq aspire-dashboard`.
- As portas escutam apenas em `127.0.0.1` e podem ser alteradas no `.env`, por exemplo
  `POSTGRES_PORT=55432` se a 5432 já estiver ocupada.
- As credenciais são exclusivamente para desenvolvimento local.
- A telemetria do Aspire Dashboard fica só em memória e é perdida ao reiniciar o contêiner.
- Strings de conexão, endpoints e garantias do ambiente:
  [contrato do ambiente local](../specs/001-infra-local/contracts/ambiente-local.md).
- Roteiro completo de validação: [quickstart](../specs/001-infra-local/quickstart.md).

## Backend (API)

Solução .NET 10 em `src/backend/Bank.slnx`, definida em
[`specs/002-setup-api`](../specs/002-setup-api/spec.md): hosts `Bank.Api` e `Bank.Worker`, os seis
módulos (`src/backend/src/Modulos/`), o Shared Kernel (`src/backend/src/SharedKernel/`, spec 017) e os projetos de
teste unitário, de integração e de arquitetura.

**Pré-requisito:** SDK do .NET 10 (`dotnet --version` na raiz deve mostrar `10.0.4xx`; o
`global.json` fixa a versão).

```bash
# ferramentas locais (dotnet-ef, fixado em .config/dotnet-tools.json)
dotnet tool restore

# compilar e executar todos os testes (os de integração exigem Docker: PostgreSQL via Testcontainers)
dotnet build src/backend/Bank.slnx
dotnet test --solution src/backend/Bank.slnx

# rodar a API pelo SDK (com o ambiente local no ar: banco e telemetria)
docker compose up -d --wait postgres rabbitmq aspire-dashboard
dotnet user-secrets set "Jwt:ChaveAssinatura" "$(openssl rand -base64 48)" --project src/backend/src/Bank.Api  # uma vez
dotnet user-secrets set "Cartoes:ChaveDerivacao" "$(openssl rand -base64 48)" --project src/backend/src/Bank.Api  # uma vez
dotnet run --project src/backend/src/Bank.Api
```

Sem as duas chaves acima a API não sobe (`Jwt:ChaveAssinatura é obrigatória...`). Elas ficam no
perfil do usuário e valem também para o Visual Studio. No Windows (PowerShell), sem `openssl`:

```powershell
$chave = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
dotnet user-secrets set "Jwt:ChaveAssinatura" $chave --project src/backend/src/Bank.Api
# mesma chave de cartões do docker-compose.yml, para ler os cartões já criados pelo Compose
dotnet user-secrets set "Cartoes:ChaveDerivacao" "bank-dev-only-card-derivation-key-change-me-0123456789" --project src/backend/src/Bank.Api
```

| Recurso | SDK (`dotnet run`) | Compose |
| --- | --- | --- |
| Saúde | <http://localhost:5080/health> | <http://localhost:8080/health> |
| Documentação interativa (Scalar) | <http://localhost:5080/scalar/v1> | <http://localhost:8080/scalar/v1> |
| Documento OpenAPI | <http://localhost:5080/openapi/v1.json> | <http://localhost:8080/openapi/v1.json> |

- A documentação (Scalar e OpenAPI) só existe fora do ambiente `Production`.
- Toda resposta de erro usa `ProblemDetails` com `traceId`, que pode ser buscado no
  Aspire Dashboard (<http://localhost:18888>), onde a API aparece como `bank-api`.
- Outra porta pelo SDK: `dotnet run --project src/backend/src/Bank.Api --urls http://localhost:5090`.
- Garantias de erro, endpoints e telemetria:
  [contrato da API base](../specs/002-setup-api/contracts/api-base.md).

### Módulos e fronteiras

O backend é um **monólito modular** (constituição, Princípio VIII; issue #58, transição concluída na
[`specs/024-remover-nucleo-antigo`](../specs/024-remover-nucleo-antigo/spec.md)). A fundação está em
[`specs/017-modulos-fundacao`](../specs/017-modulos-fundacao/spec.md) , o primeiro módulo, **Identidade**,
em [`specs/018-modulo-identidade`](../specs/018-modulo-identidade/spec.md), o segundo, **Contas**, em
[`specs/019-modulo-contas`](../specs/019-modulo-contas/spec.md), o terceiro, **Transferências**, em
[`specs/020-modulo-transferencias`](../specs/020-modulo-transferencias/spec.md), o quarto, **Cartões**, em
[`specs/021-modulo-cartoes`](../specs/021-modulo-cartoes/spec.md), o quinto, **Cobranças**, em
[`specs/022-modulo-cobrancas`](../specs/022-modulo-cobrancas/spec.md), e o sexto, **Notificações**, em
[`specs/023-modulo-notificacoes`](../specs/023-modulo-notificacoes/spec.md). A spec 024 removeu o
antigo núcleo em camadas (`Bank.Domain`, `Bank.Application` e `Bank.Infrastructure`): o cadastro de usuário foi para
Identidade, e o outbox, os eventos processados e o RabbitMQ foram para o bloco de mensageria do Shared Kernel. Para
extrair um módulo como serviço, veja [extração de módulo](extracao-de-modulo.md).

- **Shared Kernel** (`src/backend/src/SharedKernel/`):
  - `Bank.SharedKernel` não tem nenhuma dependência e contém:
    - `Dinheiro`, `ValorMonetario` (valor positivo informado pelo cliente; spec 020), `Erro`, `Resultado`,
      `IIdentificador` e `EventoId`;
    - `CalendarioBancario` e `CalendarioBrasilia` (dia civil de Brasília; spec 020) (namespace `.Calendario`);
    - `Paginacao`, `PaginaDe`, `Entradas` e `ErrosIdempotencia`, com o título de `idempotencia-divergente`
      (namespace `.Aplicacao`);
    - `IUnidadeDeTrabalho` e `Confirmacao` (a restrição única violada volta por nome) e `TitulosProblema`
      (namespace `.Aplicacao`; spec 018);
    - `ISaidaDeEventos` e `EventoDeIntegracao` (namespace `.Aplicacao`; spec 020): um módulo grava um evento de
      integração no outbox, na unidade de trabalho em andamento, sem usar o contexto de dados da mensageria. O bloco de
      mensageria a implementa sobre `mensageria.outbox_eventos` (`SaidaDeEventosOutbox`), e o evento só existe se a unidade for
      confirmada. O módulo dono do evento define e serializa o formato no próprio contrato (por exemplo,
      `TransferenciaConcluidaV1`).
    - `IManipuladorDeEventos`, `MensagemDeEvento` e `LeituraDeEvento` (namespace `.Aplicacao`; spec 023), o par de
      entrada da saída de eventos: um módulo consome uma fila sem conhecer o broker. O módulo declara a fila que consome numa
      `AssinaturaDeEventos` (nome do consumidor, fila, routing key e uso de filas de espera; spec 024) e a registra com
      `AddEntradaDeEventos<TManipulador>(assinatura)`, que inscreve o manipulador keyed scoped pelo nome do consumidor.
      A mensageria deriva DLQ e filas de espera da assinatura, monta a `MensagemDeEvento` (tipo, id, versão do cabeçalho e corpo), chama `Ler` e, se a leitura for
      válida, abre a `IUnidadeDeTrabalho`, registra o evento em `mensageria.eventos_processados`, chama `ProcessarAsync` e
      confirma, tudo antes do ACK. Leitura inválida vai para a DLQ sem nova tentativa. O Worker não parte se uma
      assinatura não tiver manipulador, um manipulador não tiver assinatura ou um nome de consumidor ou fila se repetir.
  - `Bank.SharedKernel.Infrastructure` só pode ser usado por Infrastructure e contém:
    - o `IdentificadorConverter`;
    - `AddEntradaDeEventos` (namespace `.Mensageria`; spec 024) e `AddMigracoesNaInicializacao`, com o coordenador das
      migrations da inicialização (ver "Migrations", abaixo);
    - `AddBancoCompartilhado` e `AddContextoDeDados<T>`: uma conexão por escopo, compartilhada por todos os
      `DbContext`, e a unidade de trabalho que confirma ou desfaz todos juntos (spec 018, research R2);
    - `LeitorSqlEmbutido`, a leitura dos `.sql` embutidos de cada assembly.
    - `RotinaDiariaHospedada` e `RotinaDiariaOptions` (namespace `.Hospedagem`; spec 021): base das rotinas diárias do
      Worker. Faz o laço, cria o escopo, registra a falha da rodada e espera o intervalo ou a próxima 00:00 de Brasília.
      Cada rotina herda e implementa `ExecutarRodadaAsync`; `AddRotinaDiaria<T>()` registra a rotina e, uma vez, a seção
      `ProcessamentoDiario`, validada na partida.
  - `Bank.SharedKernel.Web` (ASP.NET Core) traduz `Resultado` em ProblemDetails
    (`ResultadoHttp.ParaProblema(resultado, titulos)`). É usado por endpoints e hosts, nunca por domínio,
    aplicação ou contrato. Os títulos de cada código ficam com o contexto dono dele (por exemplo,
    `ErrosIdentidade.Titulos`, no contrato de Identidade). Também tem `EndpointsIdempotentes`: o cabeçalho
    `Idempotency-Key` obrigatório no OpenAPI, usado pelos módulos e pelo host (spec 020).
  - `Bank.SharedKernel.Mensageria` (spec 024), referenciado só pelos hosts: o outbox e os eventos processados (schema
    `mensageria`, `MensageriaDbContext`), o SQL deles em `Persistencia/Sql/Consultas`, e todo o RabbitMQ (`Transporte/`:
    conexão, topologia, despachante e consumidores). Os hosts o registram com `AddMensageria(cfg)` (os dois),
    `AddMensageriaApi(cfg)` (API) e `AddMensageriaWorker()` (Worker), antes de `AddModulos`. Nenhum módulo usa um tipo
    dele (regra MOD-03).
  - Não entram no kernel os identificadores de cada contexto (`UsuarioId`, `CarteiraId`…), que ficam no
    contexto dono: `UsuarioId` é do contrato de Identidade e `CarteiraId`, do de Contas.
  - Para incluir algo no kernel, a justificativa vai no `plan.md` da spec que o inclui.
- **Formato de módulo**: em `src/backend/src/Modulos/<Nome>/`, cada módulo tem dois projetos:
  - `Bank.Modulos.<Nome>`, com Domain, Application, Infrastructure e Endpoints. Tudo é `internal`, exceto
    a classe de registro `Modulo<Nome>`.
  - `Bank.Modulos.<Nome>.Contratos`, público.

  Para incluir um módulo, adicione uma linha no `Modulos/RegistroModulos.cs` da API e outra no do Worker,
  e siga o [contrato do formato de módulo](../specs/017-modulos-fundacao/contracts/formato-modulo.md).
  O módulo de exemplo `Alfa`, em `tests/Bank.ArchitectureTests.Exemplos`, mostra o formato completo; o
  módulo real `Identidade` mostra o resto. O registro tem três métodos:
  - `AddModulo<Nome>` (API e Worker);
  - `AddModulo<Nome>Api`, opcional, para o que só a API tem (no caso de Identidade, o JWT, cuja chave o Worker não
    tem);
  - `AddModulo<Nome>Worker`, opcional.
- **Operações entre módulos que mexem em dinheiro** (constituição, Princípio IV): o caso de uso abre a
  `IUnidadeDeTrabalho` e chama o contrato do outro módulo dentro dela, de forma síncrona. Contas expõe
  `IMovimentacaoContas` (bloquear, debitar e creditar, com a origem da operação) e `IAberturaContas`; nada é gravado
  antes de `ConfirmarAsync`. Uma movimentação repetida (mesma origem e direção) volta como
  `Confirmacao.Duplicidade(RestricoesContas.OrigemDuplicada)`. A ordem de bloqueio de cada caso de uso não muda:
  o débito ou o crédito é pedido no mesmo ponto em que a carteira era bloqueada.
  Cartões expõe `IPagamentosCartoes` (validar os dados, achar o pagamento aprovado por chave e autorizar, com o limite
  consumido, a autorização e a compra) e `IConsultasCartoes` (bandeira do catálogo). O pagamento de cobrança bloqueia a
  cobrança e depois chama `AutorizarAsync`, que bloqueia o cartão; uma chave repetida aparece na confirmação como
  duplicidade reconhecida por `RestricoesCartoes.EhPagamentoDuplicado`.
  Cobranças expõe só `CobrancaId` e `CobrancaPagaV1` (o formato de `cobranca.paga`, com as opções de JSON). O
  pagamento grava o evento pela `ISaidaDeEventos`, no mesmo commit da cobrança paga, do recebível e da compra em
  Cartões; o módulo Notificações lê o evento só pelo contrato.
  Notificações tem o contrato vazio (só o marcador do assembly, até a #71): nenhum outro contexto usa tipos dele. Ele
  consome `transferencia.concluida` e `cobranca.paga` pela entrada de eventos e consulta os destinatários em
  Identidade por `IConsultasIdentidade`.
- **Dados de um módulo**: schema próprio no PostgreSQL (`identidade`, `contas`, `transferencias`, `cartoes`, `cobrancas` e `notificacoes`), `DbContext` e migrations
  na Infrastructure do módulo, com histórico em `<schema>.__EFMigrationsHistory`. O contexto é registrado por
  `AddContextoDeDados<T>` para participar da transação compartilhada. Não há chave estrangeira, join nem SQL
  entre schemas: um módulo lê dados de outro pelos contratos (`IConsultasIdentidade`, `IConsultasContas`). Uma referência a dado de outro módulo fica só no identificador, com índice. Os objetos de banco
  do módulo (sequências, functions, triggers) também vão para o schema dele, e o SQL os cita com o schema.
  - **Migrations** (spec 024): cada contexto tem uma migration `Inicial`, gerada do modelo, que cria o próprio
    schema num banco vazio (funções e triggers pelos `.sql` do módulo). A próxima migration de um módulo:

    ```bash
    dotnet ef migrations add <Nome> --project src/Modulos/Identidade/Bank.Modulos.Identidade \n      --startup-project src/Bank.Api --context IdentidadeDbContext --output-dir Infrastructure/Persistencia/Migrations
    ```

    As classes geradas pelo EF são `public`; troque para `internal` (o formato de módulo exige). O EF encontra
    tipos não públicos. A pasta `Migrations/` tem um `.editorconfig` que trata o código gerado como gerado. Na
    mensageria, `--project src/SharedKernel/Bank.SharedKernel.Mensageria --context MensageriaDbContext
    --output-dir Persistencia/Migrations`.
  - **Coordenador** (`MigracoesNaInicializacao`, em `Bank.SharedKernel.Infrastructure`): só a API migra. Cada contexto
    se inscreve com `AddMigracoesNaInicializacao<TContexto>(HistoricoDaMain.Ids)` no `AddModulo<Nome>Api` (a mensageria
    no `AddMensageriaApi`, primeiro). Na partida, ele classifica todos os contextos pelo histórico (Vazio, Na main,
    Atual ou Desatualizado) antes de mudar qualquer coisa e então aplica as migrations na ordem de registro
    (mensageria, Identidade, Contas, Transferências, Cartões, Cobranças e Notificações).
  - **Banco na main anterior à spec 024**: o coordenador o converte numa única transação: move `outbox_eventos` e
    `eventos_processados` do `public` para `mensageria` (sem cópia), apaga do `public` o histórico e a função do
    núcleo antigo e troca o histórico de cada contexto pela `Inicial`. Nenhuma linha dos módulos é tocada.
  - **Banco desatualizado** (qualquer outro histórico, ou um contexto vazio misturado com outros): a API não sobe, e a
    mensagem lista cada contexto com o estado, as migrations aplicadas e as esperadas. Nada é alterado; o banco precisa
    primeiro chegar à main anterior à spec 024.
  - `has-pending-model-changes` precisa ficar limpo em todos os contextos (`MensageriaDbContext`, `IdentidadeDbContext`,
    `ContasDbContext`, `TransferenciasDbContext`, `CartoesDbContext`, `CobrancasDbContext` e `NotificacoesDbContext`).
  - Para trocar uma chave estrangeira por uma referência sem chave (como a origem do lançamento, spec 019), use
    expandir e contrair, um commit por fase: (1) coluna nova preenchida pela migration; (2) código grava nos dois
    formatos e lê da nova; (3) código para de gravar na antiga, com a restrição nova no lugar da antiga; (4) a
    coluna e a chave antigas saem. Um teste de migração por fase confere dados e `Down`. O teste
    `MigracaoBancoTests` compara o banco vazio migrado com o banco da main (`Migracao/BancoNaMain.sql`, congelado)
    migrado; uma diferença de estrutura se corrige no código, nunca no script. Se a tabela for imutável,
    o `.sql` do preenchimento desliga o trigger só durante o `UPDATE`, dentro da transação da migration.
- **Regras de fronteira (MOD-01 a MOD-07)** ficam em `tests/Bank.ArchitectureTests/Modulos/` e valem
  para todo namespace `Bank.Modulos.<Nome>`, sem configuração por módulo. As regras proíbem:
  - módulo usar algo de outro fora do contrato público, ou a persistência de outro;
  - módulo depender de um host ou do bloco de mensageria;
  - módulo ferir as camadas do Princípio II;
  - Shared Kernel depender de módulos ou frameworks (a web comum pode usar ASP.NET Core; a mensageria, EF Core,
    Npgsql e RabbitMQ, mas não módulos nem hosts);
  - host usar o interno de um módulo;
  - domínio, aplicação ou contrato usar a infraestrutura ou a web comum (endpoints podem usar a web comum).

  A falha lista uma linha por violação, no formato `MOD-0X <descrição>: <Origem> → <Destino>`. A tabela
  completa está no [contrato das regras](../specs/017-modulos-fundacao/contracts/regras-fronteira.md).
- **Exceções conhecidas** (`tests/Bank.ArchitectureTests/Modulos/ExcecoesConhecidas.cs`):
  - Cada entrada tem regra, origem, destino, motivo e issue no formato `#N`.
  - A lista começa vazia e só diminui. Nenhum PR acrescenta entradas (constituição, Princípio VII):
    quem extrai um módulo corrige no próprio PR as violações que aparecerem.
  - Uma entrada sem violação correspondente quebra o build ("exceção obsoleta"). Remova a entrada no
    mesmo PR que corrige a violação.
  - Uma regra com falso positivo é corrigida na própria regra, com um exemplo em `Violacoes/`. A regra
    nunca é desligada.

### Usuários, carteiras e autenticação

Cadastro (`POST /api/v1/autenticacao/registrar`), login com JWT
(`POST /api/v1/autenticacao/login`) e consulta da carteira (`GET /api/v1/carteiras/minha`),
definidos em [`specs/003-usuarios-carteiras`](../specs/003-usuarios-carteiras/spec.md) —
[contrato](../specs/003-usuarios-carteiras/contracts/usuarios-carteiras-api.md) e
[roteiro de validação](../specs/003-usuarios-carteiras/quickstart.md).

- **Chave JWT** (obrigatória; a API não sobe sem ela, com ≥ 32 bytes): pelo SDK, via
  `dotnet user-secrets` (comando acima); no Compose, `JWT_CHAVE_ASSINATURA` do `.env`, com
  um padrão só de desenvolvimento em `.env.example`.
- **Banco**: fora de `Production`, as migrations são aplicadas automaticamente ao subir a
  API (`Persistencia:AplicarMigracoesNaInicializacao`). Para criar uma migration, veja "Módulos e fronteiras",
  acima.
- **Cadastro**: caso de uso `RegistrarUsuario` e endpoint no módulo Identidade (spec 024), que abre a conta pelo
  contrato de Contas (`IAberturaContas`) na mesma unidade de trabalho.

- **Saldo de demonstração**: fora de `Production`, contas PF nascem com R$ 10,00 e PJ com
  R$ 0,00 (`Carteiras:SaldoInicial`); em `Production` ambos são R$ 0,00 e a API recusa subir
  com outro valor. Os dados de carteiras locais existem só para testes.
- No Scalar, use **Authorize** (esquema `Bearer`) com o `tokenAcesso` do login para chamar
  os endpoints protegidos.
- **Dados do titular**: `GET /api/v1/usuarios/me` devolve nome, e-mail, documento (sem
  máscara), tipo de conta e data de cadastro do usuário do token, com `Cache-Control: no-store`
  — [contrato](../specs/005-usuarios-me/contracts/usuarios-me-api.md) (spec 005).
- **Dados bancários** ([spec 012](../specs/012-dados-bancarios-carteira/spec.md)): toda carteira
  tem banco, agência, número de 8 dígitos com dígito verificador e tipo, expostos em
  `contaBancaria` de `GET /api/v1/carteiras/minha`
  ([contrato 1.1.0](../specs/012-dados-bancarios-carteira/contracts/carteira-minha.md)).
  - Bancos fixos (tabela `bancos`): 001 One Bank (o nosso), 002 Banco Aurora, 003 Banco
    Horizonte, 004 Banco Atlântico e 005 Banco Cerrado (os quatro últimos são simbólicos).
  - O cadastro cria sempre **conta corrente** no 001, agência 0001, com o próximo número da
    sequence `contas.seq_numero_conta_one_bank` (lacunas são normais quando um cadastro falha).
  - Dígito verificador: Luhn (módulo 10) sobre agência + número, em C#
    (`ContaBancaria.CalcularDigito`) e na function SQL `contas.calcular_digito_conta`, conferida por
    `CHECK` nas tabelas.
  - Contas de outros bancos e conta poupança só por script (reexecutáveis), na raiz do
    repositório:

    ```bash
    docker compose exec -T postgres psql -U bank -d bank -v ON_ERROR_STOP=1 < scripts/sql/dados-bancarios/registrar-contas-outros-bancos.sql
    docker compose exec -T postgres psql -U bank -d bank -v ON_ERROR_STOP=1 < scripts/sql/dados-bancarios/criar-conta-poupanca.sql
    ```

    O segundo cria o titular `poupanca.demo@exemplo.com.br` (senha `Poupanca@123`) com conta
    poupança no 001. As contas dos bancos 002–005 ficam em `contas_externas`, sem login nem saldo.

### Transferências e extrato

Definidos em [`specs/006-transferencias`](../specs/006-transferencias/spec.md) —
[contrato](../specs/006-transferencias/contracts/transferencias-api.md),
[evento](../specs/006-transferencias/contracts/evento-transferencia-concluida.md) e
[roteiro de validação](../specs/006-transferencias/quickstart.md).

- **Transferir** (`POST /api/v1/transferencias`, só PF): corpo `documentoDestino` (CPF ou CNPJ,
  com ou sem máscara), `valor` (≥ 0,01, até 2 casas) e `descricao` opcional (até 200). O
  cabeçalho **`Idempotency-Key`** (UUID gerado pelo cliente) é obrigatório: reenviar com a mesma
  chave e os mesmos destino e valor devolve `200` com o comprovante original, sem novo débito;
  com outro destino ou valor, `409`. Saldo insuficiente e autotransferência → `422`.
- **Consultar destinatário** (`POST /api/v1/transferencias/destinatarios/consultar`, só PF):
  confirma nome e tipo de conta antes de enviar. O documento vai no corpo, nunca na URL.
- **Extrato** (`GET /api/v1/transferencias/extrato`, PF e PJ): `pagina` (padrão 1),
  `tamanhoPagina` (padrão 20, máximo 100) e `direcao` (`Entrada`/`Saida`), mais recente
  primeiro; CPF de terceiros mascarado, CNPJ completo.
- **Consultar transferência** (`GET /api/v1/transferencias/{transferenciaId}`, PF e PJ —
  [spec 008](../specs/008-consulta-transferencia/spec.md)): reabre o comprovante. Só o pagador e
  o recebedor enxergam; para qualquer outra conta, a resposta é o mesmo `404
  transferencia-nao-encontrada` de um identificador inexistente. Para o recebedor,
  `chaveIdempotencia` vem `null`. Identificador que não é UUID → `400`.
- **Comprovante** (envio e consulta, contrato v1.1.0): traz `pagador.documento` com o CPF
  mascarado (`•••.982.247-••`) e `criadoEm` com precisão de microssegundos, igual ao gravado.
- **Limites** ([spec 009](../specs/009-limite-transferencia/spec.md), contrato v1.2.0): PF tem
  limite por transferência (padrão R$ 1.000,00) e diário (padrão R$ 5.000,00, soma das
  transferências enviadas no dia civil de **Brasília**, que vira à meia-noite local). Acima de um
  deles → `422 limite-excedido`, com `tipoLimite` (`PorOperacao`/`Diario`), `limite` e
  `valorDisponivel`; o limite é verificado antes do saldo, e um reenvio idempotente não passa por
  ele. `GET /api/v1/transferencias/limites` (só PF) devolve limites, transferido e disponível
  hoje.
  - Configuração `Transferencias:Limites:PessoaFisica:PorOperacao` e `...:Diario`; valor vazio
    desliga o limite. No Compose, `LIMITE_PF_POR_OPERACAO` e `LIMITE_PF_DIARIO` do `.env` (vazia
    desliga; não definida usa o padrão). Para ver a recusa com o saldo de demonstração:
    `LIMITE_PF_POR_OPERACAO=4.00 LIMITE_PF_DIARIO=6.00 docker compose up -d --build --wait`.
  - O dia de Brasília usa o fuso `America/Sao_Paulo` (imagem com `tzdata`) ou, no Windows,
    `E. South America Standard Time`; sem nenhum dos dois, a API não sobe.
- **Módulo**: tudo acima é do módulo **Transferências** (`src/backend/src/Modulos/Transferencias/`; spec 020), que
  mapeia as rotas de `/api/v1/transferencias`. O contrato público só tem `TransferenciaId` e o formato V1 da
  mensagem `transferencia.concluida`; o leitor do módulo Notificações lê a mensagem por ele. A tabela fica
  em `transferencias.transferencias`, com o trigger de imutabilidade em `transferencias.impedir_alteracao_de_transferencia`.
- **Razão**: transferências e lançamentos são imutáveis (trigger no banco) e toda carteira tem
  saldo = soma dos lançamentos. Cada lançamento guarda a origem (`tipo_origem` + `origem_id`, sem chave estrangeira;
  spec 019), e o banco aceita uma só movimentação por origem e direção. O evento `transferencia.concluida` é gravado em `mensageria.outbox_eventos`
  na mesma transação e publicado pelo Worker (ver "Mensageria", abaixo).
- **Abertura**: o saldo de demonstração vira um lançamento `Abertura` no cadastro; fora de
  `Production`, ao subir a API, carteiras antigas sem abertura a recebem
  (`Persistencia:CriarLancamentosDeAberturaNaInicializacao`).
- **SQL puro** (bloqueio `FOR UPDATE`, trigger, abertura) fica em arquivos `.sql` embutidos no assembly do dono
  (constituição v1.1.0): o de carteiras e lançamentos em
  `src/backend/src/Modulos/Contas/Bank.Modulos.Contas/Infrastructure/Persistencia/Sql/` (schema `contas`), o de
  transferências em `src/backend/src/Modulos/Transferencias/Bank.Modulos.Transferencias/Infrastructure/Persistencia/Sql/`
  (schema `transferencias`), o do outbox em
  `src/backend/src/SharedKernel/Bank.SharedKernel.Mensageria/Persistencia/Sql/` (schema `mensageria`).

### Bandeira externa (spec 025)

Definida em [`specs/025-bandeira-externa`](../specs/025-bandeira-externa/spec.md) —
[contrato HTTP](../specs/025-bandeira-externa/contracts/bandeira-api.md),
[eventos](../specs/025-bandeira-externa/contracts/eventos-cartoes-bandeira.md) e
[roteiro de validação](../specs/025-bandeira-externa/quickstart.md). A bandeira é um serviço separado em
`src/bandeira/` (solução, banco e contêiner próprios) que decide as compras e é dona do limite; o Bank guarda só uma
cópia do limite para exibir. Visão geral do padrão: [integração com serviços externos](integracao-servicos-externos.md).

**Certificados** (uma vez, antes do primeiro `docker compose up`): a bandeira só aceita HTTPS, com uma AC de
desenvolvimento gerada fora do repositório (`docker/certs/bandeira/`, no `.gitignore`). O `openssl` roda num
contêiner; nada para instalar.

```bash
./scripts/gerar-certificados-bandeira.sh          # Linux/macOS (--force para gerar de novo)
./scripts/gerar-certificados-bandeira.ps1         # Windows (-Force para gerar de novo)
docker compose up -d --wait                       # sobe também bandeira e bandeira-postgres
curl --cacert docker/certs/bandeira/ac.crt https://localhost:8443/health
```

A API e o Worker não dependem da bandeira para subir (FR-033): com ela fora do ar, o pagamento com cartão responde
503 `servico-pagamento-indisponivel` e o resto do banco funciona.

| Variável | Onde | Para quê |
| --- | --- | --- |
| `Cartoes__Bandeira__Url` | API e Worker | base da bandeira; só `https` (no Compose, `https://bandeira:8443`) |
| `Cartoes__Bandeira__ChaveApi` | API e Worker | enviada em `X-Api-Key` |
| `Cartoes__Bandeira__CertificadoAc` | API e Worker | AC contra a qual o certificado da bandeira é validado (sem ela, o repositório do sistema) |
| `Cartoes__Bandeira__*` (tempos, circuito, intervalos) | API e Worker | resiliência e nova tentativa dos avisos; padrões em `BandeiraOptions` |
| `Cartoes__ChaveDerivacao` | API e Worker | o Worker deriva o número para registrar os cartões pendentes |
| `Autenticacao__Emissores__0__Codigo` e `__Chaves__0` | bandeira | emissores aceitos e as chaves de cada um |
| `Bandeira__ChaveImpressao` | bandeira | chave do HMAC do número (≥ 32 bytes); o número nunca é gravado |
| `ConnectionStrings__Bandeira` | bandeira | banco próprio |

Os padrões de desenvolvimento ficam no `docker-compose.yml`, como a chave JWT. Fora do Compose, guarde as do Bank com
user-secrets (a bandeira pelo SDK usa `appsettings.Development.json` e o certificado de desenvolvimento do .NET):

```bash
dotnet user-secrets set "Cartoes:Bandeira:Url" "https://localhost:8443" --project src/backend/src/Bank.Api
dotnet user-secrets set "Cartoes:Bandeira:ChaveApi" "bank-dev-only-bandeira-api-key-change-me" --project src/backend/src/Bank.Api
dotnet run --project src/bandeira/src/Bandeira.Api   # banco em localhost:5433
```

- **Testes da bandeira**: `dotnet test --solution src/bandeira/Bandeira.slnx` (Docker para o PostgreSQL do
  Testcontainers). Os exemplos de contrato em `specs/025-bandeira-externa/contracts/exemplos/` rodam dos dois lados.
- **Documentação da bandeira** (fora de `Production`): <https://localhost:8443/scalar/v1> e `/openapi/v1.json`; as
  rotas `/v1` pedem o cabeçalho `X-Api-Key`.
- **Telemetria**: a bandeira aparece no Aspire Dashboard como `bandeira`; um pagamento com cartão é um só trace do
  Bank até ela.
- **Cartões antigos**: a migration `BandeiraExterna` deixa todos os cartões pendentes; a rotina do Worker os registra
  com o consumo e as faturas em atraso que tinham.

### Cartão de crédito, cobranças, faturas e recebíveis

Definidos em [`specs/014-cartao-credito-cobrancas`](../specs/014-cartao-credito-cobrancas/spec.md) —
[contrato](../specs/014-cartao-credito-cobrancas/contracts/cartoes-cobrancas-api.md),
[evento](../specs/014-cartao-credito-cobrancas/contracts/evento-cobranca-paga.md) e
[roteiro de validação](../specs/014-cartao-credito-cobrancas/quickstart.md). Sem telas por enquanto.

- **Cartão** (`/api/v1/cartoes`, só PF): um por CPF, com a bandeira escolhida (001 Visa, 002
  Mastercard) e limite de `Cartoes:LimitePadrao`. `GET /meu/dados` devolve nome, número, validade e
  CVV ao titular, com `no-store`.
- **Chave de derivação** (obrigatória; a API não sobe sem ela, com ≥ 32 bytes): número e CVV nunca são
  gravados; são derivados de `Cartoes:ChaveDerivacao` (user-secrets no SDK;
  `CARTOES_CHAVE_DERIVACAO` no Compose). **Trocar a chave muda os dados de todos os cartões**, e os já
  emitidos passam a falhar com erro 500 ao exibir ou pagar.
- **Cobranças** (`/api/v1/cobrancas`): a PJ emite, lista e cancela; a PF paga com o próprio cartão
  (`Idempotency-Key` obrigatório). A bandeira simulada recusa com `422`: `cartao-nao-autorizado`,
  `cartao-bloqueado-fatura-vencida` ou `limite-cartao-insuficiente`. Pagar não muda saldos.
- **Faturas** (`/api/v1/faturas/{AAAA-MM}`, só PF): fecham no dia 07, vencem no dia 10 ou no próximo
  dia útil e são pagas pelo total com o saldo. Atraso: juros simples por dia
  (`Cartoes:JurosAtrasoMensalPercentual` ÷ 30).
- **Recebíveis** (`/api/v1/recebiveis`, só PJ): valor integral no 30º dia útil ou antecipado na hora
  com taxa de 2%.
- **Processamento diário** (Worker): na partida, à 00:00 de Brasília e a cada
  `ProcessamentoDiario:IntervaloSegundos` (60), só em dias úteis: lança as compras de dias anteriores,
  libera as faturas fechadas e credita os recebíveis devidos. Repetir, atrasar ou rodar em várias
  instâncias não duplica. Desligar: `ProcessamentoDiario:Habilitado=false`.
  São duas rotinas independentes (spec 021), cada uma com o próprio serviço hospedado sobre a
  `RotinaDiariaHospedada`: a de Cartões (lançar compras e liberar faturas, registrada pelo módulo) e a de recebíveis
  (liquidar, registrada pelo módulo Cobranças). Uma não chama a outra, e a falha ou a demora de uma não afeta a outra. Cada rodada com
  trabalho registra a própria conclusão no log, o próprio span `processamento diario` e a própria execução e duração.
- **Dias úteis**: `CalendarioBancario` (Domain), calculado pela Páscoa; sem cadastro de feriados.
- **Métricas**: `bank.cartoes.*`, `bank.cobrancas.*`, `bank.faturas.*`, `bank.recebiveis.*` (API) e
  `bank.processamento.*` (Worker). Cada dono emite as suas (spec 021, research R11), com os mesmos medidores
  (`Bank.Cartoes`, `Bank.Processamento`), instrumentos e tags: Cartões emite cartões, autorizações, faturas e o
  lançamento e a liberação; o módulo Cobranças emite cobranças, recebíveis e a liquidação (spec 022). O medidor
  `Bank.Cartoes` das métricas de cobranças é herança da spec 014 e não foi renomeado, para não mudar os painéis
  (spec 022, research R10); a API e o Worker exportam pelos nomes de `ModuloCartoes` e de `ModuloCobrancas`, e o
  OpenTelemetry ignora o nome repetido. Duas contagens mudaram:
  - `bank.processamento.execucoes` e `bank.processamento.duracao` têm um registro por rotina com trabalho, até dois por
    rodada;
  - `bank.cobrancas.autorizacoes` conta a decisão da bandeira no momento em que ela é tomada. Na corrida de duas
    requisições com a mesma chave, a perdedora também conta a decisão que a bandeira tomou antes de o índice desfazer
    a gravação.
- **Módulo**: cartões, bandeiras, autorizações, compras, faturas, lançamentos, pagamento de fatura e a rotina de
  lançamento e liberação são do módulo **Cartões** (`src/backend/src/Modulos/Cartoes/`; spec 021), que mapeia
  `/api/v1/cartoes` e `/api/v1/faturas`. As seis tabelas ficam no schema `cartoes`, com os triggers de imutabilidade
  em `cartoes.impedir_alteracao_de_registro_de_cartao`. Autorizações e compras guardam a cobrança como
  `ReferenciaCobranca`, sem chave estrangeira, e a cobrança guarda o código da bandeira, também sem chave.
- **Módulo Cobranças** (`src/backend/src/Modulos/Cobrancas/`; spec 022): emissão, código curto, consulta,
  cancelamento, pagamento com cartão, recebíveis, antecipação e a rotina de liquidação (`ProcessarRecebiveisDoDia`,
  `ProcessamentoRecebiveisHospedado`), com `/api/v1/cobrancas` e `/api/v1/recebiveis`. As tabelas `cobrancas` e
  `recebiveis` ficam no schema `cobrancas`, sem trigger; a única chave estrangeira é a interna
  `fk_recebiveis_cobrancas`. O módulo usa Identidade, Contas e Cartões só pelos contratos. O recebível continua sendo
  criado na mesma transação do pagamento (RN-03, FR-011): cobrança e recebível são do mesmo módulo, e criá-lo por
  evento só traria consistência eventual, sem tirar dependência entre módulos.

### Mensageria (Worker)

Definida em [`specs/010-mensageria-rabbitmq`](../specs/010-mensageria-rabbitmq/spec.md) —
[topologia e mensagens](../specs/010-mensageria-rabbitmq/contracts/topologia-e-mensagens.md),
[evento](../specs/010-mensageria-rabbitmq/contracts/evento-transferencia-concluida.md) e
[roteiro de validação](../specs/010-mensageria-rabbitmq/quickstart.md).

- **Processo**: `src/backend/src/Bank.Worker` (serviço `worker` do Compose) hospeda o
  despachante do outbox, os consumidores de notificações e o processamento diário; a API não fala com o broker. Pelo SDK:
  `dotnet run --project src/backend/src/Bank.Worker` (porta 5081), com a API já tendo aplicado
  as migrations.
- **Publicação**: a cada 1 s o despachante reserva até 50 eventos pendentes de `mensageria.outbox_eventos`
  (`FOR UPDATE SKIP LOCKED`), publica em `banco.eventos.topic` com `mandatory` e confirmação do
  broker e só então preenche `publicado_em`. Com o broker fora do ar, as transferências seguem
  concluindo e os eventos esperam no outbox.
- **Consumo**: `notificacoes.transferencias.fila` e `notificacoes.cobrancas.fila` (spec 014, com as
  próprias filas de espera e DLQ); cada evento é registrado em
  `mensageria.eventos_processados` na mesma transação da notificação, então entregas duplicadas são
  descartadas. O módulo Notificações declara as duas filas em `AssinaturasNotificacoes` (spec 024), e um único
  `ConsumidoresDeEventos` roda um consumidor por assinatura: a leitura e o efeito são do manipulador do módulo, e a
  transação é a `IUnidadeDeTrabalho` compartilhada (ver o Shared Kernel, acima). Os logs do consumo têm a categoria
  `ConsumidoresDeEventos`; o consumidor aparece no campo `Consumidor` e no span `<fila> process`.
- **Notificações** ([spec 011](../specs/011-notificacoes-auditoria/spec.md),
  [contrato](../specs/011-notificacoes-auditoria/contracts/notificacoes-auditoria.md)): cada
  transferência gera duas linhas em `notificacoes.notificacoes_auditoria`, o comprovante de envio (pagador) e
  o aviso de crédito (recebedor), no canal `simulado` (não há envio real), além de um log
  estruturado sem nomes. Para consultar:

  ```sql
  SELECT tipo, usuario_destino_id, mensagem, criado_em
  FROM notificacoes.notificacoes_auditoria ORDER BY criado_em DESC, tipo LIMIT 10;
  ```
- **Módulo Notificações** (`src/backend/src/Modulos/Notificacoes/`; spec 023): notificação de auditoria, os casos de
  uso de transferência concluída e cobrança paga, a verificação dos destinatários em Identidade, as métricas
  (medidor `Bank.Notificacoes`, exportado pelo Worker pelo nome de `ModuloNotificacoes`), os leitores dos dois eventos
  e os manipuladores. Sem rotas. A tabela fica no schema `notificacoes`, sem chave estrangeira; o registro dos eventos
  processados fica no bloco de mensageria, em `mensageria.eventos_processados`.
- **Falhas**: 3 novas tentativas pelas filas `notificacoes.transferencias.espera.{1000,2000,4000}`;
  depois, ou se a mensagem for inválida, ela vai para `notificacoes.transferencias.dlq` com os
  headers `x-tentativas`, `x-motivo`, `x-ultimo-erro` e `x-falhou-em`.
- **Reprocessar a DLQ**: na interface de gestão (<http://localhost:15672>), Queues →
  `notificacoes.transferencias.dlq` → *Get messages* para inspecionar e *Move messages* para
  `notificacoes.transferencias.fila` depois de corrigir a causa. A contagem de tentativas
  recomeça e `x-reprocessamentos` é incrementado.
- **Trace ponta a ponta**: no Aspire Dashboard, o trace do `POST /api/v1/transferencias` mostra
  `banco.eventos.topic publish` e `notificacoes.transferencias.fila process` (serviço
  `bank-worker`), mesmo quando a publicação acontece depois (o contexto W3C fica no outbox).
- **Configuração** (seção `Mensageria`): `Host`, `Porta`, `VirtualHost`, `Usuario`, `Senha`,
  `IntervalosNovaTentativaMs`, `Prefetch`, `IntervaloDespachoMs`, `TamanhoLoteDespacho` e
  `TimeoutConfirmacaoMs`. No Compose, vêm das variáveis `RABBITMQ_*` do `.env`.
- **Deploy da versão da spec 024** (converte o banco): pare o Worker, suba a API (que migra) e só então suba o Worker
  novo. Fora dessa ordem, um Worker novo num banco não convertido (ou um antigo num banco convertido) falha nas
  consultas do outbox; as sessões do despachante e dos consumidores se reabrem com espera crescente, os eventos ficam no
  outbox e as mensagens na fila, e o Worker se recupera sozinho quando banco e código coincidem.

## Frontend

Aplicação React + TypeScript em `src/frontend/`, definida em
[`specs/004-frontend-base`](../specs/004-frontend-base/spec.md) —
[contrato](../specs/004-frontend-base/contracts/frontend.md) e
[roteiro de validação](../specs/004-frontend-base/quickstart.md). Telas de login, cadastro
PF/PJ, início e perfil, em desktop e mobile, seguindo o [protótipo](design/prototipo.md);
transferência, comprovante e extrato vêm da [spec 007](#transferências-comprovante-e-extrato-frontend).

**Pré-requisito:** Node.js 26.13.0 (`src/frontend/.nvmrc`). Para só usar o frontend, basta o
Compose: <http://localhost:3000>.

```bash
cd src/frontend
npm ci

# desenvolvimento: http://localhost:5173, com /api → API pelo SDK (5080) e /otlp → coletor (4318)
npm run dev
# usando a API do Compose em vez do SDK:
BANK_API_URL=http://localhost:8080 npm run dev

# qualidade
npm run lint && npm run typecheck && npm test && npm run build

# ponta a ponta (desktop e mobile, API real): Compose no ar com os prazos curtos da sessão
# (na raiz: docker compose --env-file .env.e2e.example up -d --build --wait)
npx playwright install chromium   # uma vez
npm run e2e                        # contra http://localhost:3000 (E2E_BASE_URL muda o alvo)

# tipos da API a partir do OpenAPI (API no ar; BANK_API_URL muda a origem)
npm run api:tipos
```

- A API e o coletor são acessados pela mesma origem: o proxy do Vite (desenvolvimento) e o
  nginx (Compose) encaminham `/api` e `/otlp`. A API não tem CORS.
- **Sessão** ([spec 016](../specs/016-sessao-refresh-token/spec.md)): o token de acesso (5 min) fica só em
  memória; a credencial de renovação vai no cookie `bank_renovacao` (`HttpOnly; Secure; SameSite=Strict`,
  só em `/api/v1/autenticacao`), e o banco guarda apenas o SHA-256 dela. Um 401 renova a sessão e repete a
  chamada uma vez; recarregar a página renova antes de mostrar a tela. A sessão vale para todas as abas,
  vence após 15 min sem renovação ou 8 h após o login, e "Sair" a revoga no servidor. O aviso "Sua sessão
  vai expirar" aparece 60 s antes (ou na metade do prazo, se ele for menor que 2 min).
- **Prazos da sessão** (`.env`): `JWT_EXPIRACAO_SEGUNDOS`, `SESSAO_INATIVIDADE_SEGUNDOS`,
  `SESSAO_TOLERANCIA_REUSO_SEGUNDOS` e `SESSAO_LIMITE_ABSOLUTO_HORAS`. Para ver a renovação e o aviso sem
  esperar, e para rodar o e2e, use os valores de `.env.e2e.example` (token de 10 s, inatividade de 25 s,
  tolerância de 5 s), os mesmos do CI. O Worker remove as sessões encerradas há mais de 7 dias.
- No Compose a telemetria do navegador está ligada: o frontend aparece no Aspire Dashboard
  como `bank-frontend`, no mesmo trace das chamadas à `bank-api`. Em produção ela vem
  desligada (`VITE_TELEMETRIA_HABILITADA`).
- Métricas no Aspire Dashboard (<http://localhost:18888/metrics>): a tela abre sem recurso
  selecionado — escolha `bank-api` (meter `Bank.Usuarios`: cadastros e logins) ou
  `bank-frontend` (carregamento e navegações).
- Depois de alterar o frontend, reconstrua a imagem: `docker compose up -d --build frontend`.

### Transferências, comprovante e extrato (frontend)

Definidos em [`specs/007-frontend-transferencias`](../specs/007-frontend-transferencias/spec.md) —
[contrato do frontend v1.1.0](../specs/007-frontend-transferencias/contracts/frontend.md) e
[roteiro de validação](../specs/007-frontend-transferencias/quickstart.md).

| Rota | Tela |
| --- | --- |
| `/transferir` | Etapa Dados (só PF; PJ vê "Indisponível para Pessoa Jurídica") |
| `/transferir/confirmar` | Confirmação e envio |
| `/transferencias/:id` | Comprovante |
| `/extrato?direcao=entradas\|saidas&pagina=N` | Extrato (PF e PJ) |

- **Chave de idempotência**: gerada no navegador ao chegar à confirmação e guardada com a
  transferência em andamento em `sessionStorage` (`bank.transferencia`). Reenvios dos mesmos dados
  (duplo clique, falha de rede, recarregar, voltar do navegador) usam a mesma chave; mudar
  destinatário, valor ou descrição gera outra. Os comprovantes recebidos na aba ficam em
  `bank.comprovantes`; tudo é apagado ao sair ou quando a sessão expira.
- **Limites** (spec 009, frontend v1.2.0): a etapa Dados lê `GET /limites` e mostra
  "Limite agora: R$ …" na dica do valor; acima dele, "Continuar" não avança e mostra o aviso
  "Limite excedido" (o mesmo da recusa da API na confirmação).
- **Dinheiro em centavos**: valores digitados e saldos são convertidos para centavos inteiros
  (`src/formatacao/valor.ts`); nenhuma conta de dinheiro usa ponto flutuante.
- **Comprovante depois**: todo lançamento de transferência do extrato e do início leva ao
  comprovante, carregado pela consulta `GET /api/v1/transferencias/{id}` (spec 008) quando não
  está guardado na aba — para pagador e recebedor, em qualquer sessão.
- **Saldo para testar**: toda PF começa com R$ 10,00 de demonstração. Para ter mais, crie outras
  PF e transfira os R$ 10,00 delas para a conta de teste. Os testes ponta a ponta fazem o mesmo
  pela API (`acumularSaldo` e `criarLancamentos` em `src/frontend/e2e/apoio.ts`), sem acessar o
  banco.

### Dados da conta e nome One Bank (frontend)

Definidos em [`specs/013-frontend-dados-bancarios`](../specs/013-frontend-dados-bancarios/spec.md) —
[contrato do frontend v1.3.0](../specs/013-frontend-dados-bancarios/contracts/frontend.md) e
[roteiro de validação](../specs/013-frontend-dados-bancarios/quickstart.md).

- O início (PF e PJ) mostra o cartão "Dados da conta" com o `contaBancaria` de
  `GET /api/v1/carteiras/minha`, sempre como texto, e copia só os dados bancários. Para ver uma
  **conta poupança**, use o script `criar-conta-poupanca.sql` descrito acima.
- O nome do banco na interface vem de `NOME_BANCO` (`src/marca.ts`); `src/marca.test.ts` falha se
  o nome antigo voltar. O nome ao lado do código do banco vem da API.
- Agência e conta nunca vão para a telemetria do navegador.

## Fluxo de desenvolvimento (SDD)

1. Crie a branch da spec a partir de `main` atualizada, com o mesmo nome da pasta da
   spec: `NNN-nome-curto` (ex.: `002-setup-api`).
2. Especifique: `/speckit-specify` (e `/speckit-clarify` se houver ambiguidades).
3. Planeje: `/speckit-plan` — o plano passa pelo *Constitution Check*, que inclui o
   impacto em [`docs/arquitetura.md`](arquitetura.md).
4. Gere as tarefas: `/speckit-tasks` (opcional: `/speckit-analyze` para checar
   consistência entre spec, plano e tarefas).
5. Implemente: `/speckit-implement`. Se a spec muda containers, módulos, contratos entre
   módulos, rotas, eventos, filas ou rotinas em segundo plano, os diagramas e as tabelas de
   `docs/arquitetura.md` são atualizados no mesmo PR (Princípio VIII).
6. Abra o PR para `main` referenciando a issue (`Closes #N`). O merge é feito
   por merge commit (sem squash), preservando o histórico da branch.

Mudanças sem spec (emendas da constituição, documentação, CI, manutenção) usam a
branch `<tipo>/<issue>-nome-curto`, por exemplo `docs/1-constituicao`.

### Commits

[Conventional Commits](https://www.conventionalcommits.org/):
`tipo(escopo): descrição`, com `tipo` em `feat`, `fix`, `docs`, `test`, `refactor`,
`build`, `ci` ou `chore`.

## Cartão, cobranças, faturas e recebíveis no frontend (spec 015)

- **Rotas:** PF em `/cartao`, `/cartao/faturas` e `/cartao/faturas/AAAA-MM`; PJ em `/cobrancas`, `/cobrancas/nova` e
  `/cobrancas/recebiveis`; a cobrança, para todos, em `/c/XXXX-XXXX`.
- **Código curto:** gerado pela API; a migration `AdicionarCodigoCobranca` preenche as cobranças antigas.
- **Dados do cartão:** só em memória. `bank.operacoes` guarda apenas chaves de idempotência.
- **e2e de faturas:** `prepararFatura` (`e2e/apoioCartao.ts`) antedata a fatura por `docker compose exec postgres psql`;
  precisa do Compose da raiz em execução.

## Notificações no frontend (spec 029)

- **Rotas:** `/notificacoes` (histórico de 90 dias, filtro `?situacao=nao-lidas` e `?pagina=N`) e
  `/cobrancas/id/{cobrancaId}`, que abre a cobrança da notificação e troca o endereço por `/c/XXXX-XXXX` sem ficar no
  histórico.
- **Sino:** no topo do menu lateral (desktop) e numa barra superior (celular), nas páginas com `Layout`; consulta a
  contagem ao montar e a cada 30 s com a aba visível. O painel mostra as 5 mais recentes e é consultado a cada
  abertura.
- **Destinos:** `notificacoes/destino.ts` monta o link pelo recurso (transferência, cobrança ou fatura com competência e
  sequência); recurso desconhecido só marca como lida.
- **Telemetria:** a contagem do sino não gera span de `fetch` no navegador (`urlsIgnoradasNoFetch`).
- **e2e:** a geração das notificações é assíncrona; `esperarNotificacoes` (`e2e/apoio.ts`) espera pela API antes de
  abrir a tela. Capturas de `docs/design/telas/*-2[1-4]-*` com
  `CAPTURAR_TELAS=1 npx playwright test e2e/telasNotificacoes.spec.ts --project=desktop`.

## Cobranças recebidas (spec 030)

- **Rotas:** `/cobrancas/recebidas` (PF; `?situacao=pendentes|pagas|recusadas|canceladas|expiradas` e `?pagina=N`). A PF
  aprova ou recusa em `/c/XXXX-XXXX`; a PJ envia para uma pessoa em `/cobrancas/nova`.
- **API:** `GET /api/v1/cobrancas/recebidas`, `POST /api/v1/cobrancas/{id}/recusar` e `prazoDias` (1 a 30, padrão 7) na
  emissão. Contrato em [bank-api.md](../specs/030-cobrancas-recebidas/contracts/bank-api.md).
- **Prazo:** `valida_ate` é o último dia, em Brasília. A partir do dia seguinte a API já responde `Expirada`; a rotina
  `ExpiracaoCobrancasHospedada` do Worker grava a situação, todos os dias, e publica `cobranca.expirada`. Usa a mesma
  seção `ProcessamentoDiario`.
- **Eventos:** `cobranca.recusada`, `cobranca.expirada` e `cobranca.cancelada` (v1), cada um com a própria fila em
  Notificações. Formatos em [eventos.md](../specs/030-cobrancas-recebidas/contracts/eventos.md).
- **Métricas:** `bank.cobrancas.recusadas` (API), `bank.cobrancas.expiradas` (Worker) e `bank.processamento.falhas` com
  `etapa=expiracao`.
- **e2e:** `expirarCobranca` (`e2e/apoioCartao.ts`) antedata o prazo pelo `psql` do Compose. Capturas
  `docs/design/telas/*-2[5-8]-*` com
  `CAPTURAR_TELAS=1 npx playwright test e2e/telasCobrancasRecebidas.spec.ts --project=desktop`.

## Navegação das faturas (spec 031)

- **Caminho único:** a fatura só é aberta pela lista (`/cartao/faturas`). O cartão, o aviso do início e a notificação
  de fatura levam à lista, por `enderecoLista` (`src/paginas/faturas/faturaAtual.ts`).
  `src/paginas/faturas/caminhoUnico.test.ts` falha se outro arquivo montar um link para o detalhe.
- **Destaque:** `/cartao/faturas?destaque=AAAA-MM[&sequencia=N]`. A fatura indicada é lida por
  `GET /api/v1/faturas/{competencia}` e aparece no topo em qualquer página, sem repetir na lista. Se for inválida ou
  inexistente, vale a atual, sem mensagem.
- **Fatura atual:** a de `periodo = 'atual'` com a maior sequência, lida de `GET /api/v1/faturas?tamanhoPagina=100`
  (com as páginas seguintes, se preciso). `useFaturaAtual()` serve ao cartão e à lista. A API não mudou.
- **Voltar:** os itens da lista gravam a origem em `location.state.lista`. A fatura volta para a mesma página e o mesmo
  destaque; no endereço direto, para `/cartao/faturas`. A trilha (`design/componentes/Trilha.tsx`) usa o mesmo destino.
- **e2e:** o e2e de estorno precisa dos prazos de sessão do CI. Para rodá-lo localmente:
  `JWT_EXPIRACAO_SEGUNDOS=10 SESSAO_INATIVIDADE_SEGUNDOS=25 SESSAO_TOLERANCIA_REUSO_SEGUNDOS=5 docker compose up -d --wait`.
  Capturas `docs/design/telas/*-{11,14,15,16,29}-*` com
  `CAPTURAR_TELAS=1 npx playwright test e2e/telasFaturas.spec.ts --project=desktop`.
