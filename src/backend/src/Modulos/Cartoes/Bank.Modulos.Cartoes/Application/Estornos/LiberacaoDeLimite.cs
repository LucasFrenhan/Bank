using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;

namespace Bank.Modulos.Cartoes.Application.Estornos;

/// <summary>
/// Liberação de limite por abatimento de estorno ou por crédito usado na apuração (specs/027-pagamento-parcial-estorno,
/// FR-018a; research R4), com o cartão bloqueado: cartão ativo avisa a bandeira pelo outbox (<c>cartoes.limite-liberado</c>);
/// cartão antigo ainda pendente abate o consumo guardado para o primeiro registro, como no pagamento de fatura. Zero não
/// gera nada.
/// </summary>
internal sealed class LiberacaoDeLimite(ICartaoRepositorio cartoes, ISaidaDeEventos saida)
{
    public async Task LiberarAsync(Cartao cartao, Guid liberacaoId, decimal valor, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cartao);
        ArgumentOutOfRangeException.ThrowIfNegative(valor);
        if (valor == 0)
        {
            return;
        }

        if (cartao.Estado == EstadoCartao.Ativo)
        {
            saida.Adicionar(LimiteLiberadoV1.Criar(cartao, liberacaoId, valor, agora));
        }
        else if (await cartoes.ObterRegistroInicialAsync(cartao.Id, cancellationToken) is { LimiteUtilizado: > 0 } registro)
        {
            registro.Abater(Math.Min(valor, registro.LimiteUtilizado));
        }
    }
}
