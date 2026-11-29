using Bank.Domain.Bancos;
using Bank.Domain.Carteiras;
using Bank.Modulos.Contas.Contratos;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Application.Abstracoes;

/// <summary>Dados de leitura da carteira de um usuário.</summary>
public sealed record DadosCarteira(
    CarteiraId CarteiraId,
    UsuarioId UsuarioId,
    string NomeTitular,
    TipoConta TipoConta,
    decimal Saldo,
    string Moeda,
    DateTimeOffset AtualizadoEm,
    DadosContaBancaria ContaBancaria);

/// <summary>Consultas de leitura de carteiras (implementadas em Infrastructure).</summary>
public interface ICarteiraConsultas
{
    Task<DadosCarteira?> ObterDoUsuarioAsync(UsuarioId usuarioId, CancellationToken cancellationToken);
}
