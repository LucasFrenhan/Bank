# Contratos públicos dos módulos: mudanças da spec 027

**Research**: R5, R8, R9. Contratos internos ao processo (constituição, Princípio V).

## Cartões

```csharp
public readonly record struct EstornoRef(Guid Valor);

public enum EstadoEstorno { AguardandoBandeira = 1, Aprovado, Recusado, Expirado }
public enum OrigemEstorno { Cobrador = 1, Bandeira }

public sealed record EstornoDaCobranca(
    EstornoRef Id, ReferenciaCobranca Cobranca, EstadoEstorno Estado, OrigemEstorno Origem,
    string? Motivo, DateTimeOffset SolicitadoEm, DateTimeOffset? DecididoEm);

public sealed record EstornoSolicitado(EstornoDaCobranca Estorno, bool Repetido);

/// Usado por Cobranças.
public interface IEstornosCartoes
{
    /// Na unidade de trabalho de quem chama, com a cobrança e o recebível já bloqueados. Bloqueia o
    /// cartão. Erros: estorno-ja-existente, prazo-estorno-encerrado, cobranca-nao-estornavel.
    /// Mesma chave: devolve o estorno original, com Repetido = true.
    Task<Resultado<EstornoSolicitado>> SolicitarAsync(
        ReferenciaCobranca cobranca, Guid chaveIdempotencia, CancellationToken cancellationToken);

    /// O mais recente de cada cobrança. Só leitura.
    Task<IReadOnlyDictionary<ReferenciaCobranca, EstornoDaCobranca>> ObterAsync(
        IReadOnlyCollection<ReferenciaCobranca> cobrancas, CancellationToken cancellationToken);

    /// Nulo se disponível; senão, o erro que SolicitarAsync daria. Só leitura.
    Task<Erro?> VerificarAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken);
}

/// Tardia: aprovação de um estorno já expirado (o débito já foi devolvido).
public sealed record DecisaoEstorno(
    EstornoRef Estorno, ReferenciaCobranca Cobranca, OrigemEstorno Origem,
    EstadoEstorno Estado, bool Tardia, DateTimeOffset Em);

/// Declarada por Cartões, implementada por Cobranças (R5).
public interface IReacaoEstorno
{
    /// Bloqueia cobrança e recebível. Chamada ANTES de bloquear o cartão.
    Task PrepararAsync(ReferenciaCobranca cobranca, CancellationToken cancellationToken);

    /// Ajusta recebível, carteira e dívida. Chamada DEPOIS de aplicar nas faturas.
    Task ConcluirAsync(DecisaoEstorno decisao, CancellationToken cancellationToken);
}
```

## Contas

```csharp
// Em IMovimentacaoContas:

/// Debita o saldo que houver e registra o que faltar como dívida. Nunca falha por saldo.
Task<ResultadoDebito> DebitarOuEndividarAsync(Movimentacao movimentacao, CancellationToken cancellationToken);

public sealed record ResultadoDebito(decimal Debitado, decimal Divida);
```

- `CreditarAsync`: depois do crédito, quita as dívidas abertas da carteira. A assinatura não muda.
- `TipoLancamento`: `EstornoCompra`, `DevolucaoEstorno`, `QuitacaoDivida`. `TipoOrigem`: `Estorno`,
  `Divida`. `QuitacaoDivida` não é aceito em `Movimentacao` (só Contas o cria).
- `CarteiraDoUsuario` não muda: a dívida só aparece em `GET /carteiras/minha`, do próprio módulo.
