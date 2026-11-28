using System.Data;
using System.Data.Common;
using Bank.SharedKernel.Aplicacao;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bank.SharedKernel.Infrastructure.Persistencia;

/// <summary>
/// Transação <c>ReadCommitted</c> única sobre a conexão do escopo, compartilhada por todos os contextos de dados
/// inscritos (specs/018-modulo-identidade, research R2; contracts/unidade-de-trabalho.md). Mantém as regras de estado
/// da unidade de trabalho anterior (specs/014-cartao-credito-cobrancas, research R9).
/// </summary>
internal sealed class UnidadeDeTrabalhoCompartilhada(
    NpgsqlConnection conexao,
    IEnumerable<IParticipanteUnidadeDeTrabalho> participantes) : IUnidadeDeTrabalho, IAsyncDisposable
{
    private readonly IReadOnlyList<DbContext> _contextos = [.. participantes.Select(p => p.Contexto)];
    private DbTransaction? _transacao;

    public async Task IniciarAsync(CancellationToken cancellationToken)
    {
        if (_transacao is not null)
        {
            throw new InvalidOperationException("Já existe uma transação em andamento.");
        }

        if (conexao.State != ConnectionState.Open)
        {
            await conexao.OpenAsync(cancellationToken);
        }

        _transacao = await conexao.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        foreach (var contexto in _contextos)
        {
            await contexto.Database.UseTransactionAsync(_transacao, cancellationToken);
        }
    }

    public async Task<Confirmacao> ConfirmarAsync(CancellationToken cancellationToken)
    {
        if (_transacao is null)
        {
            throw new InvalidOperationException("Não há transação para confirmar.");
        }

        try
        {
            foreach (var contexto in _contextos)
            {
                await contexto.SaveChangesAsync(cancellationToken);
            }

            await _transacao.CommitAsync(cancellationToken);
            await EncerrarAsync();
            LimparRastreamento();
            return Confirmacao.Ok;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violacao)
        {
            await DesfazerAsync(cancellationToken);
            return Confirmacao.Duplicidade(violacao.ConstraintName ?? "desconhecida");
        }
    }

    public async Task DesfazerAsync(CancellationToken cancellationToken)
    {
        if (_transacao is not null)
        {
            await _transacao.RollbackAsync(cancellationToken);
            await EncerrarAsync();
        }

        LimparRastreamento();
    }

    public async ValueTask DisposeAsync() => await EncerrarAsync();

    private void LimparRastreamento()
    {
        foreach (var contexto in _contextos)
        {
            contexto.ChangeTracker.Clear();
        }
    }

    private async Task EncerrarAsync()
    {
        if (_transacao is null)
        {
            return;
        }

        foreach (var contexto in _contextos)
        {
            await contexto.Database.UseTransactionAsync(null);
        }

        await _transacao.DisposeAsync();
        _transacao = null;
    }
}
