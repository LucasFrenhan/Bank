using Bank.Modulos.Cartoes.Contratos;
using Bank.Modulos.Cartoes.Domain;
using Bank.UnitTests.Application.Cartoes;

namespace Bank.UnitTests.Domain.Cartoes;

/// <summary>
/// Conservação do limite (specs/027-pagamento-parcial-estorno, SC-002, SC-003; research R3, R4; T062), como propriedade
/// com semente fixa: sequências geradas de compras (à vista e parceladas), estornos, apurações no fechamento e pagamentos
/// totais, parciais e em atraso. Depois que tudo é quitado, o limite liberado é igual ao reservado (juros nunca reservam
/// nem liberam), e nenhuma fatura fica com total negativo em nenhum momento.
/// </summary>
public class ConservacaoLimiteTests
{
    private const decimal TaxaAtraso = 15m;
    private const decimal TaxaSaldoAnterior = 15m;
    private static readonly DateOnly PrimeiraCompetencia = new(2026, 12, 1);

    public static TheoryData<int> Sementes() => [.. Enumerable.Range(0, 200).Select(i => 20261211 + i)];

    [Theory]
    [MemberData(nameof(Sementes))]
    public void LiberadoIgualAoReservado_SemTotalNegativo(int semente)
    {
        var cenario = new Cenario(new Random(semente));

        cenario.Executar(mesesComMovimento: 6, mesesDeQuitacao: 5);

        Assert.True(cenario.Reservado > 0);
        Assert.Equal(cenario.Reservado, cenario.Liberado);
        Assert.All(cenario.Fechadas, f => Assert.Contains(f.Situacao(cenario.Hoje), new[] { SituacaoFatura.Paga, SituacaoFatura.Encerrada }));
        Assert.Equal(0m, cenario.Aberta.Debitos); // a fatura que segue aberta só pode carregar crédito não usado
    }

    private sealed class Cenario(Random aleatorio)
    {
        private readonly Cartao _cartao = CartoesDeTeste.Cartao(limite: 1_000_000m);
        private readonly Dictionary<int, Fatura> _faturas = [];
        private readonly Dictionary<CompraCartaoId, (CompraCartao Compra, List<ParcelaEstornada> Parcelas)> _compras = [];
        private readonly Dictionary<FaturaId, List<LancamentoFatura>> _lancamentos = [];
        private readonly HashSet<CompraCartaoId> _estornadas = [];
        private DateTimeOffset _agora = CartoesDeTeste.Agora;

        public decimal Reservado { get; private set; }

        public decimal Liberado { get; private set; }

        public DateOnly Hoje { get; private set; }

        public List<Fatura> Fechadas { get; } = [];

        public Fatura Aberta { get; private set; } = null!;

        public void Executar(int mesesComMovimento, int mesesDeQuitacao)
        {
            for (var mes = 0; mes < mesesComMovimento + mesesDeQuitacao; mes++)
            {
                var movimento = mes < mesesComMovimento;
                Hoje = Competencia(mes).PrimeiroDiaDoMes.AddMonths(-1).AddDays(19); // dia 20, dentro do ciclo
                if (movimento)
                {
                    for (var i = aleatorio.Next(1, 5); i > 0; i--)
                    {
                        Comprar(mes);
                    }

                    for (var i = aleatorio.Next(0, 3); i > 0; i--)
                    {
                        Estornar(mes);
                    }
                }

                Fechar(mes);
                Pagar(mes, parcialPermitido: movimento && mes < mesesComMovimento - 1);
            }

            Aberta = Fatura(mesesComMovimento + mesesDeQuitacao);
        }

        private void Comprar(int mes)
        {
            var parcelas = aleatorio.Next(1, 4);
            var valor = (aleatorio.Next(30 * parcelas * 100, 600_00) + 0.00m) / 100m;
            var plano = PlanoParcelamento.Criar(valor, parcelas).Valor;
            var cobranca = ReferenciaCobranca.Novo(Avancar());
            var autorizacao = AutorizacaoCartao.Aprovar(cobranca, plano, _cartao, Guid.NewGuid(), AutorizacaoBandeiraId.De(Guid.NewGuid()), "A1B2C3", _agora);
            var compra = CompraCartao.De(autorizacao, cobranca, "Pedido", plano, Fatura(mes), "Loja", Hoje, _agora);
            var lancadas = new List<ParcelaEstornada>();
            for (var n = 1; n <= parcelas; n++)
            {
                var fatura = Fatura(mes + n - 1);
                lancadas.Add(new ParcelaEstornada(fatura, Registrar(fatura.Lancar(compra, n, plano.ValorDaParcela(n), Avancar()))));
            }

            _compras[compra.Id] = (compra, lancadas);
            Reservado += compra.Total;
            Conferir();
        }

