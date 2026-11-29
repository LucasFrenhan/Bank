using Bank.Domain.Cartoes;
using Bank.Modulos.Cartoes.Contratos;

namespace Bank.Application.Cartoes;

/// <summary>Bandeiras do catálogo em memória, sem acesso ao banco (specs/021-modulo-cartoes, FR-010; research R8).</summary>
public sealed class ConsultasCartoes : IConsultasCartoes
{
    public BandeiraResposta? ObterBandeira(string codigo) =>
        Bandeira.DeCodigo(codigo) is { } bandeira ? new BandeiraResposta(bandeira.Codigo, bandeira.Nome) : null;
}
