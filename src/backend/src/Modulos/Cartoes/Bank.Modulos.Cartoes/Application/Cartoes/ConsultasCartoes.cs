using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>Bandeiras do catálogo em memória, sem acesso ao banco (specs/021-modulo-cartoes, FR-010; research R8).</summary>
internal sealed class ConsultasCartoes : IConsultasCartoes
{
    public BandeiraResposta? ObterBandeira(string codigo) =>
        Bandeira.DeCodigo(codigo) is { } bandeira ? new BandeiraResposta(bandeira.Codigo, bandeira.Nome) : null;
}
