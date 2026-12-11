using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Abstracoes;

/// <summary>Pedido de registro do cartão na bandeira (specs/025-bandeira-externa, FR-003, FR-015). Sem CVV nem nome.</summary>
/// <param name="ChaveIdempotencia">O <see cref="CartaoId"/> do Bank: estável por cartão (R3, R6).</param>
/// <param name="Validade">MM/AA.</param>
/// <param name="LimiteUtilizado">Diferente de zero só para cartões emitidos antes da spec 025.</param>
/// <param name="FaturasEmAtraso">Faturas vencidas e não pagas, só para cartões antigos.</param>
internal sealed record PedidoRegistroBandeira(
    Guid ChaveIdempotencia,
    NumeroCartao Numero,
    string Rede,
    string Validade,
    decimal LimiteTotal,
    decimal LimiteUtilizado,
    IReadOnlyList<Guid> FaturasEmAtraso)
{
    public override string ToString() =>
        $"PedidoRegistroBandeira {{ Chave = {ChaveIdempotencia}, Numero = {Numero}, Rede = {Rede}, LimiteTotal = {LimiteTotal} }}";
}

/// <summary>Pedido de autorização de compra na bandeira (R4). O número vai só no corpo; o CVV nunca sai do Bank (FR-031).</summary>
/// <param name="ChaveIdempotencia">UUIDv5 de (pagador, chave do pagamento).</param>
internal sealed record PedidoAutorizacaoBandeira(
    Guid ChaveIdempotencia,
    NumeroCartao Numero,
    string Validade,
    decimal Valor,
    string Estabelecimento,
    int Parcelas)
{
    public override string ToString() =>
        $"PedidoAutorizacaoBandeira {{ Chave = {ChaveIdempotencia}, Numero = {Numero}, Valor = {Valor}, Parcelas = {Parcelas} }}";
}

/// <summary>
/// Resposta da bandeira, como união fechada: cada operação devolve um dos tipos abaixo ou <see cref="BandeiraIndisponivel"/>.
/// Falha de rede, tempo esgotado, circuito aberto, TLS inválido, status inesperado e JSON inválido nunca viram exceção
/// nem aprovação (R5, FR-019).
/// </summary>
internal abstract record RespostaBandeira;

/// <summary>Sem resposta válida da bandeira; <see cref="Causa"/> é só para log e métrica.</summary>
internal sealed record BandeiraIndisponivel(string Causa) : RespostaBandeira;

internal sealed record CartaoRegistradoNaBandeira(CartaoBandeiraId CartaoBandeiraId, LimiteInformado Limite) : RespostaBandeira;

internal sealed record CompraAprovadaNaBandeira(
    AutorizacaoBandeiraId AutorizacaoBandeiraId,
    string CodigoAutorizacao,
    CartaoBandeiraId CartaoBandeiraId,
    LimiteInformado Limite) : RespostaBandeira;

/// <param name="Codigo">Código bruto da bandeira, preservado mesmo se desconhecido (FR-022).</param>
internal sealed record CompraRecusadaNaBandeira(
    string Codigo,
    CartaoBandeiraId? CartaoBandeiraId,
    LimiteInformado? Limite) : RespostaBandeira;

internal sealed record ReservaConfirmadaNaBandeira(LimiteInformado Limite, bool Tardia) : RespostaBandeira;

internal sealed record AvisoAplicadoNaBandeira(LimiteInformado Limite, bool Inadimplente) : RespostaBandeira;

/// <summary><c>422 liberacao-acima-do-utilizado</c> no pagamento de fatura: dado divergente, para diagnóstico.</summary>
internal sealed record LiberacaoRecusadaPelaBandeira(string Codigo) : RespostaBandeira;

/// <summary>A bandeira aceitou o pedido de estorno (pendente) ou devolveu o que já existia (specs/027-pagamento-parcial-estorno, R7).</summary>
internal sealed record EstornoAceitoNaBandeira(EstornoBandeiraId EstornoBandeiraId, string Situacao) : RespostaBandeira;

/// <summary>Recusa definitiva do pedido de estorno (<c>404 autorizacao-nao-encontrada</c>): para a DLQ, para diagnóstico.</summary>
internal sealed record EstornoRecusadoPelaBandeira(string Codigo) : RespostaBandeira;

