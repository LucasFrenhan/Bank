using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cartoes.Domain;

internal enum ResultadoAutorizacao
{
    Aprovada = 1,
    Recusada = 2,
}

/// <summary>
/// Decisão imutável sobre uma tentativa de pagamento, tomada pela bandeira externa (specs/014-cartao-credito-cobrancas,
/// FR-017). Guarda só a bandeira e os 4 últimos dígitos (FR-008).
/// </summary>
internal sealed class AutorizacaoCartao
{
    public const int TamanhoCodigoRecusa = 40;

    private AutorizacaoCartao()
    {
    }

    public AutorizacaoCartaoId Id { get; private set; }

    /// <summary>Cobrança paga ou tentada, sem chave estrangeira (specs/021-modulo-cartoes, FR-008; research R3).</summary>
    public ReferenciaCobranca CobrancaId { get; private set; }

    public UsuarioId PagadorUsuarioId { get; private set; }

    /// <summary>Nulo quando os dados informados não são do cartão do pagador.</summary>
    public CartaoId? CartaoId { get; private set; }

    /// <summary>Nulo quando o número não é de uma bandeira conhecida.</summary>
    public string? CodigoBandeira { get; private set; }

    public string UltimosDigitos { get; private set; } = string.Empty;

    /// <summary>Valor da cobrança, sem juros.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Quantidade pedida, aprovada ou recusada (specs/026-parcelamento-compras, R7).</summary>
    public int Parcelas { get; private set; }

    /// <summary>Total com juros enviado à bandeira.</summary>
    public decimal Total { get; private set; }

    public ResultadoAutorizacao Resultado { get; private set; }

    public MotivoRecusa? Motivo { get; private set; }

    public string? CodigoAutorizacao { get; private set; }

    /// <summary>Id da reserva na bandeira; obrigatório na aprovação decidida por ela (specs/025-bandeira-externa, R4).</summary>
    public AutorizacaoBandeiraId? AutorizacaoBandeiraId { get; private set; }

    /// <summary>Código recebido da bandeira quando o motivo é <see cref="MotivoRecusa.RecusadaPelaBandeira"/> (FR-022).</summary>
    public string? CodigoRecusaBandeira { get; private set; }

    /// <summary><see cref="OrigemDecisao.Banco"/> só no histórico anterior à spec 025.</summary>
    public OrigemDecisao OrigemDecisao { get; private set; }

    public Guid ChaveIdempotencia { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>Aprovada pela bandeira, com o id da reserva e o código que ela gerou.</summary>
    public static AutorizacaoCartao Aprovar(
        ReferenciaCobranca cobranca,
        PlanoParcelamento plano,
        Cartao cartao,
        Guid chaveIdempotencia,
        AutorizacaoBandeiraId autorizacaoBandeiraId,
        string codigoAutorizacao,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentNullException.ThrowIfNull(plano);
        if (codigoAutorizacao is not { Length: Domain.CodigoAutorizacao.Tamanho } || !codigoAutorizacao.All(char.IsAsciiLetterOrDigit))
        {
            throw new ArgumentException("Código de autorização inválido.", nameof(codigoAutorizacao));
        }

        return new AutorizacaoCartao
        {
            Id = AutorizacaoCartaoId.Novo(agora),
            CobrancaId = cobranca,
            PagadorUsuarioId = cartao.UsuarioId,
            CartaoId = cartao.Id,
            CodigoBandeira = cartao.CodigoBandeira,
            UltimosDigitos = cartao.UltimosDigitos,
            Valor = plano.Valor,
            Parcelas = plano.Parcelas,
            Total = plano.Total,
            Resultado = ResultadoAutorizacao.Aprovada,
            CodigoAutorizacao = codigoAutorizacao.ToUpperInvariant(),
            AutorizacaoBandeiraId = autorizacaoBandeiraId,
            OrigemDecisao = OrigemDecisao.Bandeira,
            ChaveIdempotencia = chaveIdempotencia,
            CriadoEm = agora,
        };
    }

    public static AutorizacaoCartao Recusar(
        ReferenciaCobranca cobranca,
        PlanoParcelamento plano,
        UsuarioId pagadorUsuarioId,
        CartaoId? cartaoId,
        NumeroCartao numeroInformado,
        MotivoRecusa motivo,
        Guid chaveIdempotencia,
        DateTimeOffset agora,
        string? codigoRecusaBandeira = null)
    {
        ArgumentNullException.ThrowIfNull(numeroInformado);
        ArgumentNullException.ThrowIfNull(plano);
        if ((motivo == MotivoRecusa.RecusadaPelaBandeira) != (codigoRecusaBandeira is not null))
        {
            throw new ArgumentException("O código da bandeira existe só, e sempre, na recusa pela bandeira com código desconhecido.", nameof(codigoRecusaBandeira));
        }

        return new AutorizacaoCartao
        {
            Id = AutorizacaoCartaoId.Novo(agora),
            CobrancaId = cobranca,
            PagadorUsuarioId = pagadorUsuarioId,
            CartaoId = cartaoId,
            CodigoBandeira = Bandeira.DoNumero(numeroInformado)?.Codigo,
            UltimosDigitos = numeroInformado.UltimosDigitos,
            Valor = plano.Valor,
            Parcelas = plano.Parcelas,
            Total = plano.Total,
            Resultado = ResultadoAutorizacao.Recusada,
            Motivo = motivo,
            CodigoRecusaBandeira = codigoRecusaBandeira is null ? null : codigoRecusaBandeira[..Math.Min(codigoRecusaBandeira.Length, TamanhoCodigoRecusa)],
            OrigemDecisao = OrigemDecisao.Bandeira,
            ChaveIdempotencia = chaveIdempotencia,
            CriadoEm = agora,
        };
    }
}
