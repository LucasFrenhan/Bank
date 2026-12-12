using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;

namespace Bandeira.Api.Application.Estornos;

internal sealed record AvisosEstornoListados(IReadOnlyList<AvisoEstornoLido> Avisos);

/// <summary>
/// Avisos de decisão ainda não recebidos pelo emissor (specs/027-pagamento-parcial-estorno, research R6), do mais antigo
/// para o mais novo. <c>limite</c> de 1 a <see cref="LimiteMaximo"/>.
/// </summary>
internal sealed class ListarAvisosEstorno(IEstornoRepositorio estornos)
{
    public const int LimitePadrao = 50;
    public const int LimiteMaximo = 200;

    public async Task<Resultado<AvisosEstornoListados>> ExecutarAsync(string emissor, int? limite, CancellationToken cancellationToken)
    {
        var validacao = new Validacao();
        validacao.Exigir(limite is null or >= 1 and <= LimiteMaximo, "limite", $"Use um limite de 1 a {LimiteMaximo}.");
        if (!validacao.Valida)
        {
            return validacao.ParaErro();
        }

        return new AvisosEstornoListados(await estornos.ListarAvisosAsync(emissor, limite ?? LimitePadrao, cancellationToken));
    }
}

/// <summary>
/// Confirmação de recebimento de um aviso (research R6): o aviso sai da lista. Repetir não muda nada; aviso de outro
/// emissor → <c>aviso-nao-encontrado</c>.
/// </summary>
internal sealed class ConfirmarRecebimentoAviso(IEstornoRepositorio estornos, IUnidadeDeTrabalho unidade, TimeProvider relogio)
{
    public Task<Resultado<bool>> ExecutarAsync(string emissor, AvisoEstornoId id, CancellationToken cancellationToken) =>
        unidade.EmTransacaoAsync<Resultado<bool>>(
            async ct => await estornos.ObterAvisoAsync(id, emissor, ct) is { } aviso
                ? aviso.ConfirmarRecebimento(relogio.GetUtcNow())
                : ErrosBandeira.AvisoNaoEncontrado,
            cancellationToken);
}
