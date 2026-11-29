using Bank.Domain.Carteiras;
using Bank.Domain.Transferencias;
using Bank.Modulos.Contas.Contratos;

namespace Bank.Application.Abstracoes;

/// <summary>Movimentação de uma única carteira, dentro de uma <see cref="IUnidadeDeTrabalhoNucleo"/> (specs/014-cartao-credito-cobrancas, FR-034).</summary>
public interface ICarteiraRepositorio
{
    Task<Carteira?> BloquearAsync(CarteiraId carteiraId, CancellationToken cancellationToken);

    void Adicionar(Lancamento lancamento);

    /// <summary>
    /// Inclui a carteira de um cadastro e o lançamento de abertura, se houver, na unidade de trabalho, sem gravar
    /// (specs/018-modulo-identidade, research R6).
    /// </summary>
    void AdicionarNova(Carteira carteira, Lancamento? abertura);
}
