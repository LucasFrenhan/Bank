# Contrato público do módulo Cartões: mudanças da spec 026

**Base**: `specs/025-bandeira-externa/contracts/contrato-publico-cartoes.md` (1.1.0) → **1.2.0**
**Research**: R7

Contrato interno do processo (constituição, Princípio V): muda sem versão nova, com o consumidor
(Cobranças) ajustado no mesmo PR.

## PedidoAutorizacao

```csharp
public sealed record PedidoAutorizacao(
    UsuarioId PagadorUsuarioId,
    DadosCartaoInformados Dados,
    ReferenciaCobranca Cobranca,
    decimal Valor,              // valor da cobrança (sem juros)
    string Descricao,
    string Estabelecimento,
    Guid ChaveIdempotencia,
    int Parcelas = 1);          // novo: já validado por ValidarParcelas
```

`AutorizarAsync` calcula o plano (total com juros), pede à bandeira esse total com a quantidade, e na
aprovação acrescenta à unidade de trabalho a autorização, a compra, as N parcelas nas faturas (R1) e
o evento `cartoes.compra-registrada` com `valor` = total. Com `Parcelas` inválido para o valor, lança
`ArgumentException` (quem chama deve validar antes).

## IPagamentosCartoes.ValidarParcelas (novo)

```csharp
/// Quantidade de parcelas válida para o valor (1 se nula), ou erro de validação no campo "parcelas" (FR-002, FR-005).
Resultado<int> ValidarParcelas(decimal valor, int? parcelas);
```

Cobranças chama depois de carregar a cobrança (que tem o valor) e antes de `AutorizarAsync`. Os erros
de dados do cartão e de parcelas são acumulados na mesma resposta `400`.

## DecisaoBandeira

Ganha, no fim:

```csharp
int Parcelas,   // pedida (aprovada ou recusada)
decimal Total   // total com juros enviado à bandeira
```

## PagamentoAprovadoCartao

Ganha `int Parcelas` e `decimal Total`. A assinatura de `ObterAprovadoPorChaveAsync` não muda: o
resultado traz a quantidade aprovada, e Cobranças responde `idempotencia-divergente` quando ela não
bate com a pedida (decisão da implementação: o contrato não precisa receber a quantidade só para
compará-la).

## ErrosCartoes

Sem erro novo: a validação de parcelas é um `Erro.Validacao("parcelas", ...)`.
