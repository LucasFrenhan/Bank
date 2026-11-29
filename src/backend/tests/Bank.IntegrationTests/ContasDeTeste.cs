using Bank.Modulos.Contas.Infrastructure.Persistencia;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Contas.Domain.Bancos;
using Microsoft.EntityFrameworkCore;

namespace Bank.IntegrationTests;

/// <summary>
/// Dados bancários para usuários gravados direto pelo contexto nos testes (spec 012): usa a
/// sequence real para não colidir com os cadastros feitos pela API. SQL só de teste.
/// </summary>
internal static class ContasDeTeste
{
    public static async Task<ContaBancaria> ProximaCorrenteAsync(ContasDbContext contexto, CancellationToken cancellationToken)
    {
        var numero = await contexto.Database
            .SqlQueryRaw<long>("SELECT nextval('" + ContasDbContext.Schema + "." + ContasDbContext.SequenceNumeroConta + "') AS \"Value\"")
            .SingleAsync(cancellationToken);
        return ContaBancaria.Nova(Banco.OneBank, ContaBancaria.AgenciaPadrao, numero, TipoContaBancaria.ContaCorrente);
    }
}
