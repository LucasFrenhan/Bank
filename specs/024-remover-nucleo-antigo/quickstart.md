# Quickstart: validação da remoção do núcleo antigo

**Feature**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Comandos a partir de `src/backend`, salvo indicação. Pré-requisitos: .NET 10 SDK, Docker
(Testcontainers e Compose) e Node para o e2e.

## 1. Build e suíte

```powershell
dotnet build Bank.slnx -warnaserror
dotnet test Bank.slnx
```

Esperado: tudo verde, sem asserção de comportamento alterada (SC-001). Em destaque:

- cadastro: `RegistrarTests`, `AtomicidadeCadastroTests`, `CadastroConcorrenteTests`,
  `DadosBancariosCadastroTests` e `RegistrarUsuarioTests`;
- mensageria: `ConsumoIdempotenteTests`, `NovaTentativaEDlqTests`, `TopologiaTests`,
  `BrokerIndisponivelTests`, `RastreamentoMensageriaTests`, `DadosSensiveisMensageriaTests`,
  `EventoPendenteOutboxTests`, `PublicacaoOutboxTests` e `SaidaDeEventosTests`;
- atomicidade: `AtomicidadeMovimentacaoTests`, `PagamentoCobrancaTests` e `PagamentoFaturaTests`;
- `MigracaoBancoTests` (FR-020a);
- `OpenApiTests` e os `ContratoHttp*Tests`.

## 2. Núcleo antigo removido (SC-002)

A partir da raiz do repositório:

```powershell
git grep -nE "Bank\.(Domain|Application|Infrastructure)\b|BankDbContext|DomainAssemblyMarker" -- . ":!specs" ":!.vs"
Test-Path src/backend/src/Bank.Domain, src/backend/src/Bank.Application, src/backend/src/Bank.Infrastructure
```

Esperado: nenhuma ocorrência fora de `specs/` e os três `False`.

## 3. Fronteiras (SC-003)

```powershell
dotnet test tests/Bank.ArchitectureTests
```

Esperado: verde, com `ExcecoesConhecidas.Todas` vazia. `DeteccaoRegrasTests` detecta as duas
iscas novas (módulo → mensageria e mensageria → módulo).

## 4. Migração (SC-004, SC-005)

Coberta por `MigracaoBancoTests`. Conferência manual opcional com o Compose:

```powershell
# banco na main: suba a main anterior, crie dados e pare a API e o Worker
git switch main; docker compose up -d --build; <cadastrar, transferir, pagar cobrança>; docker compose stop api worker
# esta branch sobre o mesmo volume, na sequência de deploy (research R15): API primeiro, Worker depois
git switch 024-remover-nucleo-antigo; docker compose up -d --build api; <esperar a API ficar saudável>; docker compose up -d --build worker
docker compose exec postgres psql -U bank -d bank -c "\dt public.*" -c "\df public.*" -c "\dt mensageria.*"
```

Esperado:

- `public` sem tabelas nem funções;
- `mensageria` com `outbox_eventos`, `eventos_processados` e `__EFMigrationsHistory`;
- os dados criados continuam visíveis pela API;
- reiniciar a API não aplica nada (log sem migrations).

Fora da sequência (R15): subir o Worker novo antes da API. O Worker registra falhas de sessão do
despachante (tabela `mensageria.outbox_eventos` inexistente) e se recupera sozinho depois que a API
migra, publicando os eventos pendentes. Durante a janela, o despachante reabre a sessão a cada ~16 ms
(espera zerada porque a conexão com o broker chega a abrir; research R15, resultado da T058).

Para não tocar o banco local, use um projeto e tags próprios:
`docker compose -p <projeto> -f docker-compose.yml -f <override com image: <projeto>/api:<tag>, ...>`. O nome
`bank` é fixo no `docker-compose.yml`, e as imagens `bank/*:local` são compartilhadas entre projetos.

## 5. Banco desatualizado (FR-014)

Coberto por `MigracaoBancoTests.BancoDesatualizado_FalhaSemMigrar`. Esperado: a API não parte; a
mensagem lista cada contexto e o estado; o banco fica igual.

## 6. Worker e topologia (SC-006)

```powershell
docker compose up -d --build
docker compose exec rabbitmq rabbitmqctl -p bank list_queues name arguments
docker compose exec rabbitmq rabbitmqctl -p bank list_bindings source_name destination_name routing_key
docker compose exec worker wget -qO- localhost:8080/health/pronto   # o Worker não publica porta
```

Esperado: as mesmas filas, filas de espera, DLQs, argumentos e bindings da `main`;
`notificacoes-transferencias` e `notificacoes-cobrancas` inscritos.

Uma transferência gera o par de notificações em `notificacoes.notificacoes_auditoria` e o evento
publicado em `mensageria.outbox_eventos`.

## 7. E2E

A partir de `src/frontend`:

```powershell
npx playwright test   # num projeto do Compose que não seja "bank": $env:COMPOSE_PROJECT_NAME="<projeto>"
```

Esperado: verde. O cadastro, o login e a transferência passam pela API sem o núcleo antigo.

## 8. Documentação e #67 (FR-016, FR-019, FR-022, SC-008)

- PR da emenda da constituição (1.4.0) mesclado antes deste PR.
- `docs/desenvolvimento.md` sem núcleo antigo; `docs/extracao-de-modulo.md` existe.
- Comentário de fechamento na #67 (research R14); checkboxes da #67 e da #58 marcados.
