import { screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { caixaDe, faturaDetalhada, muitasNotificacoes, notificacao, notificacoesExemplo, problema, TRACE_ID } from '../../testes/handlers';
import { restaurarLargura, simularLargura } from '../../testes/largura';
import { renderizarApp, voltarNoHistorico } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Histórico de notificações (specs/029-notificacoes-frontend, US2, US3 e US5; FR-008 a FR-013; R8). */

function preparar(itens = notificacoesExemplo()) {
  const caixa = caixaDe(itens);
  servidor.use(...caixa.handlers, http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada())));
  return caixa;
}

const rota = () => screen.getByTestId('rota-atual');
const lista = () => screen.findByRole('region', { name: 'Lista de notificações' });

afterEach(() => restaurarLargura());

describe('Notificações — lista (US2)', () => {
  it('título e lista na ordem da API', async () => {
    preparar();
    renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('heading', { name: 'Notificações', level: 1 })).toBeInTheDocument();
    await waitFor(() => expect(document.title).toBe('Notificações · One Bank'));
    const itens = within(await lista()).getAllByRole('listitem');
    const titulos = ['Nova cobrança', 'Transferência recebida', 'Fatura fechada', 'Pagamento de cobrança aprovado', 'Fatura perto do vencimento', 'Novidade'];
    expect(itens).toHaveLength(titulos.length);
    titulos.forEach((titulo, i) => expect(within(itens[i]!).getByText(titulo)).toBeInTheDocument());
    expect(within(itens[0]!).getByText('Não lida')).toBeInTheDocument();
  });

  it('nenhum item do menu fica ativo', async () => {
    preparar();
    renderizarApp('/notificacoes', { sessao: 'PessoaJuridica' });
    const menu = await screen.findByRole('navigation', { name: 'Menu principal' });

    await lista();
    expect(within(menu).getAllByRole('link').filter((l) => l.getAttribute('aria-current') === 'page')).toEqual([]);
  });

  it('desktop: 20 por página com Anterior / Próxima', async () => {
    simularLargura(true);
    const caixa = preparar(muitasNotificacoes(25));
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    expect(within(await lista()).getAllByRole('listitem')).toHaveLength(20);
    expect(screen.getByText(/Página 1 de 2/)).toBeInTheDocument();
    await usuario.click(screen.getByRole('button', { name: 'Próxima' }));

    await waitFor(() => expect(rota()).toHaveTextContent('/notificacoes?pagina=2'));
    await waitFor(async () => expect(within(await lista()).getAllByRole('listitem')).toHaveLength(5));
    expect(caixa.estado.listagens.at(-1)?.toString()).toBe('pagina=2&tamanhoPagina=20');
  });

  it('celular: "Carregar mais"', async () => {
    simularLargura(false);
    preparar(muitasNotificacoes(25));
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    expect(within(await lista()).getAllByRole('listitem')).toHaveLength(20);
    await usuario.click(screen.getByRole('button', { name: 'Carregar mais' }));
    await waitFor(async () => expect(within(await lista()).getAllByRole('listitem')).toHaveLength(25));
  });

  it('abrir uma notificação da página marca como lida e navega como no painel', async () => {
    const caixa = preparar();
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    await usuario.click(within(await lista()).getByRole('link', { name: /Fatura fechada/ }));

    expect(rota()).toHaveTextContent('/cartao/faturas/2026-12');
    await waitFor(() => expect(caixa.estado.marcadas).toHaveLength(1));
    expect(await screen.findByRole('button', { name: 'Notificações, 2 não lidas' })).toBeInTheDocument();
  });
});

