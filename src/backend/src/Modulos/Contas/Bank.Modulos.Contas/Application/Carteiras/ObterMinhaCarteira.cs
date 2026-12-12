using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Contas.Application.Carteiras;

/// <summary>Carteira do titular com o nome e o tipo de conta vindos de Identidade (antes, <c>DadosCarteira</c>).</summary>
internal sealed record MinhaCarteira(
    CarteiraId CarteiraId,
    UsuarioId UsuarioId,
    string NomeTitular,
    TipoConta TipoConta,
    decimal Saldo,
    string Moeda,
    DateTimeOffset AtualizadoEm,
    DadosContaBancaria ContaBancaria,
    decimal DividaEmAberto = 0m);

/// <summary>
/// Caso de uso de consulta da própria carteira (spec 003, US3, FR-022): dados de Contas compostos com o titular pelo
/// contrato de Identidade, sem join entre schemas (specs/019-modulo-contas, research R10). Sem carteira ou sem titular,
/// carteira não encontrada, como antes.
/// </summary>
internal sealed class ObterMinhaCarteira(IConsultasContas contas, IConsultasIdentidade identidade)
{
    public async Task<Resultado<MinhaCarteira>> ExecutarAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        if (await contas.ObterCarteiraDoUsuarioAsync(usuarioId, cancellationToken) is not { } carteira
            || await identidade.ObterTitularAsync(usuarioId, cancellationToken) is not { } titular)
        {
            return Resultado.Falha<MinhaCarteira>(ErrosContas.CarteiraNaoEncontrada);
        }

        return Resultado.Ok(new MinhaCarteira(
            carteira.CarteiraId,
            usuarioId,
            titular.NomeCompleto,
            titular.TipoConta,
            Dinheiro.NormalizarEscala(carteira.Saldo),
            carteira.Moeda,
            carteira.AtualizadoEm,
            carteira.ContaBancaria,
            Dinheiro.NormalizarEscala(carteira.DividaEmAberto)));
    }
}
