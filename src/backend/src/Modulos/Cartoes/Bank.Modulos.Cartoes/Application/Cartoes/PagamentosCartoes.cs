using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>
/// Pagamento com o cartão pelo contrato de Cartões (specs/021-modulo-cartoes, FR-006, FR-007, FR-009; research R4 a R6):
/// validação dos dados, pagamento aprovado por chave e a decisão da bandeira com a autorização, o consumo do limite e a
/// compra na fatura do ciclo. Nada é gravado aqui: quem chama confirma a unidade de trabalho.
/// </summary>
internal sealed class PagamentosCartoes(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IDadosCartao dadosCartao,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas) : IPagamentosCartoes
{
    public const string CampoTitular = "nomeTitularCartao";

    public Resultado<DadosCartaoInformados> ValidarDados(string? nomeTitular, string? numero, string? validade, string? cvv)
    {
        var numeroLido = NumeroCartao.Criar(numero);
        var validadeLida = ValidadeCartao.Criar(validade);
        var cvvLido = Cvv.Criar(cvv);

        List<Erro> erros = [];
        if (string.IsNullOrWhiteSpace(nomeTitular))
        {
            erros.Add(Erro.Validacao(CampoTitular, "Informe o nome do titular do cartão."));
        }

        erros.AddRange(numeroLido.Erros);
        erros.AddRange(validadeLida.Erros);
        if (validadeLida.Sucesso && validadeLida.Valor.EstaVencida(calendario.Hoje(relogio.GetUtcNow()).Data))
        {
            erros.Add(Erro.Validacao(ValidadeCartao.Campo, "O cartão está vencido."));
        }

        erros.AddRange(cvvLido.Erros);

        return erros.Count > 0
            ? Resultado.Falha<DadosCartaoInformados>(erros)
            : Resultado.Ok(new DadosCartaoInformados(numeroLido.Valor.Valor, validadeLida.Valor.ToString(), cvvLido.Valor.Valor));
    }

    public async Task<PagamentoAprovadoCartao?> ObterAprovadoPorChaveAsync(
        UsuarioId pagador, Guid chaveIdempotencia, DadosCartaoInformados dados, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dados);

        var aprovado = await cartoes.ObterAprovadoPorChaveAsync(pagador, chaveIdempotencia, cancellationToken);
        if (aprovado is null)
        {
            return null;
        }

        var cartao = await cartoes.ObterDoUsuarioAsync(pagador, cancellationToken);
        return new PagamentoAprovadoCartao(
            aprovado.Cobranca, aprovado.Valor, aprovado.CodigoBandeira, aprovado.UltimosDigitos, aprovado.CodigoAutorizacao,
            aprovado.Estabelecimento, aprovado.Em, Conferem(cartao, dados));
    }

    public async Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!cartoes.EmTransacao)
        {
            throw new InvalidOperationException("A autorização exige a unidade de trabalho iniciada por quem chama.");
        }

        // Os dados do cartão não mudam depois da emissão: a conferência pode ficar antes do bloqueio.
        var cartaoDoPagador = await cartoes.ObterDoUsuarioAsync(pedido.PagadorUsuarioId, cancellationToken);
        var cartao = Conferem(cartaoDoPagador, pedido.Dados) ? await cartoes.BloquearAsync(cartaoDoPagador!.Id, cancellationToken) : null;

        // Relógio lido com o cartão bloqueado: a compra fica no dia certo mesmo na virada (spec 014, research R6).
        var agora = relogio.AgoraEmMicrossegundos();
        var hoje = calendario.Hoje(agora).Data;

        var temVencida = cartao is not null && await faturas.ExisteVencidaAsync(cartao.Id, hoje, cancellationToken);
        if (AutorizadorBandeira.Decidir(cartao is not null, temVencida, cartao?.LimiteDisponivel ?? 0m, pedido.Valor) is { } motivo)
        {
            var numero = NumeroCartao.Criar(pedido.Dados.Numero).Valor;
            var recusa = AutorizacaoCartao.Recusar(
                pedido.Cobranca, pedido.Valor, pedido.PagadorUsuarioId, cartao?.Id, numero, motivo, pedido.ChaveIdempotencia, agora);
            cartoes.Adicionar(recusa);
            metricas.RegistrarAutorizacao(recusa);
            return new DecisaoBandeira(ResultadoDecisao.Recusada, motivo, recusa.CodigoBandeira, recusa.UltimosDigitos, null, null, hoje, agora);
        }

        var limite = cartao!.ConsumirLimite(pedido.Valor);
        if (!limite.Sucesso)
        {
            throw new InvalidOperationException("A bandeira aprovou um pagamento que o limite do cartão recusou.");
        }

        var (fatura, dataCompra) = await ObterFaturaAsync(cartao.Id, hoje, agora, cancellationToken);
        var autorizacao = AutorizacaoCartao.Aprovar(pedido.Cobranca, pedido.Valor, cartao, pedido.ChaveIdempotencia, agora);
        cartoes.Adicionar(autorizacao);
        cartoes.Adicionar(CompraCartao.De(autorizacao, pedido.Cobranca, pedido.Descricao, pedido.Valor, fatura, pedido.Estabelecimento, dataCompra, agora));
        metricas.RegistrarAutorizacao(autorizacao);

        return new DecisaoBandeira(
            ResultadoDecisao.Aprovada, null, autorizacao.CodigoBandeira, autorizacao.UltimosDigitos, autorizacao.CodigoAutorizacao,
            cartao.Id.Valor, dataCompra, agora);
    }

    /// <summary>Os dados informados são do cartão do pagador (comparação em tempo constante no <see cref="IDadosCartao"/>).</summary>
    private bool Conferem(Cartao? cartao, DadosCartaoInformados dados) =>
        cartao is not null
        && dadosCartao.Conferem(
            cartao, NumeroCartao.Criar(dados.Numero).Valor, ValidadeCartao.Criar(dados.Validade).Valor, Cvv.Criar(dados.Cvv).Valor);

    /// <summary>
    /// Fatura do ciclo da compra. Se ela já foi liberada (relógio desta instância atrasado), a compra vai para o
    /// primeiro dia do ciclo seguinte (spec 014, research R6).
    /// </summary>
    private async Task<(Fatura Fatura, DateOnly DataCompra)> ObterFaturaAsync(CartaoId cartaoId, DateOnly hoje, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var dataCompra = hoje;
        while (true)
        {
            var competencia = CompetenciaFatura.De(dataCompra);
            var fatura = await faturas.ObterOuAbrirAsync(cartaoId, competencia, agora, cancellationToken);
            if (fatura.LiberadaEm is null)
            {
                return (fatura, dataCompra);
            }

            dataCompra = competencia.Fechamento.AddDays(1);
        }
    }
}

