namespace Bank.Modulos.Cartoes.Domain;

/// <summary>O que o banco fez com um aviso de estorno da bandeira. Gravado pelo nome.</summary>
internal enum ResultadoAvisoEstorno
{
    Aplicado = 1,
    Ignorado = 2,
    CompraDesconhecida = 3,
}

/// <summary>
/// Aviso de estorno já processado (specs/027-pagamento-parcial-estorno, research R6, R7; data-model §1): a chave é o id
/// do aviso na bandeira, e barra o reprocessamento da entrega repetida.
/// </summary>
internal sealed class AvisoEstorno
{
    private AvisoEstorno()
    {
    }

    public AvisoEstornoBandeiraId AvisoId { get; private set; }

    /// <summary><c>estorno-aprovado</c> ou <c>estorno-recusado</c>.</summary>
    public string Tipo { get; private set; } = string.Empty;

    public AutorizacaoBandeiraId AutorizacaoBandeiraId { get; private set; }

    public EstornoBandeiraId EstornoBandeiraId { get; private set; }

    public ResultadoAvisoEstorno Resultado { get; private set; }

    public DateTimeOffset RecebidoEm { get; private set; }

    public static AvisoEstorno Registrar(
        AvisoEstornoBandeiraId avisoId, string tipo, AutorizacaoBandeiraId autorizacao, EstornoBandeiraId estornoBandeiraId, ResultadoAvisoEstorno resultado, DateTimeOffset agora)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tipo);
        return new()
        {
            AvisoId = avisoId,
            Tipo = tipo,
            AutorizacaoBandeiraId = autorizacao,
            EstornoBandeiraId = estornoBandeiraId,
            Resultado = resultado,
            RecebidoEm = agora,
        };
    }
}
