using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel.Calendario;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

internal enum SituacaoRecebivel
{
    Pendente = 1,
    Liquidado = 2,
    Antecipado = 3,

    /// <summary>Estorno aprovado antes do recebimento (specs/027-pagamento-parcial-estorno, research R8): nunca será pago.</summary>
    Cancelado = 4,
}

/// <summary>
/// Direito do lojista sobre uma cobrança paga (specs/014-cartao-credito-cobrancas, FR-030 a FR-032):
/// valor integral no 30º dia útil ou, antes disso, antecipado com taxa fixa de 2%.
/// </summary>
internal sealed class Recebivel
{
    public const int PrazoDiasUteis = 30;
    public const decimal TaxaPercentual = 2m;

    private Recebivel()
    {
    }

    public RecebivelId Id { get; private set; }

    public CobrancaId CobrancaId { get; private set; }

    public UsuarioId LojistaUsuarioId { get; private set; }

    public CarteiraId CarteiraId { get; private set; }

    public decimal ValorBruto { get; private set; }

    public decimal Taxa { get; private set; }

    public decimal ValorLiquido { get; private set; }

    public DateOnly DataPrevista { get; private set; }

    public SituacaoRecebivel Situacao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? RecebidoEm { get; private set; }

    public Guid? ChaveIdempotencia { get; private set; }

    /// <summary>
    /// Estorno pedido com o recebível ainda pendente (specs/027-pagamento-parcial-estorno, FR-010a; research R8): não é
    /// liquidado nem antecipado até a decisão. Só existe em <see cref="SituacaoRecebivel.Pendente"/>.
    /// </summary>
    public DateTimeOffset? SuspensoEm { get; private set; }

    public bool Suspenso => SuspensoEm is not null;

    /// <summary>O que o cobrador já recebeu (líquido): zero enquanto pendente ou cancelado.</summary>
    public decimal ValorRecebido => Situacao is SituacaoRecebivel.Liquidado or SituacaoRecebivel.Antecipado ? ValorLiquido : 0.00m;

    public static Recebivel Criar(Cobranca cobranca, DateOnly dataCompra, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(cobranca);

        return new Recebivel
        {
            Id = RecebivelId.Novo(agora),
            CobrancaId = cobranca.Id,
            LojistaUsuarioId = cobranca.LojistaUsuarioId,
            CarteiraId = cobranca.CarteiraDestinoId,
            ValorBruto = cobranca.Valor,
            Taxa = 0.00m,
            ValorLiquido = cobranca.Valor,
            DataPrevista = CalendarioBancario.SomarDiasUteis(dataCompra, PrazoDiasUteis),
            Situacao = SituacaoRecebivel.Pendente,
            CriadoEm = agora,
        };
    }

    /// <summary>Marca como liquidado na data prevista ou depois; falso se não houver o que liquidar.</summary>
    public bool Liquidar(DateOnly hoje, DateTimeOffset agora)
    {
        if (Situacao != SituacaoRecebivel.Pendente || Suspenso || hoje < DataPrevista)
        {
            return false;
        }

        Situacao = SituacaoRecebivel.Liquidado;
        RecebidoEm = agora;
        return true;
    }

    /// <summary>Antecipa antes da data prevista, com a taxa descontada do valor.</summary>
    public Resultado Antecipar(DateOnly hoje, Guid chaveIdempotencia, DateTimeOffset agora)
    {
        if (Situacao != SituacaoRecebivel.Pendente || Suspenso || hoje >= DataPrevista)
        {
            return Resultado.Falha(ErrosRecebivel.NaoAntecipavel);
        }

        Taxa = decimal.Round(ValorBruto * TaxaPercentual / 100m, 2, MidpointRounding.AwayFromZero) + 0.00m;
        ValorLiquido = ValorBruto - Taxa;
        Situacao = SituacaoRecebivel.Antecipado;
        RecebidoEm = agora;
        ChaveIdempotencia = chaveIdempotencia;
        return Resultado.Ok();
    }

    /// <summary>Suspende o pendente enquanto o estorno aguarda a bandeira (R8).</summary>
    public void Suspender(DateTimeOffset agora)
    {
        if (Situacao != SituacaoRecebivel.Pendente || Suspenso)
        {
            throw new InvalidOperationException("Só se suspende o recebível pendente e não suspenso.");
        }

        SuspensoEm = agora;
    }

    /// <summary>Volta a valer depois da recusa ou da expiração do estorno; se a data já passou, a próxima rodada liquida.</summary>
    public void Retomar()
    {
        if (!Suspenso)
        {
            throw new InvalidOperationException("O recebível não está suspenso.");
        }

        SuspensoEm = null;
    }

    /// <summary>Estorno aprovado antes do recebimento: o pendente vira <see cref="SituacaoRecebivel.Cancelado"/>.</summary>
    public void Cancelar()
    {
        if (Situacao != SituacaoRecebivel.Pendente)
        {
            throw new InvalidOperationException("Só se cancela o recebível pendente.");
        }

        Situacao = SituacaoRecebivel.Cancelado;
        SuspensoEm = null;
    }

    /// <summary>
    /// Crédito na carteira do lojista pelo valor líquido de um recebível liquidado ou antecipado, pedido a Contas na
    /// transação da liquidação ou da antecipação (spec 014, FR-031 e FR-032; specs/019-modulo-contas, research R6). A
    /// descrição é cortada no tamanho do lançamento.
    /// </summary>
    public Movimentacao CreditoNaCarteira(string descricaoCobranca, DateTimeOffset agora)
    {
        var (tipo, rotulo) = Situacao switch
        {
            SituacaoRecebivel.Liquidado => (TipoLancamento.LiquidacaoRecebivel, "Recebimento"),
            SituacaoRecebivel.Antecipado => (TipoLancamento.AntecipacaoRecebivel, "Antecipação"),
            _ => throw new InvalidOperationException("O recebível ainda não foi pago."),
        };
        var descricao = $"{rotulo}: {descricaoCobranca}";
        if (descricao.Length > Movimentacao.TamanhoMaximoDescricao)
        {
            descricao = descricao[..Movimentacao.TamanhoMaximoDescricao];
        }

        return new Movimentacao(CarteiraId, ValorLiquido, tipo, OrigemId.De(Id.Valor), descricao, agora);
    }
}
