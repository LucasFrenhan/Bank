using Bank.Modulos.Cartoes.Application.Abstracoes;
using Bank.Modulos.Cartoes.Application.BandeiraExterna;
using Bank.Modulos.Cartoes.Application.BandeiraExterna.Eventos;
using Bank.Modulos.Cartoes.Application.Observabilidade;
using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;
using Bank.SharedKernel.Aplicacao;
using Bank.SharedKernel.Calendario;
using Microsoft.Extensions.Logging;

namespace Bank.Modulos.Cartoes.Application.Cartoes;

/// <summary>
/// Pagamento com o cartão pelo contrato de Cartões (specs/021-modulo-cartoes, FR-006, FR-007, FR-009; research R4 a R6):
/// validação dos dados, pagamento aprovado por chave e a decisão da bandeira externa (specs/025-bandeira-externa, R4)
/// com a autorização, a compra, as parcelas lançadas nas faturas das competências (specs/026-parcelamento-compras, R1) e o
/// evento <c>cartoes.compra-registrada</c>. Nada é gravado aqui: quem chama confirma a unidade de trabalho.
/// </summary>
internal sealed partial class PagamentosCartoes(
    ICartaoRepositorio cartoes,
    IFaturaRepositorio faturas,
    IDadosCartao dadosCartao,
    IBandeira bandeira,
    ISaidaDeEventos saida,
    CalendarioBrasilia calendario,
    TimeProvider relogio,
    MetricasCartoes metricas,
    ILogger<PagamentosCartoes> logger) : IPagamentosCartoes
{
    public const string CampoTitular = "nomeTitularCartao";

    /// <summary>Tamanho máximo do estabelecimento no contrato da bandeira (contracts/bandeira-api.md).</summary>
    public const int TamanhoMaximoEstabelecimento = 120;

    /// <summary>O nome do lojista pode ter até 150 caracteres; a bandeira aceita 120 (o restante é cortado).</summary>
    public static string EstabelecimentoNaBandeira(string estabelecimento) =>
        estabelecimento.Length <= TamanhoMaximoEstabelecimento ? estabelecimento : estabelecimento[..TamanhoMaximoEstabelecimento].TrimEnd();

    /// <summary>Namespace UUIDv5 das chaves de autorização enviadas à bandeira. Fixo: trocá-lo quebra a idempotência.</summary>
    public static readonly Guid NamespaceChaves = new("6c2f9a1e-4b7d-5e3c-9a8f-0d1e2c3b4a59");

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

    public Resultado<int> ValidarParcelas(decimal valor, int? parcelas)
    {
        var plano = PlanoParcelamento.Criar(valor, parcelas ?? 1);
        return plano.Sucesso ? Resultado.Ok(plano.Valor.Parcelas) : Resultado.Falha<int>(plano.Erros);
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
            aprovado.Estabelecimento, aprovado.Em, Conferem(cartao, dados), aprovado.Parcelas, aprovado.Total);
    }

    public async Task<PagamentoAprovadoCartao?> ObterAprovadoDoTitularPorChaveAsync(
        UsuarioId pagador, Guid chaveIdempotencia, CancellationToken cancellationToken)
    {
        var aprovado = await cartoes.ObterAprovadoPorChaveAsync(pagador, chaveIdempotencia, cancellationToken);
        return aprovado is null
            ? null
            : new PagamentoAprovadoCartao(
                aprovado.Cobranca, aprovado.Valor, aprovado.CodigoBandeira, aprovado.UltimosDigitos, aprovado.CodigoAutorizacao,
                aprovado.Estabelecimento, aprovado.Em, DadosConferem: true, aprovado.Parcelas, aprovado.Total);
    }

    public async Task<DecisaoBandeira> AutorizarAsync(PedidoAutorizacao pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ExigirUnidadeDeTrabalho();

        var numero = NumeroCartao.Criar(pedido.Dados.Numero).Valor;
        var plano = Plano(pedido.Valor, pedido.Parcelas, nameof(pedido));
        var interno = new PedidoInterno(
            pedido.PagadorUsuarioId, pedido.Cobranca, pedido.Descricao, pedido.Estabelecimento, pedido.ChaveIdempotencia, MetricasCartoes.OrigemLink);

        // 1. Os dados do cartão não mudam depois da emissão: a conferência fica antes do bloqueio e não chama a bandeira.
        var cartaoDoPagador = await cartoes.ObterDoUsuarioAsync(pedido.PagadorUsuarioId, cancellationToken);
        if (!Conferem(cartaoDoPagador, pedido.Dados))
        {
            return Recusar(interno, plano, numero, null, MotivoRecusa.CartaoNaoAutorizado);
        }

        return await AutorizarComCartaoAsync(interno, plano, cartaoDoPagador!, numero, pedido.Dados.Validade, cancellationToken);
    }

    public async Task<DecisaoBandeira> AutorizarComCartaoDoTitularAsync(PedidoAutorizacaoTitular pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ExigirUnidadeDeTrabalho();

        var plano = Plano(pedido.Valor, pedido.Parcelas, nameof(pedido));
        var interno = new PedidoInterno(
            pedido.PagadorUsuarioId, pedido.Cobranca, pedido.Descricao, pedido.Estabelecimento, pedido.ChaveIdempotencia, MetricasCartoes.OrigemAprovacao);

        // Recusas locais da aprovação (specs/028-notificacoes-clientes, R7): sem cartão e vencido não passam pela bandeira
        // nem gravam autorização; o motivo fica na última recusa da cobrança.
        var cartao = await cartoes.ObterDoUsuarioAsync(pedido.PagadorUsuarioId, cancellationToken);
        if (cartao is null)
        {
            return RecusarSemAutorizacao(interno, plano, null, MotivoRecusa.SemCartao);
        }

        var numero = dadosCartao.Recuperar(cartao).Numero;
        if (cartao.Estado != EstadoCartao.PendenteRegistro && cartao.Validade.EstaVencida(calendario.Hoje(relogio.GetUtcNow()).Data))
        {
            return RecusarSemAutorizacao(interno, plano, cartao, MotivoRecusa.CartaoVencido);
        }

        return await AutorizarComCartaoAsync(interno, plano, cartao, numero, cartao.Validade.ToString(), cancellationToken);
    }

    /// <summary>
    /// Caminho único das duas autorizações, com número e validade já conferidos (specs/028-notificacoes-clientes, R7;
    /// FR-032): recusa do cartão pendente de registro, bloqueio do cartão e decisão da bandeira.
    /// </summary>
    private async Task<DecisaoBandeira> AutorizarComCartaoAsync(
        PedidoInterno pedido, PlanoParcelamento plano, Cartao cartaoDoPagador, NumeroCartao numero, string validade, CancellationToken cancellationToken)
    {
        // 2. Recusa local: o cartão ainda não foi registrado na bandeira (FR-017).
        if (cartaoDoPagador.Estado == EstadoCartao.PendenteRegistro)
        {
            return Recusar(pedido, plano, numero, cartaoDoPagador.Id, MotivoRecusa.CartaoPendenteRegistro);
        }

        // 3. Bloqueio: serializa os pagamentos do cartão e a atualização da cópia do limite.
        var cartao = await cartoes.BloquearAsync(cartaoDoPagador.Id, cancellationToken)
            ?? throw new InvalidOperationException("O cartão não foi encontrado para bloqueio.");

        // 4. A bandeira decide (R4). Nenhuma falha dela vira exceção nem aprovação (FR-019).
        var pedidoBandeira = new PedidoAutorizacaoBandeira(
            ChaveNaBandeira(pedido.Pagador, pedido.ChaveIdempotencia), numero, validade, plano.Total,
            EstabelecimentoNaBandeira(pedido.Estabelecimento), plano.Parcelas);
        switch (await bandeira.AutorizarAsync(pedidoBandeira, cancellationToken))
        {
            case CompraAprovadaNaBandeira aprovada when aprovada.CartaoBandeiraId == cartao.CartaoBandeiraId:
                return await AprovarAsync(pedido, plano, cartao, aprovada, cancellationToken);

            case CompraRecusadaNaBandeira recusada when recusada.CartaoBandeiraId is null || recusada.CartaoBandeiraId == cartao.CartaoBandeiraId:
                // 5. Recusa da bandeira, com o motivo traduzido e a cópia do limite atualizada.
                if (recusada.Limite is { } limite)
                {
                    cartao.AtualizarLimite(limite);
                }

                var motivo = TraducaoMotivos.De(recusada.Codigo);
                return Recusar(pedido, plano, numero, cartao.Id, motivo, motivo == MotivoRecusa.RecusadaPelaBandeira ? recusada.Codigo : null);

            case CompraAprovadaNaBandeira or CompraRecusadaNaBandeira:
                // O cartão achado pela bandeira não é o registrado: resposta inválida; a reserva, se houver, expira sozinha.
                LogCartaoDivergente(logger, cartao.Id.Valor);
                return Recusar(pedido, plano, numero, cartao.Id, MotivoRecusa.ServicoPagamentoIndisponivel);

            default:
                return Recusar(pedido, plano, numero, cartao.Id, MotivoRecusa.ServicoPagamentoIndisponivel);
        }
    }

    private void ExigirUnidadeDeTrabalho()
    {
        if (!cartoes.EmTransacao)
        {
            throw new InvalidOperationException("A autorização exige a unidade de trabalho iniciada por quem chama.");
        }
    }

    private static PlanoParcelamento Plano(decimal valor, int parcelas, string parametro)
    {
        var criacao = PlanoParcelamento.Criar(valor, parcelas);
        return criacao.Sucesso
            ? criacao.Valor
            : throw new ArgumentException("Quantidade de parcelas inválida para o valor: valide antes com ValidarParcelas.", parametro);
    }

    /// <summary>O que as duas autorizações têm em comum depois de conferir o cartão.</summary>
    private sealed record PedidoInterno(
        UsuarioId Pagador, ReferenciaCobranca Cobranca, string Descricao, string Estabelecimento, Guid ChaveIdempotencia, string Origem);

    /// <summary>
    /// Chave enviada à bandeira: UUIDv5 de (pagador, chave do pagamento) em <see cref="NamespaceChaves"/>. A mesma chave
    /// do cliente gera a mesma chave na bandeira, e chaves de clientes diferentes nunca colidem (specs/025-bandeira-externa, R4).
    /// </summary>
    public static Guid ChaveNaBandeira(UsuarioId pagador, Guid chaveIdempotencia) =>
        Uuid.V5(NamespaceChaves, string.Concat(pagador.Valor.ToString("D"), "/", chaveIdempotencia.ToString("D")));

    /// <summary>
    /// 6. Aprovada: compra com o código da bandeira, uma parcela lançada na fatura não paga de cada competência
    /// (specs/026-parcelamento-compras, R1), cópia do limite e o evento para a confirmação.
    /// </summary>
    private async Task<DecisaoBandeira> AprovarAsync(
        PedidoInterno pedido, PlanoParcelamento plano, Cartao cartao, CompraAprovadaNaBandeira aprovada, CancellationToken cancellationToken)
    {
        // Relógio lido com o cartão bloqueado: a compra fica no dia certo mesmo na virada (spec 014, research R6).
        var agora = relogio.AgoraEmMicrossegundos();
        var hoje = calendario.Hoje(agora).Data;

        cartao.AtualizarLimite(aprovada.Limite);
        var (fatura, dataCompra) = await ObterFaturaAsync(cartao.Id, hoje, agora, cancellationToken);
        var autorizacao = AutorizacaoCartao.Aprovar(
            pedido.Cobranca, plano, cartao, pedido.ChaveIdempotencia, aprovada.AutorizacaoBandeiraId, aprovada.CodigoAutorizacao, agora);
        cartoes.Adicionar(autorizacao);
        var compra = CompraCartao.De(autorizacao, pedido.Cobranca, pedido.Descricao, plano, fatura, pedido.Estabelecimento, dataCompra, agora);
        cartoes.Adicionar(compra);
        await LancarParcelasAsync(compra, plano, fatura, agora, cancellationToken);
        saida.Adicionar(CompraRegistradaV1.Criar(cartao, aprovada.AutorizacaoBandeiraId, plano.Total, agora));
        metricas.RegistrarAutorizacao(autorizacao, pedido.Origem);
        metricas.RegistrarCompra(plano);
        LogParcelasLancadas(logger, compra.Id.Valor, plano.Parcelas, plano.Total);

        return new DecisaoBandeira(
            ResultadoDecisao.Aprovada, null, autorizacao.CodigoBandeira, autorizacao.UltimosDigitos, autorizacao.CodigoAutorizacao,
            cartao.Id.Valor, dataCompra, agora, plano.Parcelas, plano.Total);
    }

    /// <summary>A parcela N vai para a fatura não paga da competência da compra + N − 1 (FR-009, FR-018).</summary>
    private async Task LancarParcelasAsync(CompraCartao compra, PlanoParcelamento plano, Fatura primeira, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var competencia = CompetenciaFatura.DoMes(primeira.Competencia);
        for (var numero = 1; numero <= plano.Parcelas; numero++)
        {
            var fatura = numero == 1
                ? primeira
                : await faturas.ObterOuAbrirNaoPagaAsync(compra.CartaoId, competencia.Somar(numero - 1), agora, cancellationToken);
            faturas.Adicionar(fatura.Lancar(compra, numero, plano.ValorDaParcela(numero), agora));
        }
    }

    private DecisaoBandeira Recusar(
        PedidoInterno pedido, PlanoParcelamento plano, NumeroCartao numero, CartaoId? cartaoId, MotivoRecusa motivo, string? codigoBandeira = null)
    {
        var agora = relogio.AgoraEmMicrossegundos();
        var recusa = AutorizacaoCartao.Recusar(
            pedido.Cobranca, plano, pedido.Pagador, cartaoId, numero, motivo, pedido.ChaveIdempotencia, agora, codigoBandeira);
        cartoes.Adicionar(recusa);
        metricas.RegistrarAutorizacao(recusa, pedido.Origem);
        return new DecisaoBandeira(
            ResultadoDecisao.Recusada, motivo, recusa.CodigoBandeira, recusa.UltimosDigitos, null, null, calendario.Hoje(agora).Data, agora,
            plano.Parcelas, plano.Total);
    }

    /// <summary>Recusa local da aprovação sem autorização gravada: sem cartão ou cartão vencido (specs/028-notificacoes-clientes, R7).</summary>
    private DecisaoBandeira RecusarSemAutorizacao(PedidoInterno pedido, PlanoParcelamento plano, Cartao? cartao, MotivoRecusa motivo)
    {
        var agora = relogio.AgoraEmMicrossegundos();
        metricas.RegistrarAutorizacao(motivo, cartao?.CodigoBandeira, pedido.Origem);
        return new DecisaoBandeira(
            ResultadoDecisao.Recusada, motivo, cartao?.CodigoBandeira, cartao?.UltimosDigitos ?? string.Empty, null, null,
            calendario.Hoje(agora).Data, agora, plano.Parcelas, plano.Total);
    }

    /// <summary>Os dados informados são do cartão do pagador (comparação em tempo constante no <see cref="IDadosCartao"/>).</summary>
    private bool Conferem(Cartao? cartao, DadosCartaoInformados dados) =>
        cartao is not null
        && dadosCartao.Conferem(
            cartao, NumeroCartao.Criar(dados.Numero).Valor, ValidadeCartao.Criar(dados.Validade).Valor, Cvv.Criar(dados.Cvv).Valor);

    /// <summary>
    /// Fatura não paga do ciclo da compra. Se ela já foi liberada (relógio desta instância atrasado), a compra vai para o
    /// primeiro dia do ciclo seguinte (spec 014, research R6).
    /// </summary>
    private async Task<(Fatura Fatura, DateOnly DataCompra)> ObterFaturaAsync(CartaoId cartaoId, DateOnly hoje, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var dataCompra = hoje;
        while (true)
        {
            var competencia = CompetenciaFatura.De(dataCompra);
            var fatura = await faturas.ObterOuAbrirNaoPagaAsync(cartaoId, competencia, agora, cancellationToken);
            if (fatura.LiberadaEm is null)
            {
                return (fatura, dataCompra);
            }

            dataCompra = competencia.Fechamento.AddDays(1);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Compra {CompraId} lançada em {Parcelas} parcela(s), total {Total}")]
    private static partial void LogParcelasLancadas(ILogger logger, Guid compraId, int parcelas, decimal total);

    [LoggerMessage(Level = LogLevel.Error, Message = "A bandeira respondeu com outro cartão para o cartão {CartaoId}: tratado como indisponível")]
    private static partial void LogCartaoDivergente(ILogger logger, Guid cartaoId);
}
