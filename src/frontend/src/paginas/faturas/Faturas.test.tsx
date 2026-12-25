import { screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { carteira, detalhesDe, fatura, faturaDetalhada, FATURAS_ATUAL_COM_SEGUNDA, FATURAS_COM_FUTURAS, lancamento, paginado, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Faturas e pagamento (specs/015, US4 e US5; FR-019 e FR-020). */

const VENCIDA = { situacao: 'Vencida', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: 1050 };
const DISPONIVEL = { situacao: 'Disponivel', total: 1000, valorAPagar: 1000 };
const PAGA = { situacao: 'Paga', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: null, valorPago: 1050, pagaEm: '2026-12-20T13:12:00Z' };

describe('Lista de faturas', () => {
  const abrir = () => renderizarApp('/cartao/faturas', { sessao: 'PessoaFisica' });

  it('por mês, com situação, vencimento e valor; a atual em destaque, fora das seções', async () => {
    servidor.use(
      paginado('/api/v1/faturas', [
        fatura({ competencia: '2027-01', periodo: 'futura', vencimento: '2027-01-11' }),
        fatura(VENCIDA),
        fatura({ competencia: '2026-11', periodo: 'passada', ...PAGA, valorPago: 742.3, pagaEm: '2026-11-09T12:00:00Z' }),
      ]),
    );
    abrir();

    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    const links = within(lista).getAllByRole('link');
    expect(links[0]).toHaveTextContent(/Janeiro de 2027Vence em 11 janAbertaR\$\s0,00/);
    expect(links[1]).toHaveTextContent(/Novembro de 2026Paga em 9 nov 2026PagaR\$\s742,30/);
    expect(links).toHaveLength(2);
    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    expect(within(destaque).getByRole('heading', { level: 2 })).toHaveTextContent('Fatura atual');
    const link = within(destaque).getByRole('link');
    expect(link).toHaveTextContent(/Dezembro de 2026Venceu em 10 dez · 10 dias de atrasoVencidaR\$\s1\.050,00/);
    expect(link).toHaveAttribute('href', '/cartao/faturas/2026-12');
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

  // Navegação das faturas pelo mesmo caminho (specs/031-navegacao-faturas, US1; FR-005, FR-006, FR-011 e FR-012).
  it('com futuras, a atual fica em destaque antes das seções e não se repete', async () => {
    servidor.use(paginado('/api/v1/faturas', FATURAS_COM_FUTURAS));
    abrir();

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    expect(within(destaque).getByRole('link')).toHaveTextContent(/^Dezembro de 2026Vence em 10 dezAbertaR\$\s412,30$/);
    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    expect(destaque.compareDocumentPosition(lista) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(within(lista).queryByRole('link', { name: /^Dezembro de 2026/ })).not.toBeInTheDocument();
    expect(within(lista).queryByRole('region', { name: 'Fatura atual' })).not.toBeInTheDocument();
    expect(within(lista).getAllByRole('link')).toHaveLength(5);
  });

  it('sem a atual, sem destaque; sem faturas, a lista vazia', async () => {
    servidor.use(paginado('/api/v1/faturas', [fatura({ periodo: 'passada' })]));
    const semAtual = abrir();
    await screen.findByRole('region', { name: 'Lista de faturas' });
    await waitFor(() => expect(screen.queryByText('Carregando a fatura em destaque…')).not.toBeInTheDocument());
    expect(screen.queryByRole('region', { name: 'Fatura em destaque' })).not.toBeInTheDocument();
    semAtual.unmount();

    servidor.use(paginado('/api/v1/faturas', []));
    abrir();
    expect(await screen.findByText('Nenhuma fatura ainda')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText('Carregando a fatura em destaque…')).not.toBeInTheDocument());
    expect(screen.queryByRole('region', { name: 'Fatura em destaque' })).not.toBeInTheDocument();
  });

  it('"Voltar ao cartão" leva ao cartão', async () => {
    servidor.use(paginado('/api/v1/faturas', FATURAS_COM_FUTURAS));
    abrir();
    expect(await screen.findByRole('link', { name: 'Voltar ao cartão' })).toHaveAttribute('href', '/cartao');
  });

  it('a fatura aberta da página 2 volta para a página 2', async () => {
    const muitas = Array.from({ length: 30 }, (_, i) => fatura({ competencia: `${2024 - Math.floor(i / 12)}-${String(12 - (i % 12)).padStart(2, '0')}`, periodo: 'passada' }));
    servidor.use(paginado('/api/v1/faturas', [...FATURAS_COM_FUTURAS, ...muitas]), detalhesDe([...FATURAS_COM_FUTURAS, ...muitas]));
    const { usuario } = renderizarApp('/cartao/faturas?pagina=2', { sessao: 'PessoaFisica' });

    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    await usuario.click(within(lista).getAllByRole('link')[0]!);
    expect(await screen.findByRole('heading', { level: 1, name: /^Fatura de/ })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas?pagina=2');
    await usuario.click(screen.getByRole('link', { name: 'Voltar às faturas' }));
    expect(screen.getByTestId('rota-atual')).toHaveTextContent('/cartao/faturas?pagina=2');
  });

  // Destaque indicado pelo aviso do início ou pela notificação (specs/031-navegacao-faturas, US2; FR-005 a FR-010).
  it('?destaque= destaca a fatura indicada; a atual continua na seção dela', async () => {
    const pedidos: string[] = [];
    servidor.use(
      http.get('*/api/v1/faturas/:competencia', ({ params, request }) => {
        pedidos.push(`${String(params.competencia)}${new URL(request.url).search}`);
      }),
      paginado('/api/v1/faturas', FATURAS_COM_FUTURAS),
      detalhesDe(FATURAS_COM_FUTURAS),
    );
    renderizarApp('/cartao/faturas?destaque=2026-11', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    await waitFor(() => expect(within(destaque).getByRole('heading', { level: 2 })).toHaveTextContent('Fatura em destaque'));
    expect(within(destaque).getByRole('link')).toHaveTextContent(/^Novembro de 2026Venceu em 10 nov · 10 dias de atrasoVencidaR\$\s1\.050,00$/);
    expect(within(destaque).getByRole('link')).toHaveAttribute('href', '/cartao/faturas/2026-11');
    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    expect(within(within(lista).getByRole('region', { name: 'Fatura atual' })).getByRole('link')).toHaveTextContent(/^Dezembro de 2026/);
    expect(within(lista).queryByRole('link', { name: /^Novembro de 2026/ })).not.toBeInTheDocument();
    expect(pedidos).toEqual(['2026-11']);
  });

  it('com sequência, destaca exatamente a 2ª fatura do mês', async () => {
    const pedidos: (string | null)[] = [];
    servidor.use(
      http.get('*/api/v1/faturas/:competencia', ({ request }) => {
        pedidos.push(new URL(request.url).searchParams.get('sequencia'));
      }),
      paginado('/api/v1/faturas', FATURAS_ATUAL_COM_SEGUNDA),
      detalhesDe(FATURAS_ATUAL_COM_SEGUNDA),
    );
    renderizarApp('/cartao/faturas?destaque=2026-12&sequencia=2', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    await waitFor(() => expect(within(destaque).getByRole('link')).toHaveTextContent(/^Dezembro de 2026 · 2ª fatura/));
    // A 2ª é a atual: o título diz isso.
    expect(within(destaque).getByRole('heading', { level: 2 })).toHaveTextContent('Fatura atual');
    expect(pedidos).toEqual(['2']);
  });

  it('a indicada de outra página aparece no topo da página 1 e não se repete na página dela', async () => {
    const antigas = Array.from({ length: 30 }, (_, i) => fatura({ competencia: `${2024 - Math.floor(i / 12)}-${String(12 - (i % 12)).padStart(2, '0')}`, periodo: 'passada' }));
    const todas = [...FATURAS_COM_FUTURAS, ...antigas];
    servidor.use(paginado('/api/v1/faturas', todas), detalhesDe(todas));
    const { usuario } = renderizarApp('/cartao/faturas?destaque=2022-07', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    await waitFor(() => expect(within(destaque).getByRole('link')).toHaveTextContent(/^Julho de 2022/));
    await usuario.click(await screen.findByRole('button', { name: 'Próxima' }));
    await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent('pagina=2'));
    const lista = await screen.findByRole('region', { name: 'Lista de faturas' });
    // Julho de 2022 é a última da página 2: ela sai da página, que mostra as demais.
    expect(await within(lista).findByRole('link', { name: /^Agosto de 2022/ })).toBeInTheDocument();
    expect(within(lista).queryByRole('link', { name: /^Julho de 2022/ })).not.toBeInTheDocument();
    expect(within(screen.getByRole('region', { name: 'Fatura em destaque' })).getByRole('link')).toHaveTextContent(/^Julho de 2022/);
  });

  it.each([
    ['inexistente (404)', '/cartao/faturas?destaque=2020-01', () => problema('fatura-nao-encontrada', 404)],
    ['inválida para a API (400)', '/cartao/faturas?destaque=2020-01', () => problema('validacao', 400, { errors: { competencia: ['x'] } })],
  ])('indicada %s: a atual em destaque, sem mensagem', async (_, rota, resposta) => {
    servidor.use(paginado('/api/v1/faturas', FATURAS_COM_FUTURAS), http.get('*/api/v1/faturas/:competencia', resposta));
    renderizarApp(rota, { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    await waitFor(() => expect(within(destaque).getByRole('link')).toHaveTextContent(/^Dezembro de 2026/));
    expect(within(destaque).getByRole('heading', { level: 2 })).toHaveTextContent('Fatura atual');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('?destaque= inválido nem consulta o detalhe: vale a atual', async () => {
    let detalhes = 0;
    servidor.use(
      paginado('/api/v1/faturas', FATURAS_COM_FUTURAS),
      http.get('*/api/v1/faturas/:competencia', () => {
        detalhes++;
        return problema('x', 500);
      }),
    );
    renderizarApp('/cartao/faturas?destaque=abc', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    expect(within(destaque).getByRole('link')).toHaveTextContent(/^Dezembro de 2026/);
    expect(detalhes).toBe(0);
  });

  it('outra falha no destaque fica só na região dele, com nova tentativa', async () => {
    let chamadas = 0;
    servidor.use(
      paginado('/api/v1/faturas', FATURAS_COM_FUTURAS),
      http.get('*/api/v1/faturas/:competencia', () => (++chamadas === 1 ? problema('x', 500) : HttpResponse.json(faturaDetalhada(FATURAS_COM_FUTURAS[4])))),
    );
    const { usuario } = renderizarApp('/cartao/faturas?destaque=2026-11', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    expect(await within(destaque).findByRole('alert')).toHaveTextContent(TRACE_ID);
    expect(await screen.findByRole('region', { name: 'Lista de faturas' })).toBeInTheDocument();
    await usuario.click(within(destaque).getByRole('button', { name: 'Tentar de novo' }));
    await waitFor(() => expect(within(destaque).getByRole('link')).toHaveTextContent(/^Novembro de 2026/));
  });

  it('o destaque indicado volta para a mesma lista', async () => {
    servidor.use(paginado('/api/v1/faturas', FATURAS_COM_FUTURAS), detalhesDe(FATURAS_COM_FUTURAS));
    const { usuario } = renderizarApp('/cartao/faturas?destaque=2026-11', { sessao: 'PessoaFisica' });

    const destaque = await screen.findByRole('region', { name: 'Fatura em destaque' });
    await waitFor(() => expect(within(destaque).getByRole('link')).toHaveTextContent(/^Novembro de 2026/));
    await usuario.click(within(destaque).getByRole('link'));
    expect(await screen.findByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas?destaque=2026-11');
  });

  // Trilha (specs/031-navegacao-faturas, US3-1).
  it('caminho "Cartão › Faturas", com o cartão como link e as faturas como tela atual', async () => {
    servidor.use(paginado('/api/v1/faturas', FATURAS_COM_FUTURAS));
    abrir();

    const caminho = await screen.findByRole('navigation', { name: 'Caminho' });
    expect(within(caminho).getByRole('link', { name: 'Cartão' })).toHaveAttribute('href', '/cartao');
    expect(within(caminho).getByText('Faturas')).toHaveAttribute('aria-current', 'page');
    expect(within(caminho).getAllByRole('listitem')).toHaveLength(2);
  });

  it('trocar de página mantém o destaque', async () => {
    const muitas = Array.from({ length: 30 }, (_, i) => fatura({ competencia: `${2024 - Math.floor(i / 12)}-${String(12 - (i % 12)).padStart(2, '0')}`, periodo: 'passada' }));
    servidor.use(paginado('/api/v1/faturas', [...FATURAS_COM_FUTURAS, ...muitas]), detalhesDe([...FATURAS_COM_FUTURAS, ...muitas]));
    const { usuario } = renderizarApp('/cartao/faturas?destaque=2026-11&sequencia=2', { sessao: 'PessoaFisica' });

    await screen.findByRole('region', { name: 'Lista de faturas' });
    await usuario.click(screen.getByRole('button', { name: 'Próxima' }));
    expect(screen.getByTestId('rota-atual')).toHaveTextContent('/cartao/faturas?pagina=2&destaque=2026-11&sequencia=2');
    await usuario.click(await screen.findByRole('button', { name: 'Anterior' }));
    expect(screen.getByTestId('rota-atual')).toHaveTextContent(/^\/cartao\/faturas\?destaque=2026-11&sequencia=2$/);
  });
});

function detalhe(dados: object) {
  servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada(dados))));
  return renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica' });
}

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
    // A 2ª fatura é a atual, em destaque (specs/031-navegacao-faturas); a adiantada continua na seção.
    const segunda = within(await screen.findByRole('region', { name: 'Fatura em destaque' })).getByRole('link');
    const [adiantada] = within(screen.getByRole('region', { name: 'Fatura atual' })).getAllByRole('link');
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

/** Pagamento parcial e lançamentos novos (specs/027-pagamento-parcial-estorno, US1 e US4; T094). */
describe('Pagamento parcial', () => {
  const PARCIAL = { situacao: 'Disponivel', total: 1000, valorAPagar: 1000, pagamentoMinimo: 300 };

  function simulacaoEPagamento() {
    const estado = { simulados: [] as string[], corpos: [] as unknown[] };
    servidor.use(
      http.get('*/api/v1/carteiras/minha', () => HttpResponse.json({ ...carteira(), saldo: 2000 })),
      http.get('*/api/v1/faturas/:competencia/simulacao-pagamento', ({ request }) => {
        const valor = new URL(request.url).searchParams.get('valor') ?? '';
        estado.simulados.push(valor);
        if (Number(valor) < 300) {
          return HttpResponse.json(
            { type: 'urn:bank:problema:validacao', status: 400, errors: { valor: ['O valor mínimo é R$ 300,00.'] } },
            { status: 400 },
          );
        }
        const restante = 1000 - Number(valor);
        return HttpResponse.json({
          valor: Number(valor),
          valorAPagar: 1000,
          restante,
          taxaJurosPercentual: 15,
          juros: restante * 0.15,
          competenciaDestino: '2027-01',
        });
      }),
      http.post('*/api/v1/faturas/:competencia/pagar', async ({ request }) => {
        estado.corpos.push(await request.json().catch(() => null));
        return HttpResponse.json(faturaDetalhada({ ...PARCIAL, situacao: 'Paga', valorAPagar: null, valorPago: 300, pagaEm: '2026-12-09T13:00:00Z', pagamentoParcial: true }));
      }),
    );
    return estado;
  }

  it('valor preenchido com o total e o mínimo; ao digitar, restante, juros e destino vêm da API; paga { valor }', async () => {
    const estado = simulacaoEPagamento();
    const { usuario } = detalhe(PARCIAL);
    await usuario.click(await screen.findByRole('button', { name: 'Pagar fatura' }));
    const confirmacao = screen.getByRole('region', { name: 'Confira antes de pagar' });
    const campo = within(confirmacao).getByLabelText('Quanto você quer pagar');
    expect(campo).toHaveValue('1000,00');
    expect(confirmacao).toHaveTextContent(/Mínimo R\$\s300,00 · total R\$\s1\.000,00/);
    expect(estado.simulados).toHaveLength(0);

    await usuario.clear(campo);
    await usuario.type(campo, '300');

    const status = await within(confirmacao).findByText(/O restante e os juros vão para a fatura de janeiro de 2027/);
    expect(status.closest('[role="status"]')).toHaveTextContent(/RestanteR\$\s700,00/);
    expect(status.closest('[role="status"]')).toHaveTextContent(/Juros do mês \(15%\)R\$\s105,00/);
    expect(estado.simulados.at(-1)).toBe('300.00');
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$\s300,00/ }));

    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(estado.corpos).toEqual([{ valor: 300 }]);
    expect(screen.getByRole('region', { name: 'Resumo' })).toHaveTextContent('Parcial: o restante foi para a fatura seguinte');
  });

  it('abaixo do mínimo: erro da API no campo valor e sem pagar; com o total, paga sem corpo', async () => {
    const estado = simulacaoEPagamento();
    const { usuario } = detalhe(PARCIAL);
    await usuario.click(await screen.findByRole('button', { name: 'Pagar fatura' }));
    const confirmacao = screen.getByRole('region', { name: 'Confira antes de pagar' });
    const campo = within(confirmacao).getByLabelText('Quanto você quer pagar');

    await usuario.clear(campo);
    await usuario.type(campo, '299,99');
    expect(await within(confirmacao).findByText('O valor mínimo é R$ 300,00.')).toBeInTheDocument();
    expect(campo).toHaveAttribute('aria-invalid', 'true');
    expect(within(confirmacao).getByRole('button', { name: /^Pagar/ })).toBeDisabled();

    await usuario.clear(campo);
    await usuario.type(campo, '1000');
    await usuario.click(within(confirmacao).getByRole('button', { name: /^Pagar R\$\s1\.000,00/ }));
    await screen.findByText('Paga');
    expect(estado.corpos).toEqual([null]);
  });

  it('lista marca a paga parcialmente e a encerrada', async () => {
    servidor.use(
      paginado('/api/v1/faturas', [
        fatura({ competencia: '2027-01', situacao: 'Encerrada', periodo: 'passada', vencimento: '2027-01-11' }),
        fatura({ ...PAGA, valorPago: 300, pagaEm: '2026-12-09T12:00:00Z', pagamentoParcial: true, periodo: 'passada' }),
      ]),
    );
    renderizarApp('/cartao/faturas', { sessao: 'PessoaFisica' });

    const links = within(await screen.findByRole('region', { name: 'Lista de faturas' })).getAllByRole('link');
    expect(links[0]).toHaveTextContent(/Nada a pagarEncerrada/);
    expect(links[1]).toHaveTextContent(/Paga parcialmente em 9 dez 2026PagaR\$\s300,00/);
  });

  it('lançamentos de saldo anterior, juros com a taxa, estorno e crédito negativos, e o estado do estorno na compra', async () => {
    detalhe({
      situacao: 'Aberta',
      total: 505,
      creditoDisponivel: 50,
      lancamentos: [
        lancamento({ estabelecimento: 'One Bank', descricao: 'Saldo de novembro de 2026', valor: 700, tipo: 'SaldoAnterior' }),
        lancamento({ estabelecimento: 'One Bank', descricao: 'Juros de novembro de 2026', valor: 105, tipo: 'JurosSaldoAnterior', taxaPercentual: 15 }),
        lancamento({ valor: 299.9, estorno: { estado: 'Aprovado' } }),
        lancamento({ valor: -299.9, tipo: 'Estorno' }),
        lancamento({ estabelecimento: 'Livraria ME', descricao: 'Livros', valor: -100, tipo: 'CreditoEstorno' }),
        lancamento({ estabelecimento: 'Papelaria', descricao: 'Cadernos', valor: 80, estorno: { estado: 'AguardandoBandeira' } }),
      ],
    });

    const itens = within(await screen.findByRole('region', { name: 'Lançamentos' })).getAllByRole('listitem');
    expect(itens[0]).toHaveTextContent(/One BankSaldo anterior · Saldo de novembro de 2026/);
    expect(itens[1]).toHaveTextContent(/Juros do saldo anterior · Juros de novembro de 2026.*Taxa de 15% ao mêsR\$\s105,00/);
    expect(itens[2]).toHaveTextContent(/Estorno: Estornado/);
    expect(itens[3]).toHaveTextContent(/Estorno · Kit 3 Pacotes.*-R\$\s299,90/);
    expect(itens[4]).toHaveTextContent(/Crédito de estorno · Livros.*-R\$\s100,00/);
    expect(itens[5]).toHaveTextContent(/Estorno: Aguardando a bandeira/);
    expect(screen.getByRole('region', { name: 'Resumo' })).toHaveTextContent(/Crédito de estornoR\$\s50,00 para abater as próximas compras/);
  });
});
