namespace Bank.Modulos.Cartoes.Contratos;

/// <summary>Consultas de Cartões usadas por outros contextos (specs/021-modulo-cartoes, FR-010; research R8).</summary>
public interface IConsultasCartoes
{
    /// <summary>Bandeira do catálogo (Visa, Mastercard), sem acesso ao banco; nula se o código não existir.</summary>
    BandeiraResposta? ObterBandeira(string codigo);
}
