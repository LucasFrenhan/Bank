import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { caixaDe, faturaDetalhada, ID_TRANSFERENCIA, muitasNotificacoes, notificacoesExemplo, problema } from '../testes/handlers';
import { renderizarApp } from '../testes/renderizar';
import { servidor } from '../testes/setup';

/** Painel das notificações recentes (specs/029-notificacoes-frontend, US2 e US5; FR-025 a FR-028; R6). */

function preparar(itens = notificacoesExemplo()) {
  const caixa = caixaDe(itens);
  servidor.use(...caixa.handlers, http.get('*/api/v1/faturas/:competencia', () => HttpResponse.json(faturaDetalhada())));
  return caixa;
}

async function abrirPainel() {
  const resultado = renderizarApp('/perfil', { sessao: 'PessoaFisica' });
  const sino = await screen.findByRole('button', { name: 'Notificações, 3 não lidas' });
  await resultado.usuario.click(sino);
  const painel = await screen.findByRole('region', { name: 'Notificações recentes' });
  return { ...resultado, sino, painel };
}

const rota = () => screen.getByTestId('rota-atual');

describe('Painel de notificações (US2)', () => {
  it('abre com as 5 mais recentes, consultadas a cada abertura, e o foco no título', async () => {
    const caixa = preparar();
    const { usuario, sino, painel } = await abrirPainel();

    expect(sino).toHaveAttribute('aria-expanded', 'true');
    expect(sino).toHaveAttribute('aria-controls', painel.id);
    const titulo = within(painel).getByRole('heading', { name: 'Notificações' });
    expect(titulo).toHaveFocus();
    expect(within(painel).getByText('3 não lidas')).toBeInTheDocument();
    const itens = await within(painel).findAllByRole('listitem');
    expect(itens).toHaveLength(5);
    expect(itens[0]).toHaveTextContent('Nova cobrança');
    const listagens = () => caixa.estado.listagens.map((p) => p.toString());
    expect(listagens()).toEqual(['pagina=1&tamanhoPagina=5']);

    await usuario.click(sino);
    expect(sino).toHaveAttribute('aria-expanded', 'false');
    await usuario.click(sino);
    await within(await screen.findByRole('region', { name: 'Notificações recentes' })).findAllByRole('listitem');
    expect(listagens()).toEqual(['pagina=1&tamanhoPagina=5', 'pagina=1&tamanhoPagina=5']);
  });

  it('Tab percorre os itens e "Ver todas"; sem filtro, paginação nem "Marcar todas"', async () => {
    preparar();
    const { usuario, painel } = await abrirPainel();
    await within(painel).findAllByRole('listitem');

    const alvos = [...within(painel).getAllByRole('link')];
    expect(alvos).toHaveLength(6);
    for (const alvo of alvos) {
      await usuario.tab();
      expect(alvo).toHaveFocus();
    }
    expect(alvos[5]).toHaveTextContent('Ver todas');
    expect(within(painel).queryByRole('group')).not.toBeInTheDocument();
    expect(within(painel).queryByRole('button', { name: /Marcar todas|Próxima|Carregar mais/ })).not.toBeInTheDocument();
  });

  it('Esc fecha e devolve o foco ao sino', async () => {
    preparar();
    const { usuario, sino } = await abrirPainel();

    await usuario.keyboard('{Escape}');
    expect(screen.queryByRole('region', { name: 'Notificações recentes' })).not.toBeInTheDocument();
    expect(sino).toHaveAttribute('aria-expanded', 'false');
    expect(sino).toHaveFocus();
  });

  it('clique fora fecha e devolve o foco ao sino', async () => {
    preparar();
    const { sino } = await abrirPainel();

    fireEvent.pointerDown(screen.getByRole('main'));
    await waitFor(() => expect(screen.queryByRole('region', { name: 'Notificações recentes' })).not.toBeInTheDocument());
    expect(sino).toHaveFocus();
  });

  it('abrir uma não lida fecha o painel, leva ao destino e o sino diminui', async () => {
    const caixa = preparar();
    const { usuario, painel } = await abrirPainel();

    await usuario.click(await within(painel).findByRole('link', { name: /Transferência recebida/ }));

    expect(rota()).toHaveTextContent(`/transferencias/${ID_TRANSFERENCIA}`);
    expect(screen.queryByRole('region', { name: 'Notificações recentes' })).not.toBeInTheDocument();
    await waitFor(() => expect(caixa.estado.marcadas).toHaveLength(1));
  });

  it('o sino diminui depois de abrir uma não lida pelo painel', async () => {
    preparar();
    const { usuario, painel } = await abrirPainel();

    await usuario.click(await within(painel).findByRole('link', { name: /Fatura fechada/ }));

    expect(rota()).toHaveTextContent('/cartao/faturas/2026-12');
    expect(await screen.findByRole('button', { name: 'Notificações, 2 não lidas' })).toBeInTheDocument();
  });

  it('"Ver todas" fecha e leva a /notificacoes', async () => {
    preparar();
    const { usuario, painel } = await abrirPainel();

    await usuario.click(within(painel).getByRole('link', { name: 'Ver todas' }));

    expect(rota()).toHaveTextContent(/^\/notificacoes$/);
    expect(await screen.findByRole('heading', { name: 'Notificações', level: 1 })).toBeInTheDocument();
  });

  it('falha ao marcar como lida não impede a navegação (FR-015)', async () => {
    preparar();
    servidor.use(http.post('*/api/v1/notificacoes/:id/lida', () => HttpResponse.error()));
    const { usuario, painel } = await abrirPainel();

    await usuario.click(await within(painel).findByRole('link', { name: /Fatura fechada/ }));

    expect(rota()).toHaveTextContent('/cartao/faturas/2026-12');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('clique duplo não gera contagem negativa', async () => {
    const caixa = preparar();
    const { usuario, painel } = await abrirPainel();

    await usuario.dblClick(await within(painel).findByRole('link', { name: /Fatura fechada/ }));

    expect(await screen.findByRole('button', { name: 'Notificações, 2 não lidas' })).toBeInTheDocument();
    expect(caixa.estado.marcadas.length).toBeGreaterThanOrEqual(1);
  });
});

describe('Painel de notificações — estados (US5)', () => {
  it('carregando: "Carregando notificações…"', async () => {
    preparar();
    servidor.use(
      http.get('*/api/v1/notificacoes', async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    const { painel } = await abrirPainel();

    expect(within(painel).getByText('Carregando notificações…')).toBeInTheDocument();
  });

  it('vazio: "Nenhuma notificação por aqui"', async () => {
    const caixa = caixaDe([]);
    servidor.use(...caixa.handlers);
    const { usuario } = renderizarApp('/perfil', { sessao: 'PessoaFisica' });
    await usuario.click(await screen.findByRole('button', { name: 'Notificações, nenhuma não lida' }));
    const painel = await screen.findByRole('region', { name: 'Notificações recentes' });

    expect(await within(painel).findByText('Nenhuma notificação por aqui')).toBeInTheDocument();
    expect(within(painel).getByText('Avisos de transferências, cobranças e faturas aparecem aqui.')).toBeInTheDocument();
    expect(within(painel).getByText('Tudo lido')).toBeInTheDocument();
  });

  it('erro: mensagem e "Tentar de novo", que consulta de novo, sem afetar a página por trás', async () => {
    preparar();
    let chamadas = 0;
    servidor.use(
      http.get('*/api/v1/notificacoes', () => (++chamadas === 1 ? problema('qualquer', 500) : HttpResponse.json({ itens: muitasNotificacoes(2), paginaAtual: 1, tamanhoPagina: 5, totalItens: 2 }))),
    );
    const { usuario, painel } = await abrirPainel();

    expect(await within(painel).findByText('Não foi possível carregar as notificações')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Perfil', level: 1 })).toBeInTheDocument();
    await usuario.click(within(painel).getByRole('button', { name: 'Tentar de novo' }));
    expect(await within(painel).findAllByRole('listitem')).toHaveLength(2);
    expect(chamadas).toBe(2);
  });
});
