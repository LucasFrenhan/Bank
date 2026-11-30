namespace Bank.SharedKernel.Mensageria.Persistencia;

/// <summary>
/// Histórico de migrations do núcleo antigo no <c>public</c>, num banco na main anterior à spec 024 (commit
/// <c>1918b2e</c>; specs/024-remover-nucleo-antigo, research R7 e R8). Só serve para reconhecer esse banco e pode sair
/// numa spec futura, quando não houver mais banco nessa versão.
/// </summary>
internal static class HistoricoDoNucleoAntigo
{
    public static readonly IReadOnlyCollection<string> Ids =
    [
        "20261117163212_CriarUsuariosECarteiras",
        "20261117215730_CriarTransferenciasLancamentosEOutbox",
        "20261119004640_AdicionarIndiceTransferenciasOrigemCriadoEm",
        "20261121233759_AdicionarMensageria",
        "20261123141050_AdicionarNotificacoesAuditoria",
        "20261123185853_AdicionarDadosBancariosCarteira",
        "20261124200922_AdicionarCartoesCobrancasERecebiveis",
        "20261124220931_AdicionarCodigoCobranca",
        "20261127150739_AdicionarSessoes",
        "20261128205710_RemoverDependenciasDeIdentidade",
        "20261129030555_AdicionarOrigemAosLancamentos",
        "20261129031346_DeixarDeExigirColunasAntigasDeOrigem",
        "20261129031637_RemoverColunasAntigasDeOrigem",
        "20261129033350_RemoverDependenciasDeContas",
        "20261129144148_RemoverTransferenciasDoNucleo",
        "20261129173254_RemoverFksDeCartoesParaCobrancas",
        "20261129174600_RemoverCartoesDoNucleo",
        "20261129185616_RemoverCobrancasDoNucleo",
        "20261130115244_RemoverNotificacoesDoNucleo",
    ];
}
