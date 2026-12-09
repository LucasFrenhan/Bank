import { screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { carteira, fatura, faturaDetalhada, lancamento, paginado, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Faturas e pagamento (specs/015, US4 e US5; FR-019 e FR-020). */

const VENCIDA = { situacao: 'Vencida', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: 1050 };
const DISPONIVEL = { situacao: 'Disponivel', total: 1000, valorAPagar: 1000 };
const PAGA = { situacao: 'Paga', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: null, valorPago: 1050, pagaEm: '2026-12-20T13:12:00Z' };
const LANCAMENTOS = [
  { estabelecimento: 'Cafeteria LTDA', descricao: 'Kit 3 Pacotes', valor: 299.9, dataCompra: '2026-11-24' },
  { estabelecimento: 'Livraria ME', descricao: 'Livros', valor: 700.1, dataCompra: '2026-11-21' },
];

describe('Lista de faturas', () => {
  const abrir = () => renderizarApp('/cartao/faturas', { sessao: 'PessoaFisica' });

  it('por mês, com situação, vencimento e valor', async () => {
    servidor.use(
      paginado('/api/v1/faturas', [
        fatura({ competencia: '2027-01', vencimento: '2027-01-11' }),
        fatura(VENCIDA),
        fatura({ competencia: '2026-11', ...PAGA, valorPago: 742.3, pagaEm: '2026-11-09T12:00:00Z' }),
      ]),
    );
    abrir();

    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    const links = within(lista).getAllByRole('link');
    expect(links[0]).toHaveTextContent(/Janeiro de 2027Vence em 11 janAbertaR\$\s0,00/);
    expect(links[1]).toHaveTextContent(/Dezembro de 2026Venceu em 10 dez · 10 dias de atrasoVencidaR\$\s1\.050,00/);
    expect(links[2]).toHaveTextContent(/Novembro de 2026Paga em 9 nov 2026PagaR\$\s742,30/);
    expect(links[1]).toHaveAttribute('href', '/cartao/faturas/2026-12');
    await waitFor(() => expect(document.title).toBe('Faturas · One Bank'));
  });

  it('sem cartão leva à solicitação; erro e PJ', async () => {
    const semCartao = abrir();
    expect(await screen.findByText('Você ainda não tem um cartão')).toBeInTheDocument();
    expect(screen.getByText('As faturas aparecem depois que você pedir o seu.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Solicitar cartão' })).toHaveAttribute('href', '/cartao');
    semCartao.unmount();

    servidor.use(http.get('*/api/v1/faturas', () => problema('x', 500)));
    const erro = abrir();
    expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID);
    erro.unmount();

    renderizarApp('/cartao/faturas', { sessao: 'PessoaJuridica' });
    expect(await screen.findByText('Área indisponível para o seu tipo de conta')).toBeInTheDocument();
  });
});

function detalhe(dados: object) {
  servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada(dados))));
  return renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica' });
}

