using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cobrancas.Application.Abstracoes;
using Bank.Modulos.Cobrancas.Application.Cobrancas;
using Bank.Modulos.Cobrancas.Domain;
using Bank.Modulos.Identidade.Contratos;

namespace Bank.Modulos.Cobrancas.Application.Estornos;

/// <summary>O estorno mais recente da cobrança, como o emissor e o pagador o veem.</summary>
/// <param name="ValorDebitado">Só para o emissor; nulo se nada foi debitado.</param>
internal sealed record EstornoNaCobranca(
    EstadoEstorno Estado, OrigemEstorno Origem, string? Motivo, DateTimeOffset SolicitadoEm, DateTimeOffset? DecididoEm, decimal? ValorDebitado);

/// <summary>Se o emissor pode pedir o estorno agora e quanto seria debitado (specs/027-pagamento-parcial-estorno, US4).</summary>
/// <param name="Motivo">Código do erro que o pedido daria, quando indisponível.</param>
/// <param name="ValorADebitar">Só se disponível: 0 com o recebível pendente, senão o que o cobrador recebeu.</param>
internal sealed record DisponibilidadeEstorno(bool Disponivel, string? Motivo, decimal? ValorADebitar);

/// <summary>
/// Completa a cobrança com o estorno (emissor e pagador) e a disponibilidade dele (só o emissor)
/// (specs/027-pagamento-parcial-estorno, contracts/bank-api.md, "GET de cobranças").
/// </summary>
internal sealed class InformacoesEstorno(IEstornosCartoes estornos, ICobrancaConsultas consultas)
{
    public async Task<DetalheCobranca> CompletarAsync(UsuarioId quemConsulta, DetalheCobranca detalhe, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(detalhe);
        return (await CompletarAsync(quemConsulta, [detalhe], cancellationToken))[0];
    }

    public async Task<IReadOnlyList<DetalheCobranca>> CompletarAsync(
        UsuarioId quemConsulta, IReadOnlyList<DetalheCobranca> detalhes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(detalhes);
        var pagas = detalhes
            .Where(d => d.Dados.Status == StatusCobranca.Paga && (d.Dados.LojistaUsuarioId == quemConsulta || d.Dados.PagadorUsuarioId == quemConsulta))
            .Select(d => d.Dados.CobrancaId)
            .ToList();
        var doCartao = pagas.Count == 0
            ? new Dictionary<ReferenciaCobranca, EstornoDaCobranca>()
            : await estornos.ObterAsync([.. pagas.Select(id => ReferenciaCobranca.De(id.Valor))], cancellationToken);
        var doCobrador = pagas.Count == 0
            ? new Dictionary<Contratos.CobrancaId, DadosEstornoCobrador>()
            : await consultas.ObterDadosEstornoAsync(pagas, cancellationToken);

        var completos = new List<DetalheCobranca>(detalhes.Count);
        foreach (var detalhe in detalhes)
        {
            var dados = detalhe.Dados;
            var ehEmissor = dados.LojistaUsuarioId == quemConsulta;
            if (!ehEmissor && dados.PagadorUsuarioId != quemConsulta)
            {
                completos.Add(detalhe);
                continue;
            }

            var cobrador = doCobrador.GetValueOrDefault(dados.CobrancaId);
            var estorno = doCartao.GetValueOrDefault(ReferenciaCobranca.De(dados.CobrancaId.Valor));
            completos.Add(detalhe with
            {
                Estorno = estorno is null
                    ? null
                    : new EstornoNaCobranca(
                        estorno.Estado, estorno.Origem, estorno.Motivo, estorno.SolicitadoEm, estorno.DecididoEm,
                        ehEmissor && cobrador?.Debitados.GetValueOrDefault(estorno.Id.Valor) is > 0 and var debitado ? debitado : null),
                EstornoDisponivel = ehEmissor ? await DisponibilidadeAsync(dados, cobrador, cancellationToken) : null,
            });
        }

        return completos;
    }

    private async Task<DisponibilidadeEstorno> DisponibilidadeAsync(DadosCobranca dados, DadosEstornoCobrador? cobrador, CancellationToken cancellationToken)
    {
        if (dados.Status != StatusCobranca.Paga || cobrador is null)
        {
            return new DisponibilidadeEstorno(false, ErrosCartoes.CobrancaNaoEstornavel.Codigo, null);
        }

        var erro = await estornos.VerificarAsync(ReferenciaCobranca.De(dados.CobrancaId.Valor), cancellationToken);
        return erro is null
            ? new DisponibilidadeEstorno(true, null, cobrador.ValorRecebido)
            : new DisponibilidadeEstorno(false, erro.Codigo, null);
    }
}
