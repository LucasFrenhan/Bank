# Quickstart: validar o módulo Transferências

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Roteiro para provar, no fim da implementação, que a extração não mudou o comportamento. Os
comandos partem de `src/backend`, exceto quando indicado.

## Pré-requisitos

- .NET 10 SDK, Docker (Testcontainers e Compose) e Node (e2e e tipos do frontend).
- Uma cópia da `main` anterior ao PR, para as comparações: `git worktree add ../bank-main main`.

## 1. Build e suíte completa (SC-001, SC-003, SC-005)

```bash
dotnet build Bank.slnx -warnaserror
dotnet test Bank.slnx
```

Esperado: tudo verde.

- `FronteirasTests` passa com `ExcecoesConhecidas.Todas` vazia, agora com o assembly de
  Transferências carregado.
- `ConcorrenciaTransferenciaTests`, `ConcorrenciaLimiteTests`, `IdempotenciaTransferenciaTests`,
  `AtomicidadeMovimentacaoTests` e `LimiteDiarioTests` passam sem mudança de asserção (critério de
  aceite da #64).
- Nenhum tipo do núcleo antigo ou dos hosts cita `Bank.Modulos.Transferencias` fora de
  `.Contratos` e de `ModuloTransferencias`:

```bash
grep -rn "Bank.Modulos.Transferencias\." src --include=*.cs | grep -v "Modulos/Transferencias/" | grep -v "\.Contratos"
# esperado: só os RegistroModulos e o TelemetryExtensions (ModuloTransferencias)
```

## 2. Evento e outbox (RN-03)

- `ContratoEventosTests`: o JSON do `TransferenciaConcluidaV1` é igual, byte a byte, ao de referência.
- `SaidaDeEventosTests`: o evento só aparece em `outbox_eventos` depois da confirmação e some no
  `DesfazerAsync`, com `trace_parent` preenchido.
- `PublicacaoOutboxTests`: um evento pendente, gravado com o payload anterior à mudança, é publicado
  e consumido (notificação do pagador e do recebedor, uma vez cada).
- `TopologiaTests` e `NotificacoesAuditoriaTests`: mesmas filas e mesmo efeito.

## 3. Modelo e migrations (SC-004, SC-006)

```bash
dotnet ef migrations has-pending-model-changes --project src/Bank.Infrastructure --startup-project src/Bank.Api --context BankDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project src/Bank.Api --context IdentidadeDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Contas/Bank.Modulos.Contas --startup-project src/Bank.Api --context ContasDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Transferencias/Bank.Modulos.Transferencias --startup-project src/Bank.Api --context TransferenciasDbContext
```

Esperado: nenhuma mudança pendente nos quatro contextos.

**Banco populado**:

1. Suba o Compose da `main`.
2. Cadastre usuários PF e PJ e faça algumas transferências, inclusive uma com descrição.
3. Guarde `SELECT id, chave_idempotencia, valor FROM transferencias ORDER BY id` e uma das chaves
   usadas.
4. Suba a branch sobre o mesmo volume e confira:

```sql
SELECT table_schema FROM information_schema.tables WHERE table_name = 'transferencias';  -- transferencias

SELECT id, chave_idempotencia, valor FROM transferencias.transferencias ORDER BY id;     -- igual ao passo 3

-- nenhuma FK atravessando schemas
SELECT conname FROM pg_constraint c
JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
WHERE c.contype = 'f' AND no.nspname <> nd.nspname;                                       -- zero linhas

SELECT tgname, p.proname, n.nspname FROM pg_trigger t
JOIN pg_proc p ON p.oid = t.tgfoid JOIN pg_namespace n ON n.oid = p.pronamespace
WHERE NOT t.tgisinternal AND tgname LIKE '%imutavel';
-- tg_transferencias_imutavel → transferencias.impedir_alteracao_de_transferencia
-- os três de Cartões → public.impedir_alteracao_de_registro_imutavel

SELECT * FROM transferencias."__EFMigrationsHistory";   -- LinhaDeBase, MoverParaSchemaTransferencias
```

Ainda no banco populado:

- `UPDATE transferencias.transferencias SET descricao = 'x'` falha com "Registro imutável".
- Um `POST /api/v1/transferencias` com a chave guardada no passo 3 (mesmo destinatário e valor)
  devolve 200 com o comprovante original.
- `MigracaoTransferenciasTests` automatiza o mesmo roteiro.

## 4. Contrato HTTP (SC-002)

Com a API de cada árvore no ar (`dotnet run --project src/Bank.Api`):

```bash
curl -s localhost:5080/openapi/v1.json | jq -S '.tags |= sort_by(.name)' > /tmp/openapi-branch.json
# na árvore da main, mesmo comando para /tmp/openapi-main.json
diff /tmp/openapi-main.json /tmp/openapi-branch.json        # vazio
```

Frontend (a partir da raiz):

```bash
npm --prefix src/frontend run api:tipos
git diff --stat src/frontend/src/api/schema.d.ts
```

Esperado: no máximo, a posição dos blocos de `/api/v1/transferencias` muda (endpoints mapeados pelo
módulo). O conteúdo de todos os blocos é idêntico. `ContratoHttpTransferenciasTests` automatiza a
comparação.

Métricas: com a API no ar, uma transferência, uma recusa por limite e um reenvio aparecem no
medidor `Bank.Transferencias` com os mesmos instrumentos e tags de antes.

## 5. Ponta a ponta

```bash
JWT_EXPIRACAO_SEGUNDOS=10 SESSAO_INATIVIDADE_SEGUNDOS=25 SESSAO_TOLERANCIA_REUSO_SEGUNDOS=5 \
  docker compose up -d --build --wait --wait-timeout 300
npm --prefix src/frontend run e2e
```

Esperado: e2e verde, com o mesmo resultado da spec 019 (transferência, comprovante, extrato,
limites, cobrança e notificações).

## 6. Registro na #67 (SC-007)

Comentário na issue #67 com:

- schema `transferencias`;
- tabela `transferencias`, trigger `tg_transferencias_imutavel` e função nova movidos;
- linha de base vazia e `MoverParaSchemaTransferencias`, com histórico em
  `transferencias.__EFMigrationsHistory`;
- `RemoverTransferenciasDoNucleo` (editada, sem `DropTable`) no núcleo antigo;
- nenhuma FK removida nesta spec (as de carteira e usuário saíram nas specs 019 e 018);
- o que ficou no `BankDbContext` (cartões, faturas, cobranças, recebíveis, notificações, outbox e
  eventos processados).
