using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Contas.Contratos;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>Como o estorno afetou o cobrador no pedido (ou na aprovação, no estorno da bandeira). Gravado pelo nome.</summary>
internal enum FormaEstornoCobranca
{
    /// <summary>O recebível estava pendente e foi suspenso: nada foi debitado (FR-010a).</summary>
    RecebivelSuspenso = 1,

    /// <summary>O cobrador já tinha recebido: o valor recebido foi debitado da carteira.</summary>
    DebitoCarteira = 2,
}

/// <summary>
/// Efeito de um estorno no cobrador (specs/027-pagamento-parcial-estorno, research R8; data-model §2). A chave é o id do
/// estorno em Cartões, sem chave estrangeira. Cada movimento na carteira tem um id de origem próprio, porque a aprovação
/// tardia faz um segundo débito do mesmo estorno.
/// </summary>
internal sealed class EstornoCobranca
{
    private EstornoCobranca()
    {
    }

    public EstornoRef EstornoId { get; private set; }

    public CobrancaId CobrancaId { get; private set; }

    public RecebivelId RecebivelId { get; private set; }

    public FormaEstornoCobranca Forma { get; private set; }

    /// <summary>Debitado ou devido; zero na suspensão até uma aprovação tardia debitar.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Origem do débito no pedido (ou na aprovação do estorno da bandeira).</summary>
    public Guid? OrigemDebito { get; private set; }

    /// <summary>Origem da devolução do débito, na recusa ou na expiração.</summary>
    public Guid? OrigemDevolucao { get; private set; }

    /// <summary>Origem do débito da aprovação tardia.</summary>
    public Guid? OrigemDebitoTardio { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset? ConcluidoEm { get; private set; }

    /// <summary>Recebível pendente: suspenso, sem débito.</summary>
    public static EstornoCobranca Suspensao(EstornoRef estorno, Recebivel recebivel, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(recebivel);
        return Novo(estorno, recebivel, FormaEstornoCobranca.RecebivelSuspenso, 0.00m, null, agora);
    }

    /// <summary>Recebível já pago ao cobrador: débito do valor recebido (o líquido, no antecipado).</summary>
    public static EstornoCobranca Debito(EstornoRef estorno, Recebivel recebivel, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(recebivel);
        if (recebivel.ValorRecebido <= 0)
        {
            throw new InvalidOperationException("Só se debita o recebível já pago ao cobrador.");
        }

        return Novo(estorno, recebivel, FormaEstornoCobranca.DebitoCarteira, recebivel.ValorRecebido, Guid.CreateVersion7(agora), agora);
    }

    public bool Concluido => ConcluidoEm is not null;

    /// <summary>O débito do pedido, com o id de origem próprio.</summary>
    public Movimentacao MovimentoDoDebito(CarteiraId carteira, string descricaoCobranca, DateTimeOffset agora) =>
        new(carteira, Valor, TipoLancamento.EstornoCompra, OrigemId.De(OrigemDebito ?? throw new InvalidOperationException("O estorno não debitou.")),
            Descricao("Estorno", descricaoCobranca), agora);

    /// <summary>Devolve o débito na recusa ou na expiração.</summary>
    public Movimentacao Devolver(CarteiraId carteira, string descricaoCobranca, DateTimeOffset agora)
    {
        if (Forma != FormaEstornoCobranca.DebitoCarteira || OrigemDevolucao is not null)
        {
            throw new InvalidOperationException("Só se devolve uma vez o débito do pedido.");
        }

        OrigemDevolucao = Guid.CreateVersion7(agora);
        return new Movimentacao(carteira, Valor, TipoLancamento.DevolucaoEstorno, OrigemId.De(OrigemDevolucao.Value), Descricao("Devolução de estorno", descricaoCobranca), agora);
    }

    /// <summary>Débito da aprovação tardia, do que o cobrador recebeu depois da devolução ou da retomada (R8, R9).</summary>
    public Movimentacao DebitarTardiamente(CarteiraId carteira, decimal valor, string descricaoCobranca, DateTimeOffset agora)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        if (OrigemDebitoTardio is not null)
        {
            throw new InvalidOperationException("A aprovação tardia só debita uma vez.");
        }

        OrigemDebitoTardio = Guid.CreateVersion7(agora);
        if (Valor == 0)
        {
            Valor = valor;
        }

        return new Movimentacao(carteira, valor, TipoLancamento.EstornoCompra, OrigemId.De(OrigemDebitoTardio.Value), Descricao("Estorno aprovado", descricaoCobranca), agora);
    }

    /// <summary>A decisão chegou ao cobrador. Repetir não muda a primeira data.</summary>
    public void Concluir(DateTimeOffset agora) => ConcluidoEm ??= agora;

    private static string Descricao(string rotulo, string descricaoCobranca)
    {
        var descricao = $"{rotulo}: {descricaoCobranca}";
        return descricao.Length > Movimentacao.TamanhoMaximoDescricao ? descricao[..Movimentacao.TamanhoMaximoDescricao] : descricao;
    }

    private static EstornoCobranca Novo(EstornoRef estorno, Recebivel recebivel, FormaEstornoCobranca forma, decimal valor, Guid? origemDebito, DateTimeOffset agora) => new()
    {
        EstornoId = estorno,
        CobrancaId = recebivel.CobrancaId,
        RecebivelId = recebivel.Id,
        Forma = forma,
        Valor = valor,
        OrigemDebito = origemDebito,
        CriadoEm = agora,
    };
}