        private void Estornar(int mes)
        {
            var candidatas = _compras.Keys.Where(c => !_estornadas.Contains(c)).ToList();
            if (candidatas.Count == 0)
            {
                return;
            }

            var (compra, parcelas) = _compras[candidatas[aleatorio.Next(candidatas.Count)]];
            var estorno = Estorno.PelaBandeira(compra, EstornoBandeiraId.De(Guid.NewGuid()), Avancar(), _agora);
            var deHoje = AplicacaoEstorno.PrecisaDaFaturaDeHoje(parcelas, Hoje) ? Fatura(mes) : null;
            var resultado = AplicacaoEstorno.Aplicar(estorno, parcelas, deHoje, Hoje, Avancar());
            resultado.Lancamentos.ToList().ForEach(l => Registrar(l));
            Assert.Equal(-compra.Total, resultado.Lancamentos.Sum(l => l.Valor));
            _estornadas.Add(compra.Id);
            Liberado += resultado.ValorAbatido;
            Conferir();
        }

        /// <summary>Dia 8: apura os créditos e libera ou encerra, como a rotina diária.</summary>
        private void Fechar(int mes)
        {
            var fatura = Fatura(mes);
            Hoje = fatura.Fechamento.AddDays(1);
            var creditos = Lancamentos(fatura).Where(l => l.Tipo == TipoLancamentoFatura.CreditoEstorno).ToList();
            var seguinte = ApuracaoCreditos.Sobra(fatura) > 0 ? Fatura(mes + 1) : null;
            var apuracao = ApuracaoCreditos.Apurar(fatura, creditos, seguinte, Avancar());
            apuracao.Lancamentos.ToList().ForEach(l => Registrar(l));
            Liberado += apuracao.ValorLiberado;
            if (fatura.Total > 0)
            {
                fatura.Liberar(Hoje, Avancar());
            }
            else
            {
                fatura.Encerrar(Hoje, Avancar());
            }

            Fechadas.Add(fatura);
            Conferir();
        }

        /// <summary>Paga a fatura liberada, às vezes em atraso e, enquanto houver movimento, às vezes parcialmente.</summary>
        private void Pagar(int mes, bool parcialPermitido)
        {
            var fatura = Fatura(mes);
            if (fatura.Situacao(Hoje) == SituacaoFatura.Encerrada)
            {
                return;
            }

            Hoje = aleatorio.Next(4) == 0 ? fatura.Vencimento.AddDays(5) : fatura.Fechamento.AddDays(2);
            var quitacao = fatura.Quitacao(Hoje, TaxaAtraso, 30.00m);
            decimal? valor = null;
            if (parcialPermitido && aleatorio.Next(3) == 0 && quitacao.APagar - quitacao.Minimo >= 0.02m)
            {
                var centavos = (int)((quitacao.APagar - quitacao.Minimo) * 100m);
                valor = quitacao.Minimo + (aleatorio.Next(0, centavos) / 100m);
            }

            var pagamento = fatura.Pagar(Hoje, TaxaAtraso, Guid.NewGuid(), Avancar(), valor: valor);
            Assert.True(pagamento.Sucesso, string.Join("; ", pagamento.Erros.Select(e => e.Mensagem)));
            Liberado += pagamento.Valor.ValorLiberado;
            if (pagamento.Valor.Parcial)
            {
                var competencia = fatura.CompetenciaDoRestante(Hoje).PrimeiroDiaDoMes;
                var destino = Fatura(((competencia.Year - PrimeiraCompetencia.Year) * 12) + competencia.Month - PrimeiraCompetencia.Month);
                fatura.LancarRestante(destino, TaxaSaldoAnterior, Hoje, Avancar()).ToList().ForEach(l => Registrar(l));
            }

            Conferir();
        }

        private static CompetenciaFatura Competencia(int mes) => CompetenciaFatura.DoMes(PrimeiraCompetencia).Somar(mes);

        private Fatura Fatura(int mes)
        {
            if (!_faturas.TryGetValue(mes, out var fatura))
            {
                fatura = Bank.Modulos.Cartoes.Domain.Fatura.Abrir(_cartao.Id, Competencia(mes), 1, _agora);
                _faturas[mes] = fatura;
            }

            return fatura;
        }

        private List<LancamentoFatura> Lancamentos(Fatura fatura) =>
            _lancamentos.TryGetValue(fatura.Id, out var lista) ? lista : _lancamentos[fatura.Id] = [];

        private LancamentoFatura Registrar(LancamentoFatura lancamento)
        {
            Lancamentos(_faturas.Values.Single(f => f.Id == lancamento.FaturaId)).Add(lancamento);
            return lancamento;
        }

        /// <summary>Cada operação com um instante novo, para a ordem dos créditos (do mais antigo para o mais novo).</summary>
        private DateTimeOffset Avancar() => _agora = _agora.AddSeconds(1);

        /// <summary>Nenhum total negativo; total = débitos − créditos (piso zero); juros nunca acima dos débitos.</summary>
        private void Conferir()
        {
            foreach (var fatura in _faturas.Values)
            {
                Assert.True(fatura.Total >= 0, $"Total negativo na fatura {fatura.Competencia}: {fatura.Total}");
                Assert.Equal(Math.Max(0m, fatura.Debitos - fatura.Creditos), fatura.Total);
                Assert.True(fatura.JurosLancados <= fatura.Debitos, $"Juros acima dos débitos na fatura {fatura.Competencia}");
            }

            Assert.True(Liberado <= Reservado, $"Liberado {Liberado} acima do reservado {Reservado}");
        }
    }
}
