using Bandeira.Api.Application.Abstracoes;
using Bandeira.Api.Application.Idempotencia;
using Bandeira.Api.Domain;
using Bandeira.Api.Domain.Comum;
using Microsoft.Extensions.Logging;

namespace Bandeira.Api.Application.Cartoes;

/// <summary>Corpo de <c>POST /v1/cartoes</c>. O <see cref="ToString"/> não mostra o número.</summary>
internal sealed record PedidoRegistro(
    string? Numero,
    string? Rede,
    string? Validade,
    decimal? LimiteTotal,
    decimal? LimiteUtilizado,
    string? Moeda,
    IReadOnlyList<Guid>? FaturasEmAtraso)
{
    public override string ToString() =>
        $"PedidoRegistro {{ Numero = ****{(Numero is { Length: >= 4 } n ? n[^4..] : string.Empty)}, Rede = {Rede}, LimiteTotal = {LimiteTotal} }}";
}

internal sealed record CartaoRegistrado(CartaoBandeira Cartao, bool Criado);

/// <summary>
/// Registro do cartão (FR-003, FR-015). A mesma (emissor, chave) com o mesmo corpo devolve o registro
/// atual; com outro corpo, <c>idempotencia-divergente</c>. Número já registrado com outra chave,
/// <c>numero-ja-registrado</c>.
/// </summary>
internal sealed partial class RegistrarCartao(
    ICartaoBandeiraRepositorio cartoes,
    IUnidadeDeTrabalho unidade,
    IImpressaoNumero impressao,
    TimeProvider relogio,
    ILogger<RegistrarCartao> logger)
{
    public async Task<Resultado<CartaoRegistrado>> ExecutarAsync(string emissor, Guid chave, PedidoRegistro pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Validar(pedido) is { } invalido)
        {
            return invalido;
        }

        var numero = pedido.Numero!;
        var impressaoNumero = impressao.Calcular(numero);
        var limiteUtilizado = pedido.LimiteUtilizado ?? 0.00m;
        var faturas = pedido.FaturasEmAtraso ?? [];
        var hash = HashRequisicao.Calcular(impressaoNumero, pedido.Rede, pedido.Validade, pedido.LimiteTotal, limiteUtilizado, pedido.Moeda, faturas);

        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                var resultado = await unidade.EmTransacaoAsync(
                    ct => RegistrarAsync(emissor, chave, hash, impressaoNumero, numero, pedido, limiteUtilizado, faturas, ct),
                    cancellationToken);
                if (resultado.Valor is { Criado: true } registrado && logger.IsEnabled(LogLevel.Information))
                {
                    var rede = registrado.Cartao.Rede.Codigo();
                    LogRegistrado(logger, registrado.Cartao.Id, rede, registrado.Cartao.UltimosDigitos);
                }

                return resultado;
            }
            catch (ViolacaoUnicidadeException) when (tentativa == 1)
            {
                // Outra requisição registrou a mesma chave (ou o mesmo número) agora: a segunda volta enxerga o registro.
            }
        }
    }

    private async Task<Resultado<CartaoRegistrado>> RegistrarAsync(
        string emissor, Guid chave, string hash, string impressaoNumero, string numero, PedidoRegistro pedido,
        decimal limiteUtilizado, IReadOnlyList<Guid> faturas, CancellationToken cancellationToken)
    {
        if (await cartoes.ObterPorChaveRegistroAsync(emissor, chave, cancellationToken) is { } existente)
        {
            return existente.HashRequisicaoRegistro == hash
                ? new CartaoRegistrado(existente, Criado: false)
                : ErrosBandeira.IdempotenciaDivergente;
        }

        if (await cartoes.ExisteImpressaoAsync(impressaoNumero, cancellationToken))
        {
            return ErrosBandeira.NumeroJaRegistrado;
        }

        var agora = relogio.GetUtcNow();
        var cartao = CartaoBandeira.Registrar(
            CartaoBandeiraId.Novo(agora), emissor, chave, hash, impressaoNumero, numero[^4..],
            Redes.DeCodigo(pedido.Rede)!.Value, pedido.Validade!, pedido.LimiteTotal!.Value, limiteUtilizado,
            faturas.Select(FaturaEmissorId.De), agora);
        cartoes.Adicionar(cartao);
        return new CartaoRegistrado(cartao, Criado: true);
    }

    private static Erro? Validar(PedidoRegistro pedido)
    {
        var validacao = new Validacao();
        validacao.Exigir(Validacao.NumeroValido(pedido.Numero), "numero", "Informe os 16 dígitos do número.");
        var rede = Redes.DeCodigo(pedido.Rede);
        validacao.Exigir(rede is not null, "rede", "Use visa ou mastercard.");
        validacao.Exigir(
            rede is null || !Validacao.NumeroValido(pedido.Numero) || Redes.DoNumero(pedido.Numero) == rede,
            "rede",
            "A rede não corresponde ao primeiro dígito do número.");
        validacao.Exigir(Validacao.ValidadeValida(pedido.Validade), "validade", "Use MM/AA.");
        validacao.ExigirValor(pedido.LimiteTotal, "limiteTotal");
        validacao.Exigir(pedido.LimiteUtilizado is null or >= 0, "limiteUtilizado", "Não pode ser negativo.");
        validacao.Exigir(pedido.LimiteUtilizado is null || Validacao.DuasCasas(pedido.LimiteUtilizado.Value), "limiteUtilizado", "Use no máximo 2 casas decimais.");
        validacao.ExigirMoeda(pedido.Moeda);
        return validacao.Valida ? null : validacao.ParaErro();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Cartão {CartaoId} registrado ({Rede}, final {UltimosDigitos})")]
    private static partial void LogRegistrado(ILogger logger, CartaoBandeiraId cartaoId, string rede, string ultimosDigitos);
}

/// <summary>Consulta do cartão (FR-010): só o emissor dono enxerga.</summary>
internal sealed class ConsultarCartao(ICartaoBandeiraRepositorio cartoes)
{
    public async Task<Resultado<CartaoBandeira>> ExecutarAsync(string emissor, CartaoBandeiraId id, CancellationToken cancellationToken) =>
        await cartoes.ObterAsync(id, emissor, cancellationToken) is { } cartao
            ? cartao
            : ErrosBandeira.CartaoNaoEncontrado;
}
