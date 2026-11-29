using Bank.Modulos.Contas.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Bancos;
using Bank.Modulos.Contas.Domain.Carteiras;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.Extensions.Options;

namespace Bank.Modulos.Contas.Application.Abertura;

/// <summary>
/// Abertura de conta no cadastro (specs/019-modulo-contas, FR-010; research R7), com as regras que antes estavam no
/// cadastro (specs/012-dados-bancarios-carteira, FR-005, FR-006; specs/006-transferencias, FR-016): conta corrente no
/// banco 001, agência 0001, com o próximo número da sequência; carteira com o saldo de demonstração do perfil; lançamento
/// de abertura quando o saldo é maior que zero. Tudo entra na unidade de trabalho de quem chama, sem gravar.
/// </summary>
internal sealed class AberturaContas(
    IGeradorNumeroConta geradorNumeroConta,
    ICarteiraRepositorio carteiras,
    IOptions<SaldoInicialOptions> saldoInicial) : IAberturaContas
{
    public async Task<ContaAberta> AbrirAsync(NovaConta novaConta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(novaConta);
        if (!carteiras.EmTransacao)
        {
            throw new InvalidOperationException("A abertura de conta exige uma unidade de trabalho iniciada.");
        }

        var saldo = novaConta.TipoConta == TipoConta.PessoaFisica
            ? saldoInicial.Value.PessoaFisica
            : saldoInicial.Value.PessoaJuridica;

        var numeroConta = await geradorNumeroConta.ProximoAsync(cancellationToken);
        var conta = ContaBancaria.Nova(Banco.OneBank, ContaBancaria.AgenciaPadrao, numeroConta, TipoContaBancaria.ContaCorrente);
        var carteira = Carteira.Criar(novaConta.UsuarioId, conta, saldo, novaConta.CriadoEm);

        // Saldo de demonstração coberto por um lançamento, gravado junto (specs/006-transferencias, FR-016).
        var abertura = carteira.Saldo > 0 ? Lancamento.Abertura(carteira.Id, carteira.Saldo, novaConta.CriadoEm) : null;
        carteiras.AdicionarNova(carteira, abertura);

        return new ContaAberta(carteira.Id, carteira.Saldo, carteira.Moeda);
    }
}
