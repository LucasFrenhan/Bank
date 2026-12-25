import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import type { Notificacao } from '../api/cliente';
import { criarSessao, salvarSessao } from '../sessao/armazenamento';
import { ProvedorSessao } from '../sessao/ContextoSessao';
import { caixaDe, notificacao, notificacoesExemplo, PRAZOS_SESSAO, tokenFalso } from '../testes/handlers';
import { servidor } from '../testes/setup';
import { ItemNotificacao } from './ItemNotificacao';
import { ProvedorNotificacoes } from './ProvedorNotificacoes';

/** Item de notificação no painel e na página (specs/029-notificacoes-frontend, FR-012 a FR-017; R5, R9). */

function renderizar(n: Notificacao, variante: 'painel' | 'pagina', aoAbrir = vi.fn()) {
  const sessao = criarSessao(tokenFalso('PessoaFisica'), PRAZOS_SESSAO);
  if (sessao) salvarSessao(sessao);
  render(
    <MemoryRouter>
      <ProvedorSessao>
        <ProvedorNotificacoes>
          <ul>
            <ItemNotificacao notificacao={n} variante={variante} aoAbrir={aoAbrir} />
          </ul>
        </ProvedorNotificacoes>
      </ProvedorSessao>
    </MemoryRouter>,
  );
  return aoAbrir;
}

describe('ItemNotificacao', () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true, toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-13T15:00:00Z'));
  });

  it('um único link para o destino, com título, "Não lida", mensagem e tempo no nome', () => {
    renderizar(notificacao(), 'painel');

    const links = screen.getAllByRole('link');
    expect(links).toHaveLength(1);
    expect(links[0]).toHaveAttribute('href', '/transferencias/019a8f55-2222-7890-abcd-ef1234567890');
    expect(links[0]).toHaveAccessibleName(/Transferência recebida/);
    expect(links[0]).toHaveAccessibleName(/Não lida/);
    expect(links[0]).toHaveAccessibleName(/Você recebeu R\$ 150,00 de Maria Souza\./);
    expect(links[0]).toHaveAccessibleName(/há 5 min/);
  });

  it('lida: sem "Não lida"', () => {
    renderizar(notificacao({ lidaEm: '2026-12-13T14:58:00Z' }), 'pagina');

    expect(screen.getByRole('link')).not.toHaveAccessibleName(/Não lida/);
    expect(screen.queryByText('Não lida')).not.toBeInTheDocument();
  });

  it('<time> com a data ISO, o texto relativo e a data completa no title', () => {
    renderizar(notificacao({ criadoEm: '2026-12-10T21:41:00Z' }), 'painel');

    const tempo = screen.getByText('10 dez');
    expect(tempo.tagName).toBe('TIME');
    expect(tempo).toHaveAttribute('datetime', '2026-12-10T21:41:00Z');
    expect(tempo).toHaveAttribute('title', '10 dez 2026, 18:41');
  });

  it('não lida no painel: "Não lida" só para leitor de tela', () => {
    renderizar(notificacao(), 'painel');

    expect(screen.getByText('Não lida')).toHaveClass('apenas-leitor-de-tela');
  });

  it('não lida na página: selo "Não lida" visível', () => {
    renderizar(notificacao(), 'pagina');

    expect(screen.getByText('Não lida')).not.toHaveClass('apenas-leitor-de-tela');
  });

  it('cobrança e fatura levam à cobrança pelo id e à lista com a fatura em destaque', () => {
    const [cobranca, , fatura, , adiantada] = notificacoesExemplo();
    renderizar(cobranca!, 'pagina');
    expect(screen.getByRole('link')).toHaveAttribute('href', '/cobrancas/id/019a8f77-1111-7890-abcd-ef1234567890');

    renderizar(fatura!, 'pagina');
    renderizar(adiantada!, 'pagina');
    const [, daFatura, daAdiantada] = screen.getAllByRole('link');
    expect(daFatura).toHaveAttribute('href', '/cartao/faturas?destaque=2026-12');
    expect(daAdiantada).toHaveAttribute('href', '/cartao/faturas?destaque=2026-11&sequencia=2');
  });

  it('abrir uma não lida chama aoAbrir e marca como lida', async () => {
    const caixa = caixaDe([notificacao()]);
    servidor.use(...caixa.handlers);
    const aoAbrir = renderizar(notificacao(), 'painel');

    await userEvent.click(screen.getByRole('link'));
    expect(aoAbrir).toHaveBeenCalledTimes(1);
    await vi.waitFor(() => expect(caixa.estado.marcadas).toEqual([notificacao().notificacaoId]));
  });

  it('recurso desconhecido: um <button> que só marca como lida', async () => {
    const desconhecida = notificacao({
      notificacaoId: 'n-x',
      tipo: 'EmprestimoAprovado',
      recurso: { tipo: 'emprestimo', id: 'r-1', competencia: null, sequencia: null },
    });
    const caixa = caixaDe([desconhecida]);
    servidor.use(...caixa.handlers);
    renderizar(desconhecida, 'pagina');

    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    const botao = screen.getByRole('button', { name: /Transferência recebida/ });
    expect(within(botao).getByText('Não lida')).toBeInTheDocument();
    await userEvent.click(botao);
    await vi.waitFor(() => expect(caixa.estado.marcadas).toEqual(['n-x']));
  });
});
