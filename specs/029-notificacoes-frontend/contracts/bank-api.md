# Contratos do backend: spec 029

**Spec**: [../spec.md](../spec.md) | **Research**: [../research.md](../research.md) (R2, R3)

Só acréscimos (Princípio V). Base: [spec 028 — bank-api.md](../../028-notificacoes-clientes/contracts/bank-api.md)
e [contratos-publicos.md](../../028-notificacoes-clientes/contracts/contratos-publicos.md). As rotas
ficam sob `/api/v1`, como as da spec 028 em execução.

## 1. HTTP: notificações (acréscimo)

Vale para os itens de `GET /api/v1/notificacoes` e para a resposta de
`POST /api/v1/notificacoes/{notificacaoId}/lida`. `recurso` ganha dois campos opcionais:

```json
{
  "notificacaoId": "0193a7c2-6a1e-7c3a-9f00-1b2c3d4e5f61",
  "tipo": "FaturaFechada",
  "titulo": "Fatura fechada",
  "mensagem": "A fatura de dezembro do cartão final 7899 fechou em R$ 299,90, com vencimento em 17/12/2026.",
  "recurso": { "tipo": "fatura", "id": "0193a7c2-0000-7000-8000-000000000009", "competencia": "2026-12", "sequencia": 1 },
  "criadoEm": "2026-12-12T09:00:00+00:00",
  "lidaEm": null
}
```

| Campo | Tipo | Quando vem preenchido |
| --- | --- | --- |
| `recurso.competencia` | `string` (`AAAA-MM`) ou `null` | `recurso.tipo = fatura` e a fatura localizada em Cartões |
| `recurso.sequencia` | `integer` (≥ 1) ou `null` | idem |

Nos outros tipos, os dois campos vêm `null`. Vale também para as notificações gravadas antes desta
spec. Nenhum status, erro ou parâmetro novo; ordem, paginação e retenção não mudam.

## 2. HTTP: cobranças (sem mudança)

`GET /api/v1/cobrancas/{cobrancaId}` já existe e já aplica a regra da cobrança direcionada (spec 028):
só o lojista emissor e a destinatária a veem; os demais recebem `404 cobranca-nao-encontrada`. O
frontend passa a usá-la para abrir a cobrança pela notificação (R3).

## 3. Contrato público de Cartões: 1.3.0 → 1.4.0

### `ReferenciaFatura` (novo)

```csharp
/// <summary>Identificador público de uma fatura, para outros módulos.</summary>
public readonly record struct ReferenciaFatura(Guid Valor) : IIdentificador<ReferenciaFatura>;
```

### `LocalizacaoFatura` (novo)

```csharp
/// <summary>Onde a fatura é aberta: competência (AAAA-MM) e sequência (≥ 1) na competência.</summary>
public sealed record LocalizacaoFatura(ReferenciaFatura Fatura, string Competencia, int Sequencia);
```

### `IConsultasCartoes` (acréscimo)

```csharp
/// <summary>
/// Competência e sequência das faturas informadas que pertencem a cartões do titular. Faturas inexistentes ou de outro
/// titular ficam fora do resultado. Leitura sem rastreamento, sem transação, numa consulta.
/// </summary>
Task<IReadOnlyDictionary<ReferenciaFatura, LocalizacaoFatura>> LocalizarFaturasAsync(
    UsuarioId titular, IReadOnlyCollection<ReferenciaFatura> faturas, CancellationToken cancellationToken);
```

Consumidor: Notificações (Application), ao listar e ao marcar como lida. Coleção vazia não consulta o
banco.
