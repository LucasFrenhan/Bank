# Quickstart: validar o módulo Contas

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

- `FronteirasTests` passa com `ExcecoesConhecidas.Todas` vazia.
- `MovimentacaoContasTests` e os testes de concorrência e de atomicidade de transferência, fatura e
  antecipação passam sem mudança de asserção.

## 2. Fases da origem do lançamento (SC-006)

`MigracaoOrigemLancamentoTests` aplica as migrations uma a uma sobre um banco com lançamentos dos
cinco tipos. Em cada fase, confere a origem, as linhas, os saldos, o extrato e o trigger
(research R2, R15). No histórico, há um commit por fase:

```bash
git log --oneline main.. -- src/backend/src/Bank.Infrastructure/Persistencia/Migrations
```

## 3. Modelo e migrations (SC-004, SC-006)

```bash
dotnet ef migrations has-pending-model-changes --project src/Bank.Infrastructure --startup-project src/Bank.Api --context BankDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project src/Bank.Api --context IdentidadeDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Contas/Bank.Modulos.Contas --startup-project src/Bank.Api --context ContasDbContext
```

Esperado: nenhuma mudança pendente nos três contextos.

**Banco populado**:

1. Suba o Compose da `main`.
2. Cadastre usuários PF e PJ, transfira, solicite cartão, emita e pague uma cobrança, pague uma
   fatura e antecipe um recebível.
3. Guarde o resultado de `SELECT carteira_id, sum(CASE direcao WHEN 'Entrada' THEN valor ELSE -valor
   END) FROM lancamentos GROUP BY 1` e de `SELECT last_value FROM seq_numero_conta_one_bank`.
4. Suba a branch sobre o mesmo volume e confira:

```sql
SELECT table_schema, table_name FROM information_schema.tables
WHERE table_name IN ('carteiras', 'lancamentos', 'bancos', 'contas_externas');   -- todas em contas

SELECT last_value FROM contas.seq_numero_conta_one_bank;                         -- o mesmo de antes

SELECT count(*) FROM contas.lancamentos
WHERE (tipo = 'Abertura') <> (origem_id IS NULL);                                -- zero

-- nenhuma FK atravessando schemas
SELECT conname FROM pg_constraint c
JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
WHERE c.contype = 'f' AND no.nspname <> nd.nspname;                               -- zero linhas

SELECT * FROM contas."__EFMigrationsHistory";                                    -- LinhaDeBase, MoverParaSchemaContas
```

Ainda no banco populado:

- Os saldos por carteira batem com os guardados no passo 3.
- `UPDATE contas.lancamentos SET valor = valor` falha com "Registro imutável".
- `MigracaoContasTests` automatiza o mesmo roteiro.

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

Esperado: no máximo, a posição do bloco `/api/v1/carteiras/minha` muda (endpoint mapeado pelo
módulo). O conteúdo de todos os blocos é idêntico.

## 5. Ponta a ponta

```bash
JWT_EXPIRACAO_SEGUNDOS=10 SESSAO_INATIVIDADE_SEGUNDOS=25 SESSAO_TOLERANCIA_REUSO_SEGUNDOS=5 \
  docker compose up -d --build --wait --wait-timeout 300
npm --prefix src/frontend run e2e
```

Os prazos curtos de sessão são os do CI e do `.env.e2e.example`. Com os prazos padrão, os testes
de sessão falham por ambiente, como aconteceu na spec 018.

Esperado: e2e verde (cadastro, carteira, extrato, transferência, cartão, fatura, cobrança e
recebível). O resultado tem que ser o mesmo da spec 018 (119 testes passam e 13 são pulados). No
Worker, a liquidação de recebíveis do processamento diário continua aparecendo no log.

## 6. Registro na #67 (SC-007)

Comentário na issue #67 com:

- schema `contas`;
- tabelas, sequência e funções movidas;
- linha de base vazia e a migration de movimentação do módulo;
- as quatro fases da origem do lançamento (migrations do núcleo antigo);
- as 4 FKs para `carteiras` e as 3 de `lancamentos` removidas;
- o que ficou no `BankDbContext`.
