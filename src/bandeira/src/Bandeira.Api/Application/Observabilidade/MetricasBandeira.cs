using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Bandeira.Api.Application.Observabilidade;

/// <summary>Métricas do medidor <c>Bandeira</c> (R12). Nenhuma dimensão leva número de cartão.</summary>
internal sealed class MetricasBandeira
{
    public const string NomeMedidor = "Bandeira";
    public const string NomeFonte = "Bandeira";

    public static readonly ActivitySource Fonte = new(NomeFonte);

    private readonly Counter<long> _autorizacoes;
    private readonly Counter<long> _reservasExpiradas;
    private readonly Counter<long> _confirmacoesTardias;
    private readonly Counter<long> _avisos;
    private readonly Counter<long> _estornos;

    public MetricasBandeira(IMeterFactory fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        var medidor = fabrica.Create(NomeMedidor);
        _autorizacoes = medidor.CreateCounter<long>("bandeira.autorizacoes", description: "Autorizações decididas, por resultado e motivo");
        _reservasExpiradas = medidor.CreateCounter<long>("bandeira.reservas.expiradas", description: "Reservas desfeitas por falta de confirmação");
        _confirmacoesTardias = medidor.CreateCounter<long>("bandeira.confirmacoes.tardias", description: "Confirmações recebidas depois de a reserva ser desfeita");
        _avisos = medidor.CreateCounter<long>("bandeira.avisos", description: "Avisos de pagamento de fatura e inadimplência");
        _estornos = medidor.CreateCounter<long>("bandeira.estornos", description: "Estornos pedidos e decididos, por origem e resultado");
    }

    public void Autorizacao(string resultado, string? motivo) =>
        _autorizacoes.Add(1, new("resultado", resultado), new("motivo", motivo ?? "nenhum"));

    public void ReservaExpirada() => _reservasExpiradas.Add(1);

    public void ConfirmacaoTardia() => _confirmacoesTardias.Add(1);

    public void Aviso(string tipo, bool repetido) =>
        _avisos.Add(1, new("tipo", tipo), new("repetido", repetido));

    /// <summary><c>resultado</c>: <c>pendente</c>, <c>aprovado</c> ou <c>recusado</c> (specs/027-pagamento-parcial-estorno, R10).</summary>
    public void Estorno(string origem, string resultado) =>
        _estornos.Add(1, new("origem", origem), new("resultado", resultado));
}