describe('Detalhe da fatura', () => {
  it('vencida: aviso, juros separados, valor de hoje e lançamentos', async () => {
    detalhe({ ...VENCIDA, lancamentos: LANCAMENTOS });

    expect(await screen.findByRole('heading', { level: 1, name: 'Fatura de dezembro de 2026' })).toBeInTheDocument();
    const aviso = screen.getByRole('alert');
    expect(aviso).toHaveTextContent('Fatura vencida há 10 dias');
    expect(aviso).toHaveTextContent('O cartão está bloqueado para novas compras até o pagamento.');
    const resumo = screen.getByRole('region', { name: 'Resumo' });
    expect(resumo).toHaveTextContent(/Valor a pagar hojeR\$\s1\.050,00/);
    expect(resumo).toHaveTextContent(/Total das comprasR\$\s1\.000,00/);
    expect(resumo).toHaveTextContent(/Juros \(10 dias de atraso\)R\$\s50,00/);
    expect(resumo).toHaveTextContent('Período8 nov a 7 dez');
    expect(resumo).toHaveTextContent('Fechamento7 dez 2026');
    expect(resumo).toHaveTextContent('Vencimento10 dez 2026');
    const lancamentos = within(screen.getByRole('region', { name: 'Lançamentos' })).getAllByRole('listitem');
    expect(lancamentos[0]).toHaveTextContent(/Cafeteria LTDAKit 3 Pacotes · 24 novR\$\s299,90/);
    expect(lancamentos).toHaveLength(2);
  });

  it('um dia de atraso no singular', async () => {
    detalhe({ ...VENCIDA, diasAtraso: 1 });
    expect(await screen.findByText('Fatura vencida há 1 dia')).toBeInTheDocument();
  });

  it('aberta sem lançamentos: zero, explicação e sem pagar', async () => {
    detalhe({});
    expect(await screen.findByText('Nenhum lançamento ainda.')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Resumo' })).toHaveTextContent(/Total até agoraR\$\s0,00/);
    expect(screen.queryByRole('button', { name: 'Pagar fatura' })).not.toBeInTheDocument();
  });

  it('fechada: liberada após o processamento, sem pagar', async () => {
    detalhe({ situacao: 'Fechada', total: 10 });
    expect(await screen.findByText('Liberado após o processamento')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pagar fatura' })).not.toBeInTheDocument();
  });

  it('paga: valor e data do pagamento, sem aviso de bloqueio', async () => {
    detalhe(PAGA);
    expect(await screen.findByRole('region', { name: 'Resumo' })).toHaveTextContent(/Valor pagoR\$\s1\.050,00/);
    expect(screen.getByText(/20 dez 2026/)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it.each([
    ['fatura-nao-encontrada', 404],
    ['validacao', 400],
  ])('%s: fatura não encontrada', async (codigo, status) => {
    servidor.use(http.get('*/api/v1/faturas/:competencia', () => problema(codigo, status, { errors: { competencia: ['x'] } })));
    renderizarApp('/cartao/faturas/2020-01', { sessao: 'PessoaFisica' });
    expect(await screen.findByText('Fatura não encontrada')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver faturas' })).toHaveAttribute('href', '/cartao/faturas');
  });

  it('erro com nova tentativa', async () => {
    servidor.use(http.get('*/api/v1/faturas/:competencia', () => problema('x', 500)));
    renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica' });
    expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID);
    servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada())));
    screen.getByRole('button', { name: 'Tentar de novo' }).click();
    expect(await screen.findByRole('heading', { level: 1, name: 'Fatura de dezembro de 2026' })).toBeInTheDocument();
  });
});

describe('Pagar a fatura', () => {
  function pagarCom(saldos: number[], respostas: (() => Response | Promise<Response>)[] = []) {
    const estado = { chaves: [] as (string | null)[], consultasSaldo: 0 };
    servidor.use(
      http.get('*/api/v1/carteiras/minha', () => HttpResponse.json({ ...carteira(), saldo: saldos[Math.min(estado.consultasSaldo++, saldos.length - 1)] })),
      http.post('*/api/v1/faturas/:competencia/pagar', async ({ request }) => {
        estado.chaves.push(request.headers.get('Idempotency-Key'));
        const resposta = respostas[estado.chaves.length - 1];
        return (await (resposta ? resposta() : HttpResponse.json(faturaDetalhada(PAGA))));
      }),
    );
    return estado;
  }

  async function confirmar(usuario: ReturnType<typeof renderizarApp>['usuario']) {
    await usuario.click(await screen.findByRole('button', { name: 'Pagar fatura' }));
    return screen.getByRole('region', { name: 'Confira antes de pagar' });
  }

  it('confirma valor com juros, saldo e saldo depois; paga uma vez e mostra o valor pago de fato', async () => {
    const estado = pagarCom([2500], [
      async () => {
        await delay(20);
        return HttpResponse.json(faturaDetalhada({ ...PAGA, juros: 55, valorPago: 1055 }));
      },
    ]);
    const { usuario } = detalhe(VENCIDA);
    const confirmacao = await confirmar(usuario);
    expect(await within(confirmacao).findByText(/R\$\s1\.450,00/)).toBeInTheDocument();
    expect(confirmacao).toHaveTextContent(/Valor a pagarR\$\s1\.050,00/);
    expect(confirmacao).toHaveTextContent(/JurosR\$\s50,00/);
    expect(confirmacao).toHaveTextContent(/Seu saldoR\$\s2\.500,00/);
    await usuario.dblClick(within(confirmacao).getByRole('button', { name: /^Pagar R\$\s1\.050,00/ }));

    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Resumo' })).toHaveTextContent(/Valor pagoR\$\s1\.055,00/);
    expect(screen.getByText('Fatura paga')).toHaveAttribute('role', 'status');
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
    expect(estado.chaves).toHaveLength(1);
  });

  it('saldo menor: avisa e não deixa pagar; "Voltar à fatura" fecha', async () => {
    const estado = pagarCom([320]);
    const { usuario } = detalhe(VENCIDA);
    const confirmacao = await confirmar(usuario);

    expect(await within(confirmacao).findByText(/Você tem R\$\s320,00 e a fatura é de R\$\s1\.050,00\./)).toBeInTheDocument();
    expect(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ })).toBeDisabled();
    await usuario.click(within(confirmacao).getByRole('button', { name: 'Voltar à fatura' }));
    expect(screen.getByRole('button', { name: 'Pagar fatura' })).toHaveFocus();
    expect(estado.chaves).toEqual([]);
  });

  it('saldo igual ao valor paga', async () => {
    pagarCom([1000], [() => HttpResponse.json(faturaDetalhada({ ...PAGA, juros: 0, valorPago: 1000 }))]);
    const { usuario } = detalhe(DISPONIVEL);
    const confirmacao = await confirmar(usuario);
    expect(await within(confirmacao).findByText(/R\$\s0,00/)).toBeInTheDocument();
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ }));
    expect(await screen.findByText('Paga')).toBeInTheDocument();
  });

  it('saldo que mudou depois: a recusa da API é mostrada igual, com o saldo atual', async () => {
    pagarCom([1500, 200], [() => problema('saldo-insuficiente', 422)]);
    const { usuario } = detalhe(DISPONIVEL);
    const confirmacao = await confirmar(usuario);
    await within(confirmacao).findByText(/R\$\s500,00/);
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ }));

    expect(await within(confirmacao).findByText(/Você tem R\$\s200,00 e a fatura é de R\$\s1\.000,00\./)).toBeInTheDocument();
    expect(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ })).toBeDisabled();
  });

  it('falha de rede e nova tentativa: mesma chave', async () => {
    const estado = pagarCom([2500], [() => HttpResponse.error()]);
    const { usuario } = detalhe(DISPONIVEL);
    const confirmacao = await confirmar(usuario);
    await within(confirmacao).findByText(/R\$\s1\.500,00/);
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ }));
    await usuario.click(await within(confirmacao).findByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(estado.chaves[1]).toBe(estado.chaves[0]);
  });

  it('paga em outra aba: avisa e mostra a situação atualizada', async () => {
    pagarCom([2500], [
      () => {
        servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada(PAGA))));
        return problema('fatura-nao-disponivel', 409);
      },
    ]);
    const { usuario } = detalhe(DISPONIVEL);
    const confirmacao = await confirmar(usuario);
    await within(confirmacao).findByText(/R\$\s1\.500,00/);
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ }));

    expect(await screen.findByText('Esta fatura não está disponível para pagamento')).toBeInTheDocument();
    expect(await screen.findByText('Paga')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Pagar fatura' })).not.toBeInTheDocument());
  });

  it('erro ao consultar o saldo não deixa pagar às cegas', async () => {
    servidor.use(http.get('*/api/v1/carteiras/minha', () => problema('x', 500)));
    const { usuario } = detalhe(DISPONIVEL);
    const confirmacao = await confirmar(usuario);
    expect(await within(confirmacao).findByRole('alert')).toHaveTextContent(TRACE_ID);
    expect(within(confirmacao).getByRole('button', { name: /^Pagar R\$/ })).toBeDisabled();
  });
});

