using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Carteiras;

namespace Bank.Modulos.Contas.Application.Abstracoes;

/// <summary>
/// Carteiras e lançamentos dentro da unidade de trabalho de quem chama (specs/014-cartao-credito-cobrancas, FR-034;
/// specs/019-modulo-contas, research R4): bloqueio, carteiras já bloqueadas na transação e inclusão sem gravar.
/// </summary>
internal interface ICarteiraRepositorio
{
    /// <summary>Exige uma transação em andamento no contexto de dados de Contas.</summary>
    bool EmTransacao { get; }

    /// <summary>FOR UPDATE em ordem de identificador; devolve só as carteiras que existem.</summary>
    Task<IReadOnlyList<Carteira>> BloquearAsync(IReadOnlyCollection<CarteiraId> carteiras, CancellationToken cancellationToken);

    /// <summary>Carteira já bloqueada (rastreada) nesta transação, se houver.</summary>
    Carteira? JaBloqueada(CarteiraId carteiraId);

    void Adicionar(Lancamento lancamento);

    /// <summary>Dívidas abertas da carteira, da mais antiga para a mais nova; chame com a carteira já bloqueada (R9).</summary>
    Task<IReadOnlyList<Divida>> ListarDividasAbertasAsync(CarteiraId carteiraId, CancellationToken cancellationToken);

    void Adicionar(Divida divida);

    void Adicionar(PagamentoDivida pagamento);

    /// <summary>Inclui a carteira de um cadastro e o lançamento de abertura, se houver, sem gravar (research R7).</summary>
    void AdicionarNova(Carteira carteira, Lancamento? abertura);
}
