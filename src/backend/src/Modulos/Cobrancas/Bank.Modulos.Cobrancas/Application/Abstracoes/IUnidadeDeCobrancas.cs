namespace Bank.Modulos.Cobrancas.Application.Abstracoes;

/// <summary>Duplicidades esperadas na confirmação dos casos de uso de Cobranças.</summary>
internal enum ResultadoGravacao
{
    Ok,

    /// <summary>A chave de idempotência foi gravada por outra requisição simultânea.</summary>
    ChaveDuplicada,

    /// <summary>O código sorteado já pertence a outra cobrança (specs/015-frontend-cartao-credito, research R1).</summary>
    CodigoDeCobrancaDuplicado,
}

/// <summary>
/// Transação dos casos de uso de Cobranças (specs/014-cartao-credito-cobrancas, research R9; specs/022-modulo-cobrancas,
/// research R6) sobre a unidade de trabalho compartilhada: <c>ReadCommitted</c>, com bloqueios na ordem cobrança → cartão
/// e recebível → carteira (R8).
/// </summary>
internal interface IUnidadeDeCobrancas
{
    Task IniciarAsync(CancellationToken cancellationToken);

    /// <summary>Grava e confirma; numa duplicidade esperada, desfaz tudo e informa qual.</summary>
    Task<ResultadoGravacao> ConfirmarAsync(CancellationToken cancellationToken);

    /// <summary>Desfaz a transação em andamento (sem efeito se não houver).</summary>
    Task DesfazerAsync(CancellationToken cancellationToken);
}