/** Parcelas, faturas futuras e adiantamento (specs/026-parcelamento-compras, US5; FR-013, FR-014, FR-016, FR-016a; T069). */
describe('Parcelamento nas faturas', () => {
  it('lista em seções futuras, atual e passadas; a 2ª fatura da competência leva a sequência no endereço', async () => {
    servidor.use(
      paginado('/api/v1/faturas', [
        fatura({ competencia: '2027-02', periodo: 'futura', total: 100 }),
        fatura({ competencia: '2027-01', periodo: 'futura', total: 100 }),
        fatura({ competencia: '2026-12', periodo: 'atual', sequencia: 2, total: 80 }),
        fatura({ competencia: '2026-12', periodo: 'atual', situacao: 'Paga', adiantada: true, valorPago: 500, pagaEm: '2026-11-25T12:00:00Z' }),
        fatura({ competencia: '2026-11', periodo: 'passada', ...PAGA }),
      ]),
    );
    renderizarApp('/cartao/faturas', { sessao: 'PessoaFisica' });

    const futuras = await screen.findByRole('region', { name: 'Próximas faturas' });
    expect(within(futuras).getAllByRole('link').map((l) => l.textContent)).toEqual([
      expect.stringMatching(/^Fevereiro de 2027/),
      expect.stringMatching(/^Janeiro de 2027/),
    ]);
    const atual = screen.getByRole('region', { name: 'Fatura atual' });
    const [segunda, adiantada] = within(atual).getAllByRole('link');
    expect(segunda).toHaveTextContent(/^Dezembro de 2026 · 2ª fatura/);
    expect(segunda).toHaveAttribute('href', '/cartao/faturas/2026-12?sequencia=2');
    expect(adiantada).toHaveTextContent(/^Dezembro de 2026Adiantada em 25 nov 2026/);
    expect(adiantada).toHaveAttribute('href', '/cartao/faturas/2026-12');
    expect(within(screen.getByRole('region', { name: 'Faturas anteriores' })).getAllByRole('link')).toHaveLength(1);
  });

  it('detalhe com a parcela, o quanto falta, a última e as já adiantadas', async () => {
    detalhe({
      total: 400,
      lancamentos: [
        lancamento({ estabelecimento: 'Loja A', valor: 100, parcela: { numero: 1, quantidade: 3 }, restante: { valor: 200, parcelas: 2, parcelasAdiantadas: 0 } }),
        lancamento({ estabelecimento: 'Loja B', valor: 100, parcela: { numero: 3, quantidade: 3 }, restante: { valor: 0, parcelas: 0, parcelasAdiantadas: 0 } }),
        lancamento({ estabelecimento: 'Loja C', valor: 100, parcela: { numero: 1, quantidade: 3 }, restante: { valor: 100, parcelas: 1, parcelasAdiantadas: 1 } }),
        lancamento({ estabelecimento: 'Loja D', valor: 100 }),
      ],
    });

    const itens = within(await screen.findByRole('region', { name: 'Lançamentos' })).getAllByRole('listitem');
    expect(itens[0]).toHaveTextContent(/Parcela 1 de 3 · faltam R\$\s200,00 \(2 parcelas\)/);
    expect(itens[1]).toHaveTextContent('Parcela 3 de 3 · última parcela');
    expect(itens[2]).toHaveTextContent(/Parcela 1 de 3 · faltam R\$\s100,00 \(1 parcela\) · 1 parcela já adiantada/);
    expect(itens[3]).not.toHaveTextContent('Parcela');
  });

  it('abre a 2ª fatura pela sequência do endereço', async () => {
    const pedidas: (string | null)[] = [];
    servidor.use(
      http.get('*/api/v1/faturas/:competencia', ({ request }) => {
        pedidas.push(new URL(request.url).searchParams.get('sequencia'));
        return HttpResponse.json(faturaDetalhada({ sequencia: 2, total: 80 }));
      }),
    );
    renderizarApp('/cartao/faturas/2026-12?sequencia=2', { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('heading', { level: 1, name: 'Fatura de dezembro de 2026 · 2ª fatura' })).toBeInTheDocument();
    expect(pedidas).toEqual(['2']);
  });

  it('adianta a fatura aberta: avisa da outra fatura, paga sem juros e mostra adiantada', async () => {
    const pedidos: (string | null)[] = [];
    servidor.use(
      http.get('*/api/v1/carteiras/minha', () => HttpResponse.json({ ...carteira(), saldo: 2000 })),
      http.post('*/api/v1/faturas/:competencia/pagar', ({ request }) => {
        pedidos.push(new URL(request.url).searchParams.get('sequencia'));
        return HttpResponse.json(
          faturaDetalhada({ situacao: 'Paga', total: 500, valorPago: 500, pagaEm: '2026-11-25T12:00:00Z', adiantada: true, sequencia: 2 }),
        );
      }),
    );
    servidor.use(
      http.get('*/api/v1/faturas/:competencia', () =>
        HttpResponse.json(faturaDetalhada({ total: 500, sequencia: 2, adiantamento: { disponivel: true, motivo: null } })),
      ),
    );
    const { usuario } = renderizarApp('/cartao/faturas/2026-12?sequencia=2', { sessao: 'PessoaFisica' });

    expect(await screen.findByText(/libere R\$\s500,00 de limite/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Pagar fatura' })).not.toBeInTheDocument();
    await usuario.click(screen.getByRole('button', { name: 'Adiantar pagamento' }));
    const confirmacao = screen.getByRole('region', { name: 'Confira antes de adiantar' });
    expect(confirmacao).toHaveTextContent('Compras feitas depois do pagamento vão para outra fatura de dezembro');
    await within(confirmacao).findByText(/R\$\s1\.500,00/);
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Adiantar R\$\s500,00/ }));

    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Resumo' })).toHaveTextContent(/Adiantada em/);
    expect(pedidos).toEqual(['2']);
  });

  it('com fatura vencida: botão desabilitado com o motivo', async () => {
    detalhe({ total: 500, adiantamento: { disponivel: false, motivo: 'fatura-vencida-pendente' } });

    const botao = await screen.findByRole('button', { name: 'Adiantar pagamento' });
    expect(botao).toBeDisabled();
    expect(botao).toHaveAccessibleDescription('Pague a fatura vencida antes de adiantar esta.');
  });

  it('recusa por fatura vencida na hora: avisa e recarrega a fatura', async () => {
    servidor.use(
      http.get('*/api/v1/carteiras/minha', () => HttpResponse.json({ ...carteira(), saldo: 2000 })),
      http.post('*/api/v1/faturas/:competencia/pagar', () => {
        servidor.use(
          http.get('*/api/v1/faturas/:competencia', () =>
            HttpResponse.json(faturaDetalhada({ total: 500, adiantamento: { disponivel: false, motivo: 'fatura-vencida-pendente' } })),
          ),
        );
        return problema('fatura-vencida-pendente', 422);
      }),
    );
    const { usuario } = detalhe({ total: 500, adiantamento: { disponivel: true, motivo: null } });
    await usuario.click(await screen.findByRole('button', { name: 'Adiantar pagamento' }));
    const confirmacao = screen.getByRole('region', { name: 'Confira antes de adiantar' });
    await within(confirmacao).findByText(/R\$\s1\.500,00/);
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Adiantar R\$/ }));

    expect(await screen.findByText('Fatura vencida pendente')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Adiantar pagamento' })).toBeDisabled());
  });
});
