using Bandeira.Api.Application.Autorizacoes;
using Bandeira.Api.Application.Avisos;
using Bandeira.Api.Domain;

namespace Bandeira.Api.Endpoints;

/// <summary>Bloco <c>limite</c> de toda resposta de cartão, autorização ou aviso (contracts/bandeira-api.md).</summary>
internal sealed record LimiteResposta(decimal Total, decimal Disponivel, string Moeda, long Versao)
{
    public static LimiteResposta De(CartaoBandeira cartao) =>
        new(cartao.LimiteTotal, cartao.LimiteDisponivel, CartaoBandeira.Moeda, cartao.VersaoLimite);
}

internal sealed record CartaoBandeiraResposta(Guid CartaoId, string Rede, string UltimosDigitos, string Estado, bool Inadimplente, LimiteResposta Limite)
{
    public static CartaoBandeiraResposta De(CartaoBandeira cartao) => new(
        cartao.Id.Valor,
        cartao.Rede.Codigo(),
        cartao.UltimosDigitos,
        cartao.Estado == EstadoCartaoBandeira.Ativo ? "ativo" : "bloqueado",
        cartao.Inadimplente,
        LimiteResposta.De(cartao));
}

/// <summary>Resposta de <c>POST /v1/autorizacoes</c>; os campos ausentes não são escritos.</summary>
internal sealed record AutorizacaoResposta(
    Guid AutorizacaoId,
    string Resultado,
    string? CodigoAutorizacao,
    DateTimeOffset? ReservadaAte,
    string? Motivo,
    Guid? CartaoId,
    LimiteResposta? Limite)
{
    public static AutorizacaoResposta De(AutorizacaoDecidida decidida)
    {
        ArgumentNullException.ThrowIfNull(decidida);
        var autorizacao = decidida.Autorizacao;
        var cartao = autorizacao.CartaoId is null ? null : decidida.Cartao;
        return new(
            autorizacao.Id.Valor,
            autorizacao.Resultado == ResultadoAutorizacao.Aprovada ? "aprovada" : "recusada",
            autorizacao.CodigoAutorizacao,
            autorizacao.ReservadaAte,
            autorizacao.Motivo,
            cartao?.Id.Valor,
            cartao is null ? null : LimiteResposta.De(cartao));
    }
}

internal sealed record ConfirmacaoResposta(Guid AutorizacaoId, string Estado, bool Tardia, LimiteResposta Limite)
{
    public static ConfirmacaoResposta De(AutorizacaoConfirmada confirmada)
    {
        ArgumentNullException.ThrowIfNull(confirmada);
        return new(confirmada.Autorizacao.Id.Valor, "confirmada", confirmada.Tardia, LimiteResposta.De(confirmada.Cartao));
    }
}

internal sealed record PagamentoFaturaResposta(Guid FaturaId, bool Repetido, bool Inadimplente, LimiteResposta Limite)
{
    public static PagamentoFaturaResposta De(PagamentoFaturaRegistrado registrado)
    {
        ArgumentNullException.ThrowIfNull(registrado);
        return new(registrado.FaturaId.Valor, registrado.Repetido, registrado.Cartao.Inadimplente, LimiteResposta.De(registrado.Cartao));
    }
}

internal sealed record InadimplenciaResposta(Guid FaturaId, string Efeito, bool Inadimplente, LimiteResposta Limite)
{
    public static InadimplenciaResposta De(InadimplenciaRegistrada registrada)
    {
        ArgumentNullException.ThrowIfNull(registrada);
        var efeito = registrada.Efeito switch
        {
            EfeitoInadimplencia.Marcada => "marcada",
            EfeitoInadimplencia.Repetida => "repetida",
            _ => "ignorada-fatura-paga",
        };
        return new(registrada.FaturaId.Valor, efeito, registrada.Cartao.Inadimplente, LimiteResposta.De(registrada.Cartao));
    }
}

/// <summary>Corpo de <c>POST /v1/cartoes/{cartaoId}/inadimplencias</c>.</summary>
internal sealed record PedidoInadimplencia(Guid? FaturaId);
