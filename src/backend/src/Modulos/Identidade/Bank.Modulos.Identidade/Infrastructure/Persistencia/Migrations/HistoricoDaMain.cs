namespace Bank.Modulos.Identidade.Infrastructure.Persistencia.Migrations;

/// <summary>
/// Histórico de migrations de Identidade num banco na main anterior à spec 024 (commit <c>1918b2e</c>), trocado pela
/// <c>Inicial</c> na conversão (specs/024-remover-nucleo-antigo, research R7 e R8). Pode sair numa spec futura, quando
/// não houver mais banco nessa versão.
/// </summary>
internal static class HistoricoDaMain
{
    public static readonly IReadOnlyCollection<string> Ids =
    [
        "20261128205743_LinhaDeBase",
        "20261128211622_MoverParaSchemaIdentidade",
    ];
}
