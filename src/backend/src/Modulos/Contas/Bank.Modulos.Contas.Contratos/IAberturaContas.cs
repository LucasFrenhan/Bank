using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Contas.Contratos;

public sealed record NovaConta(UsuarioId UsuarioId, TipoConta TipoConta, DateTimeOffset CriadoEm);

public sealed record ContaAberta(CarteiraId CarteiraId, decimal Saldo, string Moeda);

/// <summary>
/// Abertura de conta no cadastro (specs/019-modulo-contas, FR-010; research R7): próximo número da sequência, conta
/// corrente 001/0001, carteira com o saldo de demonstração do perfil e lançamento de abertura (se saldo &gt; 0),
/// acrescentados à unidade de trabalho de quem chama, sem gravar. Exige unidade de trabalho iniciada.
/// </summary>
public interface IAberturaContas
{
    Task<ContaAberta> AbrirAsync(NovaConta novaConta, CancellationToken cancellationToken);
}
