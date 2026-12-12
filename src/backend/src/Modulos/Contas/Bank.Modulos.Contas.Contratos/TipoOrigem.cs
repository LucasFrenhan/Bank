namespace Bank.Modulos.Contas.Contratos;

/// <summary>
/// Operação que gerou um lançamento, gravada em <c>tipo_origem</c> junto com <c>origem_id</c>, sem chave estrangeira
/// (specs/019-modulo-contas, FR-015; research R3). Derivado do tipo do lançamento; a abertura não tem origem.
/// </summary>
public enum TipoOrigem
{
    Transferencia = 1,
    Fatura = 2,
    Recebivel = 3,

    /// <summary>Estorno de compra: cada movimento usa um id próprio (specs/027-pagamento-parcial-estorno, R8).</summary>
    Estorno = 4,

    /// <summary>Pagamento de dívida da carteira; a origem é o id do pagamento (spec 027, R9).</summary>
    Divida = 5,
}
