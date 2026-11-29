# Quickstart: validar o módulo Cartões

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

- `FronteirasTests` passa com `ExcecoesConhecidas.Todas` vazia, com o assembly de Cartões carregado.
- `ConcorrenciaPagamentoTests`, `ProcessamentoDiarioTests`, `VolumeProcessamentoTests`, `FaturasTests`,
  `RestricoesCartoesTests`, `SegurancaCartoesTests`, `DadosSensiveisCartaoTests` e
  `AtomicidadeMovimentacaoTests` passam sem mudança de asserção.
- Nenhum tipo do núcleo antigo ou dos hosts cita `Bank.Modulos.Cartoes` fora de `.Contratos` e de
  `ModuloCartoes`:

```bash
grep -rn "Bank.Modulos.Cartoes\." src --include=*.cs | grep -v "Modulos/Cartoes/" | grep -v "\.Contratos"
# esperado: só os RegistroModulos e a telemetria da API e do Worker (ModuloCartoes)
```

- O núcleo antigo não cita mais `Bank.Domain.Cartoes`, `ICartaoRepositorio`, `IFaturaRepositorio` nem
  `IDadosCartao`:

```bash
grep -rnE "Domain\.Cartoes|ICartaoRepositorio|IFaturaRepositorio|IDadosCartao" src --include=*.cs | grep -v "Modulos/Cartoes/"
# esperado: nenhuma linha
```

## 2. Pagamento de cobrança pelo contrato (US2)

- `PagarCobrancaTests` (dublê de `IPagamentosCartoes`) e `PagamentosCartoesTests` cobrem aprovação,
  cada motivo de recusa, validação acumulada, reenvio igual e divergente e a chave duplicada na
  confirmação.
- `ConcorrenciaPagamentoTests`: duas requisições simultâneas com a mesma chave consomem o limite uma
  vez e criam uma compra.
- `DadosSensiveisCartaoTests`: `bank.cobrancas.autorizacoes` sai com as tags `resultado` e `bandeira`
  de antes, e nada do cartão vaza em logs.

## 3. Processamento diário (US3)

Com o Worker no ar (`dotnet run --project src/Bank.Worker`):

- Os logs mostram duas conclusões por rodada com trabalho: a de Cartões (compras lançadas, faturas
  liberadas, falhas) e a de recebíveis (recebíveis liquidados, falhas).
- O medidor `Bank.Processamento` tem os mesmos instrumentos e as etapas `lancamento` e `liquidacao`.
- Com `ProcessamentoDiario:IntervaloSegundos=0`, o Worker não sobe, com a mesma mensagem de hoje.

## 4. Modelo e migrations (SC-004, SC-006)

```bash
dotnet ef migrations has-pending-model-changes --project src/Bank.Infrastructure --startup-project src/Bank.Api --context BankDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Identidade/Bank.Modulos.Identidade --startup-project src/Bank.Api --context IdentidadeDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Contas/Bank.Modulos.Contas --startup-project src/Bank.Api --context ContasDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Transferencias/Bank.Modulos.Transferencias --startup-project src/Bank.Api --context TransferenciasDbContext
dotnet ef migrations has-pending-model-changes --project src/Modulos/Cartoes/Bank.Modulos.Cartoes --startup-project src/Bank.Api --context CartoesDbContext
```

Esperado: nenhuma mudança pendente nos cinco contextos.

**Banco populado**:

1. Suba o Compose da `main`.
2. Cadastre PF e PJ, solicite o cartão da PF, emita cobranças, pague uma (guarde a chave), tenha uma
   recusa e rode o Worker para lançar compras.
3. Guarde a contagem e os ids de `cartoes`, `autorizacoes_cartao`, `compras_cartao`, `faturas` e
   `lancamentos_fatura`.
4. Suba a branch sobre o mesmo volume e confira:

```sql
SELECT table_schema, table_name FROM information_schema.tables
WHERE table_name IN ('bandeiras','cartoes','autorizacoes_cartao','compras_cartao','faturas','lancamentos_fatura');
-- todas em cartoes

-- linhas iguais ao passo 3, agora em cartoes.<tabela>

-- nenhuma FK atravessando schemas
SELECT conname FROM pg_constraint c
JOIN pg_class o ON o.oid = c.conrelid JOIN pg_namespace no ON no.oid = o.relnamespace
JOIN pg_class d ON d.oid = c.confrelid JOIN pg_namespace nd ON nd.oid = d.relnamespace
WHERE c.contype = 'f' AND no.nspname <> nd.nspname;                       -- zero linhas

SELECT tgname, p.proname, n.nspname FROM pg_trigger t
JOIN pg_proc p ON p.oid = t.tgfoid JOIN pg_namespace n ON n.oid = p.pronamespace
WHERE NOT t.tgisinternal AND tgname LIKE '%imutavel';
-- os três de Cartões → cartoes.impedir_alteracao_de_registro_de_cartao
-- transferências e lançamentos → funções dos próprios schemas

SELECT * FROM cartoes."__EFMigrationsHistory";   -- LinhaDeBase, MoverParaSchemaCartoes
```

Ainda no banco populado:

- `UPDATE cartoes.compras_cartao SET descricao = 'x'` falha com "Registro imutável".
- Um `POST /api/v1/cobrancas/{id}/pagar` com a chave guardada no passo 2 e os mesmos dados
  devolve o pagamento original, sem novo consumo de limite.
- `GET /api/v1/cobrancas/{id}` da cobrança paga mostra a bandeira com código e nome.
- `MigracaoCartoesTests` automatiza o mesmo roteiro.

## 5. Contrato HTTP (SC-002)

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

Esperado: no máximo, a posição dos blocos de `/api/v1/cartoes` e `/api/v1/faturas` muda. O conteúdo
de todos os blocos, inclusive o schema `BandeiraResposta` (um só), é idêntico.
`ContratoHttpCartoesTests` automatiza a comparação.

## 6. Ponta a ponta

```bash
JWT_EXPIRACAO_SEGUNDOS=10 SESSAO_INATIVIDADE_SEGUNDOS=25 SESSAO_TOLERANCIA_REUSO_SEGUNDOS=5 \
  docker compose up -d --build --wait --wait-timeout 300
npm --prefix src/frontend run e2e
```

Esperado: e2e verde, com `prepararFatura` usando o schema `cartoes` (cartão, cobrança, pagamento,
faturas, privacidade do cartão).

## 7. Registro na #67 (SC-007)

Comentário na issue #67 com:

- schema `cartoes`;
- tabelas `bandeiras`, `cartoes`, `autorizacoes_cartao`, `compras_cartao`, `faturas` e
  `lancamentos_fatura`, os três triggers e a função nova movidos;
- linha de base vazia e `MoverParaSchemaCartoes`, com histórico em `cartoes.__EFMigrationsHistory`;
- `RemoverFksDeCartoesParaCobrancas` e `RemoverCartoesDoNucleo` (editada, sem `DropTable`) no núcleo
  antigo;
- FKs removidas: `cobrancas → bandeiras`, `autorizacoes_cartao → cobrancas` e `compras_cartao →
  cobrancas`;
- o que ficou no `BankDbContext` (cobranças, recebíveis, notificações, outbox e eventos processados) e
  a função `public.impedir_alteracao_de_registro_imutavel()` sem trigger.
