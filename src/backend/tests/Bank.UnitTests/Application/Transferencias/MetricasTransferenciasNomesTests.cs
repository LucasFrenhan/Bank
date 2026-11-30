using System.Diagnostics.Metrics;
using Bank.Modulos.Notificacoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Identidade.Contratos;
using Bank.Modulos.Transferencias.Application.Observabilidade;
using Bank.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Bank.UnitTests.Application.Transferencias;

/// <summary>
/// Nomes externos das métricas de transferência, por texto literal (specs/020-modulo-transferencias, FR-005 e SC-002):
/// medidor, instrumentos, unidades e chaves de tag não mudam com a extração do módulo.
/// </summary>
public class MetricasTransferenciasNomesTests
{
    [Fact]
    public void MedidorEInstrumentos_ComOsNomesDeAntes()
    {
        using var provedor = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var fabrica = provedor.GetRequiredService<IMeterFactory>();
        var publicados = new List<(string Medidor, string Nome, string? Unidade)>();
        using var ouvinte = new MeterListener
        {
            // Só os medidores desta fábrica: outros testes criam o mesmo medidor em paralelo.
            InstrumentPublished = (instrumento, _) =>
            {
                if (ReferenceEquals(instrumento.Meter.Scope, fabrica))
                {
                    publicados.Add((instrumento.Meter.Name, instrumento.Name, instrumento.Unit));
                }
            },
        };
        ouvinte.Start();

        _ = new MetricasTransferencias(fabrica);

        Assert.Equal(
            [
                ("Bank.Transferencias", "bank.transferencias.concluidas", "{transferencia}"),
                ("Bank.Transferencias", "bank.transferencias.consultas", "{consulta}"),
                ("Bank.Transferencias", "bank.transferencias.destinatario.consultas", "{consulta}"),
                ("Bank.Transferencias", "bank.transferencias.limites.consultas", "{consulta}"),
                ("Bank.Transferencias", "bank.transferencias.recusadas", "{transferencia}"),
                ("Bank.Transferencias", "bank.transferencias.replays", "{requisicao}"),
                ("Bank.Transferencias", "bank.transferencias.valor", "BRL"),
            ],
            publicados.OrderBy(p => p.Nome, StringComparer.Ordinal));
    }

    [Fact]
    public void Tags_ComAsChavesDeAntes()
    {
        using var capturadas = new MetricasCapturadasBase(f => new MetricasTransferencias(f));
        var metricas = (MetricasTransferencias)capturadas.Instancia;

        metricas.RegistrarConcluida(TipoConta.PessoaJuridica, 10m);
        metricas.RegistrarRecusa(new Erro("limite-excedido", "x", TipoErro.RegraDeNegocio, Detalhes: new Dictionary<string, object?> { ["tipoLimite"] = "Diario" }));
        metricas.RegistrarRecusa("saldo-insuficiente");
        metricas.RegistrarReplay();
        metricas.RegistrarConsultaDestinatario("encontrado");
        metricas.RegistrarConsulta("encontrada");
        metricas.RegistrarConsultaLimites("consultada");

        Assert.Equal(
            [
                "bank.transferencias.concluidas:tipo_destino=PessoaJuridica",
                "bank.transferencias.valor:tipo_destino=PessoaJuridica",
                "bank.transferencias.recusadas:motivo=limite-excedido,tipo_limite=Diario",
                "bank.transferencias.recusadas:motivo=saldo-insuficiente",
                "bank.transferencias.replays:",
                "bank.transferencias.destinatario.consultas:resultado=encontrado",
                "bank.transferencias.consultas:resultado=encontrada",
                "bank.transferencias.limites.consultas:resultado=consultada",
            ],
            capturadas.Medicoes.Select(m => $"{m.Nome}:{string.Join(',', m.Tags.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"{t.Key}={t.Value}"))}"));
    }
}
