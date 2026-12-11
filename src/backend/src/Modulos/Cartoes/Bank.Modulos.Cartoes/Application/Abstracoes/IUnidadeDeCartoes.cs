namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>Duplicidades esperadas na confirmação dos casos de uso de Cartões.</summary>
internal enum ResultadoGravacaoCartoes
{
    Ok,

    /// <summary>A chave de idempotência foi gravada por outra requisição simultânea.</summary>
    ChaveDuplicada,

    /// <summary>O usuário já tem cartão (solicitações simultâneas).</summary>
    CartaoDoUsuarioDuplicado,

    /// <summary>O número derivado já pertence a outro cartão.</summary>
    NumeroDeCartaoDuplicado,

    /// <summary>O aviso de estorno da bandeira foi gravado por outra instância (specs/027-pagamento-parcial-estorno, R6).</summary>
    AvisoDuplicado,
}

/// <summary>
/// Transação dos casos de uso de Cartões (specs/014-cartao-credito-cobrancas, research R9; specs/021-modulo-cartoes,
/// research R12) sobre a unidade de trabalho compartilhada: <c>ReadCommitted</c>, com o cartão bloqueado antes da
/// carteira. O pagamento com o cartão (contrato) não usa esta unidade: quem chama confirma.
/// </summary>
internal interface IUnidadeDeCartoes
{
    Task IniciarAsync(CancellationToken cancellationToken);

    /// <summary>Grava e confirma; numa duplicidade esperada, desfaz tudo e informa qual.</summary>
    Task<ResultadoGravacaoCartoes> ConfirmarAsync(CancellationToken cancellationToken);

    /// <summary>Desfaz a transação em andamento (sem efeito se não houver).</summary>
    Task DesfazerAsync(CancellationToken cancellationToken);
}