/// <summary>Um aviso de decisão de estorno ainda não recebido (R6).</summary>
/// <param name="Tipo"><c>estorno-aprovado</c> ou <c>estorno-recusado</c>.</param>
/// <param name="Motivo">Só na recusa.</param>
internal sealed record AvisoEstornoDaBandeira(
    AvisoEstornoBandeiraId AvisoId,
    string Tipo,
    EstornoBandeiraId EstornoBandeiraId,
    AutorizacaoBandeiraId AutorizacaoBandeiraId,
    string Origem,
    string? Motivo,
    DateTimeOffset DecididoEm)
{
    public const string Aprovado = "estorno-aprovado";
    public const string Recusado = "estorno-recusado";
}

internal sealed record AvisosEstornoNaBandeira(IReadOnlyList<AvisoEstornoDaBandeira> Avisos) : RespostaBandeira;

/// <summary>A bandeira registrou o recebimento do aviso (também na repetição).</summary>
internal sealed record RecebimentoAvisoConfirmado : RespostaBandeira;

/// <summary>Liberação de limite aplicada ou repetida (R4).</summary>
internal sealed record LimiteLiberadoNaBandeira(LimiteInformado Limite, bool Repetida) : RespostaBandeira;

/// <summary>
/// Cliente da bandeira externa (specs/025-bandeira-externa, contracts/bandeira-api.md). Implementado na Infrastructure
/// por <c>ClienteBandeira</c>, com resiliência, TLS e chave de API (R5, R10, R11).
/// </summary>
internal interface IBandeira
{
    /// <summary><see cref="CartaoRegistradoNaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> RegistrarAsync(PedidoRegistroBandeira pedido, CancellationToken cancellationToken);

    /// <summary><see cref="CompraAprovadaNaBandeira"/>, <see cref="CompraRecusadaNaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> AutorizarAsync(PedidoAutorizacaoBandeira pedido, CancellationToken cancellationToken);

    /// <summary><see cref="ReservaConfirmadaNaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> ConfirmarAsync(AutorizacaoBandeiraId autorizacao, CancellationToken cancellationToken);

    /// <summary><see cref="AvisoAplicadoNaBandeira"/>, <see cref="LiberacaoRecusadaPelaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> InformarPagamentoFaturaAsync(CartaoBandeiraId cartao, FaturaId fatura, decimal valor, CancellationToken cancellationToken);

    /// <summary><see cref="AvisoAplicadoNaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> InformarInadimplenciaAsync(CartaoBandeiraId cartao, FaturaId fatura, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="EstornoAceitoNaBandeira"/>, <see cref="EstornoRecusadoPelaBandeira"/> ou <see cref="BandeiraIndisponivel"/>
    /// (também a reserva ainda não confirmada, <c>422 autorizacao-nao-confirmada</c>, que se tenta de novo). A chave de
    /// idempotência é o id do estorno no Bank (specs/027-pagamento-parcial-estorno).
    /// </summary>
    Task<RespostaBandeira> SolicitarEstornoAsync(AutorizacaoBandeiraId autorizacao, EstornoId estorno, CancellationToken cancellationToken);

    /// <summary><see cref="AvisosEstornoNaBandeira"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> ListarAvisosEstornoAsync(int limite, CancellationToken cancellationToken);

    /// <summary><see cref="RecebimentoAvisoConfirmado"/> ou <see cref="BandeiraIndisponivel"/>.</summary>
    Task<RespostaBandeira> ConfirmarAvisoEstornoAsync(AvisoEstornoBandeiraId aviso, CancellationToken cancellationToken);

    /// <summary>
    /// <see cref="LimiteLiberadoNaBandeira"/>, <see cref="LiberacaoRecusadaPelaBandeira"/> ou <see cref="BandeiraIndisponivel"/>;
    /// idempotente por <paramref name="liberacaoId"/>.
    /// </summary>
    Task<RespostaBandeira> LiberarLimiteAsync(CartaoBandeiraId cartao, Guid liberacaoId, decimal valor, CancellationToken cancellationToken);
}
