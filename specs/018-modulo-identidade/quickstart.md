# Quickstart: validar o módulo Identidade

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md)

Roteiro para provar, no fim da implementação, que a extração não mudou o comportamento. Os
comandos partem de `src/backend`, exceto quando indicado.

## Pré-requisitos

- .NET 10 SDK, Docker (Testcontainers e Compose) e Node (e2e e tipos do frontend).
- Uma cópia da `main` anterior ao PR para as comparações: `git worktree add ../bank-main main`.

## 1. Build e suíte completa (SC-001, SC-003)

```bash
dotnet build Bank.slnx -warnaserror
dotnet test Bank.slnx
```

Esperado: tudo verde. `FronteirasTests` passa com `ExcecoesConhecidas.Todas` vazia, e
`DeteccaoRegrasTests` inclui os casos novos de `Bank.SharedKernel.Web`.

## 2. Modelo e migrations (SC-005, SC-006)

```bash
dotnet ef migrations has-pending-model-changes --project src/Bank.Infrastructure --startup-project src/Bank.Api --context BankDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project src/Bank.Api --context IdentidadeDbContext
```

Esperado: nenhuma mudança pendente nos dois contextos.

Banco populado: suba o Compose da `main`, cadastre usuários PF e PJ, faça login, solicite
cartão, emita e pague uma cobrança e antecipe um recebível. Depois suba a branch sobre o mesmo
volume e confira:

```sql
-- tabelas no schema certo, com as linhas preservadas
SELECT table_schema, table_name FROM information_schema.tables
WHERE table_name IN ('usuarios', 'sessoes', 'credenciais_renovacao');           -- todas em identidade

-- nenhuma FK atravessando schemas
SELECT conname FROM pg_constraint c
JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
WHERE c.contype = 'f' AND no.nspname <> nd.nspname;                               -- zero linhas

SELECT * FROM identidade."__EFMigrationsHistory";                                -- LinhaDeBase, MoverParaSchemaIdentidade
```

O teste de integração da migração (research R14) automatiza o mesmo roteiro com contagens antes e
depois.

## 3. Contrato HTTP (SC-002)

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

Esperado: só a posição do bloco `/api/v1/usuarios/me` muda (research R9). O conteúdo de todos os
blocos é idêntico.

## 4. Token (SC-002)

Faça login nas duas árvores com o mesmo usuário e decodifique o payload do `tokenAcesso`:

```bash
echo "$TOKEN" | cut -d. -f2 | base64 -d 2>/dev/null | jq 'keys'
# ["aud","carteira_id","email","exp","iat","iss","jti","nbf","sid","sub","tipo_conta"]
```

Esperado: as mesmas chaves; `sub`, `email`, `tipo_conta` e `carteira_id` com os mesmos valores. O
teste de integração de claims cobre o mesmo ponto.

## 5. Atomicidade do cadastro (SC-004)

`AtomicidadeCadastroTests` (falha forçada no INSERT de `carteiras`, depois do de
`identidade.usuarios`) e os testes novos da unidade genérica com dois contextos: nenhum usuário
sem carteira nem carteira sem usuário.

## 6. Ponta a ponta

```bash
docker compose up -d --build
npm --prefix src/frontend run e2e
```

Esperado: e2e verde (cadastro, login, renovação, saída, transferência, cartão e cobrança). No
Worker, o log da limpeza de sessões continua aparecendo.

## 7. Registro na #67 (SC-007)

Comentário na issue #67 com:

- schema `identidade`;
- tabelas movidas;
- linha de base vazia e a migration de movimentação do módulo;
- FKs removidas (7) pela migration do núcleo;
- o que ficou no `BankDbContext`.
