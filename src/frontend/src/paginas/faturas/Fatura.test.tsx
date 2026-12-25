import { screen, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { faturaDetalhada, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Detalhe da fatura (specs/015, US4; FR-019) e o caminho de volta (specs/031-navegacao-faturas, US1 e US3). */

const VENCIDA = { situacao: 'Vencida', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: 1050 };
const PAGA = { situacao: 'Paga', total: 1000, diasAtraso: 10, juros: 50, valorAPagar: null, valorPago: 1050, pagaEm: '2026-12-20T13:12:00Z' };
const LANCAMENTOS = [
  { estabelecimento: 'Cafeteria LTDA', descricao: 'Kit 3 Pacotes', valor: 299.9, dataCompra: '2026-11-24' },
  { estabelecimento: 'Livraria ME', descricao: 'Livros', valor: 700.1, dataCompra: '2026-11-21' },
];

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


describe('Voltar da fatura (specs/031-navegacao-faturas, FR-011 e FR-012)', () => {
  beforeEach(() => servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada()))));

  it('aberta pela lista, volta para a mesma lista, com página e destaque', async () => {
    renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica', estado: { lista: '/cartao/faturas?pagina=2&destaque=2026-10' } });
    await screen.findByRole('heading', { level: 1, name: 'Fatura de dezembro de 2026' });
    expect(screen.getByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas?pagina=2&destaque=2026-10');
  });

  it.each([
    ['sem estado (endereço direto)', undefined],
    ['com outro endereço', { lista: '/cobrancas' }],
  ])('%s: volta para a lista no estado inicial', async (_, estado) => {
    renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica', estado });
    await screen.findByRole('heading', { level: 1, name: 'Fatura de dezembro de 2026' });
    expect(screen.getByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas');
  });
});

describe('Caminho da fatura (specs/031-navegacao-faturas, US3; FR-013 e FR-014)', () => {
  it('"Cartão › Faturas › Dezembro de 2026", com "Faturas" igual ao "voltar"', async () => {
    servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada())));
    renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica', estado: { lista: '/cartao/faturas?pagina=2' } });

    const caminho = await screen.findByRole('navigation', { name: 'Caminho' });
    expect(within(caminho).getByRole('link', { name: 'Cartão' })).toHaveAttribute('href', '/cartao');
    expect(within(caminho).getByRole('link', { name: 'Faturas' })).toHaveAttribute('href', '/cartao/faturas?pagina=2');
    expect(within(caminho).getByText('Dezembro de 2026')).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas?pagina=2');
  });

  it('a 2ª fatura do mês se distingue no último nível; sem estado, "Faturas" leva à lista', async () => {
    servidor.use(http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada({ competencia: '2027-05', sequencia: 2 }))));
    renderizarApp('/cartao/faturas/2027-05?sequencia=2', { sessao: 'PessoaFisica' });

    const caminho = await screen.findByRole('navigation', { name: 'Caminho' });
    expect(within(caminho).getByText('Maio de 2027 · 2ª fatura')).toHaveAttribute('aria-current', 'page');
    expect(within(caminho).getByRole('link', { name: 'Faturas' })).toHaveAttribute('href', '/cartao/faturas');
  });

  it('aparece já no carregamento e continua no erro', async () => {
    servidor.use(http.get('*/api/v1/faturas/:competencia', async () => {
      await new Promise(() => {});
    }));
    const carregando = renderizarApp('/cartao/faturas/2026-12', { sessao: 'PessoaFisica' });
    expect(await screen.findByText('Carregando a fatura…')).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Caminho' })).toHaveTextContent('Cartão›Faturas›Dezembro de 2026');
    carregando.unmount();

    servidor.use(http.get('*/api/v1/faturas/:competencia', () => problema('fatura-nao-encontrada', 404)));
    renderizarApp('/cartao/faturas/2020-01', { sessao: 'PessoaFisica' });
    expect(await screen.findByText('Fatura não encontrada')).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Caminho' })).toHaveTextContent('Cartão›Faturas›Janeiro de 2020');
    expect(screen.getByRole('link', { name: 'Voltar às faturas' })).toHaveAttribute('href', '/cartao/faturas');
  });
});