describe('Notificações — filtro e marcar todas (US3)', () => {
  it('"Mostrar": Todas e Não lidas (N); escolher Não lidas põe o filtro no endereço e na consulta', async () => {
    const caixa = preparar();
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    const grupo = await screen.findByRole('group', { name: 'Mostrar' });
    expect(within(grupo).getByRole('button', { name: 'Todas' })).toHaveAttribute('aria-pressed', 'true');
    const naoLidas = await within(grupo).findByRole('button', { name: 'Não lidas (3)' });
    await usuario.click(naoLidas);

    await waitFor(() => expect(rota()).toHaveTextContent('/notificacoes?situacao=nao-lidas'));
    await waitFor(async () => expect(within(await lista()).getAllByRole('listitem')).toHaveLength(3));
    expect(caixa.estado.listagens.at(-1)?.get('somenteNaoLidas')).toBe('true');
  });

  it('o filtro continua ao recarregar; valor desconhecido é ignorado', async () => {
    const caixa = preparar();
    renderizarApp('/notificacoes?situacao=nao-lidas', { sessao: 'PessoaFisica' });
    expect(await screen.findByRole('button', { name: /^Não lidas/ })).toHaveAttribute('aria-pressed', 'true');
    await lista();
    expect(caixa.estado.listagens.at(-1)?.get('somenteNaoLidas')).toBe('true');
  });

  it('situacao desconhecida: todas', async () => {
    const caixa = preparar();
    renderizarApp('/notificacoes?situacao=arquivadas', { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('button', { name: 'Todas' })).toHaveAttribute('aria-pressed', 'true');
    await lista();
    expect(caixa.estado.listagens.at(-1)?.get('somenteNaoLidas')).toBeNull();
  });

  it('"Marcar todas como lidas": na linha dos filtros no desktop e ao lado do título no celular', async () => {
    preparar();
    simularLargura(true);
    const desktop = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });
    const botao = await screen.findByRole('button', { name: 'Marcar todas como lidas' });
    expect(screen.getByRole('group', { name: 'Mostrar' }).parentElement?.parentElement).toContainElement(botao);
    expect(screen.getByRole('heading', { name: 'Notificações', level: 1 }).parentElement).not.toContainElement(botao);
    desktop.unmount();

    simularLargura(false);
    renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });
    const noCelular = await screen.findByRole('button', { name: 'Marcar todas como lidas' });
    expect(screen.getByRole('heading', { name: 'Notificações', level: 1 }).parentElement).toContainElement(noCelular);
  });

  it('marca todas: confirmação, lista recarregada, sino zerado e o botão some', async () => {
    const caixa = preparar([...notificacoesExemplo(), notificacao({ notificacaoId: 'n-a' }), notificacao({ notificacaoId: 'n-b' })]);
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });
    await lista();
    const listagensAntes = caixa.estado.listagens.length;

    await usuario.click(await screen.findByRole('button', { name: 'Marcar todas como lidas' }));

    expect(await screen.findByText('5 notificações marcadas como lidas.')).toHaveAttribute('role', 'status');
    expect(await screen.findByRole('button', { name: 'Notificações, nenhuma não lida' })).toBeInTheDocument();
    await waitFor(() => expect(caixa.estado.listagens.length).toBeGreaterThan(listagensAntes));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Marcar todas como lidas' })).not.toBeInTheDocument());
    expect(within(await lista()).queryByText('Não lida')).not.toBeInTheDocument();
  });

  it('uma só: "1 notificação marcada como lida."', async () => {
    preparar([notificacao()]);
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    await usuario.click(await screen.findByRole('button', { name: 'Marcar todas como lidas' }));
    expect(await screen.findByText('1 notificação marcada como lida.')).toBeInTheDocument();
  });

  it('cliques repetidos não geram erro', async () => {
    preparar();
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });
    const botao = await screen.findByRole('button', { name: 'Marcar todas como lidas' });

    await usuario.dblClick(botao);
    expect(await screen.findByText('3 notificações marcadas como lidas.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('nova notificação durante a marcação: o sino volta a mostrar 1 e o botão reaparece', async () => {
    const caixa = preparar();
    servidor.use(
      http.post('*/api/v1/notificacoes/lidas', () => {
        const marcadas = caixa.estado.itens.filter((n) => n.lidaEm === null);
        for (const n of marcadas) n.lidaEm = '2026-12-13T15:00:00Z';
        caixa.estado.itens.unshift(notificacao({ notificacaoId: 'n-nova' }));
        return HttpResponse.json({ marcadas: marcadas.length });
      }),
    );
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    await usuario.click(await screen.findByRole('button', { name: 'Marcar todas como lidas' }));

    expect(await screen.findByRole('button', { name: 'Notificações, 1 não lida' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Marcar todas como lidas' })).toBeInTheDocument();
  });

  it('sem não lidas, o botão não aparece', async () => {
    preparar(muitasNotificacoes(3, true));
    renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    await lista();
    expect(await screen.findByRole('button', { name: 'Notificações, nenhuma não lida' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Marcar todas como lidas' })).not.toBeInTheDocument();
  });

  it('contagem desconhecida: o botão aparece se a página mostra alguma não lida', async () => {
    preparar();
    servidor.use(http.get('*/api/v1/notificacoes/nao-lidas/contagem', () => HttpResponse.error()));
    renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    await lista();
    expect(await screen.findByRole('button', { name: 'Marcar todas como lidas' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Não lidas' })).toBeInTheDocument();
  });
});

describe('Notificações — estados (US5)', () => {
  it('vazio de "Todas"', async () => {
    preparar([]);
    renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    expect(await screen.findByText('Ainda não há notificações')).toBeInTheDocument();
    expect(
      screen.getByText(
        'Quando você receber uma transferência, uma cobrança ou o aviso de uma fatura, ele aparece aqui. Guardamos os últimos 90 dias.',
      ),
    ).toBeInTheDocument();
  });

  it('vazio de "Não lidas", com "Ver todas" que tira o filtro', async () => {
    preparar(muitasNotificacoes(2, true));
    const { usuario } = renderizarApp('/notificacoes?situacao=nao-lidas', { sessao: 'PessoaFisica' });

    expect(await screen.findByText('Nenhuma notificação não lida')).toBeInTheDocument();
    expect(screen.getByText('Você já viu tudo o que chegou.')).toBeInTheDocument();
    await usuario.click(screen.getByRole('button', { name: 'Ver todas' }));

    await waitFor(() => expect(rota()).toHaveTextContent(/^\/notificacoes$/));
    expect(within(await lista()).getAllByRole('listitem')).toHaveLength(2);
  });

  it('erro: AvisoErro com "Tentar de novo"', async () => {
    preparar();
    let chamadas = 0;
    servidor.use(
      http.get('*/api/v1/notificacoes', () =>
        ++chamadas === 1 ? problema('qualquer', 500) : HttpResponse.json({ itens: muitasNotificacoes(1), paginaAtual: 1, tamanhoPagina: 20, totalItens: 1 }),
      ),
    );
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica' });

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent(TRACE_ID);
    await usuario.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    expect(within(await lista()).getAllByRole('listitem')).toHaveLength(1);
  });

  it('notificação que sumiu (404): o recurso abre e, ao voltar, a lista é consultada de novo sem ela', async () => {
    const caixa = preparar();
    const sumiu = caixa.estado.itens[2]!; // Fatura fechada
    servidor.use(
      http.post('*/api/v1/notificacoes/:id/lida', ({ params }) => {
        caixa.estado.itens = caixa.estado.itens.filter((n) => n.notificacaoId !== String(params.id));
        return problema('notificacao-nao-encontrada', 404);
      }),
    );
    const { usuario } = renderizarApp('/notificacoes', { sessao: 'PessoaFisica', anteriores: ['/'] });
    await usuario.click(within(await lista()).getByRole('link', { name: /Fatura fechada/ }));
    expect(rota()).toHaveTextContent('/cartao/faturas/2026-12');

    voltarNoHistorico();
    await waitFor(() => expect(rota()).toHaveTextContent(/^\/notificacoes$/));
    const itens = within(await lista()).getAllByRole('listitem');
    expect(itens.some((i) => i.textContent?.includes(sumiu.titulo))).toBe(false);
  });
});
