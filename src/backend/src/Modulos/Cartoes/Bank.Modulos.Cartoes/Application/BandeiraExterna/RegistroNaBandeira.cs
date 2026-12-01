using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Domain;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cartoes.Application.BandeiraExterna;

/// <summary>Resultado de uma tentativa de registro.</summary>
internal enum ResultadoRegistro
{
    Ativado,

    /// <summary>Outro processo ativou antes (corrida entre a API e a rotina).</summary>
    JaAtivo,

    /// <summary>Sem resposta da bandeira (rede, tempo, circuito, 5xx): tente mais tarde.</summary>
    Indisponivel,

    /// <summary>A bandeira recusou os dados (409, 422): erro de dados, para diagnóstico.</summary>
    Rejeitado,
}

/// <summary>
/// Registra um cartão pendente na bandeira (specs/025-bandeira-externa, R6; FR-013 a FR-015): monta o pedido com o
/// número derivado, o limite escolhido e, para cartões antigos, o consumo guardado e as faturas em atraso; chama a
/// bandeira fora de transação e, com sucesso, ativa o cartão numa transação curta, com ele bloqueado. Na mesma
/// transação, apaga o registro inicial e marca as faturas em atraso como avisadas. Usado pela API e pela rotina.
/// </summary>
internal sealed partial class RegistroNaBandeira(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IDadosCartao dadosCartao,
    IBandeira bandeira,
    IUnidadeDeCartoes unidade,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    ILogger<RegistroNaBandeira> logger)
{
    public const string Visa = "visa";
    public const string Mastercard = "mastercard";

    public static string Rede(string codigoBandeira) => codigoBandeira == Bandeira.CodigoVisa ? Visa : Mastercard;

    /// <summary>Tenta registrar e ativar o cartão; devolve o cartão (ativo ou ainda pendente) e o resultado.</summary>
    public async Task<(Cartao? Cartao, ResultadoRegistro Resultado)> RegistrarAsync(Cartao pendente, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendente);
        if (pendente.Estado == EstadoCartao.Ativo)
        {
            return (pendente, ResultadoRegistro.JaAtivo);
        }

        var hoje = calendario.Hoje(relogio.GetUtcNow()).Data;
        var registroInicial = await cartoes.ObterRegistroInicialAsync(pendente.Id, cancellationToken);
        List<Guid> emAtraso = registroInicial is null
            ? []
            : (await faturas.ListarVencidasNaoPagasAsync(pendente.Id, hoje, cancellationToken)).Select(f => f.Id.Valor).ToList();

        var dados = dadosCartao.Recuperar(pendente);
        var pedido = new PedidoRegistroBandeira(
            pendente.Id.Valor, dados.Numero, Rede(pendente.CodigoBandeira), pendente.Validade.ToString(), pendente.LimiteTotal,
            registroInicial?.LimiteUtilizado ?? 0.00m, emAtraso);

        var resposta = await bandeira.RegistrarAsync(pedido, cancellationToken);
        if (resposta is not CartaoRegistradoNaBandeira registrado)
        {
            var causa = (resposta as BandeiraIndisponivel)?.Causa ?? "resposta-inesperada";
            if (causa is "http-409" or "http-422" or "http-400")
            {
                LogRejeitado(logger, pendente.Id.Valor, causa);
                return (pendente, ResultadoRegistro.Rejeitado);
            }

            return (pendente, ResultadoRegistro.Indisponivel);
        }

        return await AtivarAsync(pendente.Id, registrado, emAtraso, cancellationToken);
    }

    private async Task<(Cartao? Cartao, ResultadoRegistro Resultado)> AtivarAsync(
        CartaoId cartaoId, CartaoRegistradoNaBandeira registrado, List<Guid> emAtraso, CancellationToken cancellationToken)
    {
        await unidade.IniciarAsync(cancellationToken);
        try
        {
            var cartao = await cartoes.BloquearAsync(cartaoId, cancellationToken)
                ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");
            if (cartao.Estado == EstadoCartao.Ativo)
            {
                await unidade.DesfazerAsync(cancellationToken);
                return (cartao, ResultadoRegistro.JaAtivo);
            }

            var agora = relogio.AgoraEmMicrossegundos();
            cartao.Ativar(registrado.CartaoBandeiraId, registrado.Limite, agora);
            if (await cartoes.ObterRegistroInicialAsync(cartaoId, cancellationToken) is { } registro)
            {
                cartoes.Remover(registro);
            }

            if (emAtraso.Count > 0)
            {
                var hoje = calendario.Hoje(agora).Data;
                foreach (var fatura in await faturas.ListarVencidasNaoPagasAsync(cartaoId, hoje, cancellationToken))
                {
                    if (emAtraso.Contains(fatura.Id.Valor))
                    {
                        fatura.MarcarInadimplenciaAvisada(agora);
                    }
                }
            }

            await unidade.ConfirmarAsync(cancellationToken);
            LogAtivado(logger, cartaoId.Valor, registrado.CartaoBandeiraId.Valor);
            return (cartao, ResultadoRegistro.Ativado);
        }
        catch
        {
            await unidade.DesfazerAsync(CancellationToken.None);
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cartão {CartaoId} registrado na bandeira como {CartaoBandeiraId}")]
    private static partial void LogAtivado(ILogger logger, Guid cartaoId, Guid cartaoBandeiraId);

    [LoggerMessage(Level = LogLevel.Error, Message = "A bandeira rejeitou o registro do cartão {CartaoId}: {Causa}")]
    private static partial void LogRejeitado(ILogger logger, Guid cartaoId, string causa);
}

/// <summary>Resumo de uma rodada da rotina de pendentes.</summary>
internal sealed record ResumoRegistroPendentes(int Ativados, int Rejeitados, bool Interrompida);

/// <summary>
/// Rotina de cartões pendentes (specs/025-bandeira-externa, R6; FR-013, FR-015, SC-005): até o lote configurado por
/// rodada, um por vez. A bandeira indisponível encerra a rodada sem exceção; uma rejeição de dados segue para o próximo.
/// </summary>
internal sealed class RegistrarCartoesPendentes(ICartaoRepositorio cartoes, RegistroNaBandeira registro)
{
    public async Task<ResumoRegistroPendentes> ExecutarAsync(int lote, CancellationToken cancellationToken)
    {
        var (ativados, rejeitados) = (0, 0);
        foreach (var cartaoId in await cartoes.ListarPendentesAsync(lote, cancellationToken))
        {
            if (await cartoes.ObterAsync(cartaoId, cancellationToken) is not { } cartao)
            {
                continue;
            }

            switch ((await registro.RegistrarAsync(cartao, cancellationToken)).Resultado)
            {
                case ResultadoRegistro.Ativado:
                    ativados++;
                    break;
                case ResultadoRegistro.Rejeitado:
                    rejeitados++;
                    break;
                case ResultadoRegistro.Indisponivel:
                    return new ResumoRegistroPendentes(ativados, rejeitados, Interrompida: true);
            }
        }

        return new ResumoRegistroPendentes(ativados, rejeitados, Interrompida: false);
    }
}
