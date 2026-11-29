using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Cobrancas.Domain;
using Bank.SharedKernel.Aplicacao;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bank.Modulos.Cobrancas.Infrastructure.Persistencia;

/// <summary>
/// Cobranças e pagamento aprovado (specs/014-cartao-credito-cobrancas, FR-018, FR-021): o recebível vai ao contexto e o
/// evento <c>cobranca.paga</c> à saída de eventos, na mesma unidade de trabalho (specs/022-modulo-cobrancas, research R5).
/// </summary>
internal sealed class CobrancaRepositorio(CobrancasDbContext contexto, ISaidaDeEventos saida) : ICobrancaRepositorio
{
    public const string ArquivoBloqueio = "Consultas/BloquearCobranca.sql";

    public void Adicionar(Cobranca cobranca) => contexto.Cobrancas.Add(cobranca);

    public async Task<Cobranca?> BloquearAsync(CobrancaId cobrancaId, CancellationToken cancellationToken)
    {
        var cobrancas = await contexto.Cobrancas
            .FromSqlRaw(SqlCobrancas.Ler(ArquivoBloqueio), new NpgsqlParameter("id", cobrancaId.Valor))
            .ToListAsync(cancellationToken);
        return cobrancas.SingleOrDefault();
    }

    public void Adicionar(ExecucaoPagamento execucao)
    {
        ArgumentNullException.ThrowIfNull(execucao);

        contexto.Recebiveis.Add(execucao.Recebivel);
        saida.Adicionar(EventoIntegracaoCobranca.De(execucao.Evento));
    }
}
