using Bank.Application.Abstracoes;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Microsoft.EntityFrameworkCore;

namespace Bank.Infrastructure.Persistencia;

/// <summary>
/// Leitura da carteira do usuário com os dados bancários (specs/012-dados-bancarios-carteira, FR-009). Nome e tipo de
/// conta do titular vêm do contrato de Identidade, sem join entre schemas (specs/018-modulo-identidade, research R7).
/// </summary>
internal sealed class CarteiraConsultas(BankDbContext contexto, IConsultasIdentidade identidade) : ICarteiraConsultas
{
    public async Task<DadosCarteira?> ObterDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken)
    {
        var carteira = await (
            from c in contexto.Carteiras.AsNoTracking()
            where c.UsuarioId == usuarioId
            join b in contexto.Bancos on c.CodigoBanco equals b.Codigo
            select new
            {
                c.Id,
                c.Saldo,
                c.Moeda,
                c.AtualizadoEm,
                Conta = new DadosContaBancaria(c.CodigoBanco, b.Nome, c.Agencia, c.NumeroConta, c.DigitoConta, c.TipoContaBancaria),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (carteira is null || await identidade.ObterTitularAsync(usuarioId, cancellationToken) is not { } titular)
        {
            return null;
        }

        return new DadosCarteira(
            carteira.Id, usuarioId, titular.NomeCompleto, titular.TipoConta, carteira.Saldo, carteira.Moeda, carteira.AtualizadoEm, carteira.Conta);
    }
}
