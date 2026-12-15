import { act, render, screen, waitFor } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { MemoryRouter } from 'react-router';
import { criarSessao, salvarSessao } from '../sessao/armazenamento';
import { ProvedorSessao } from '../sessao/ContextoSessao';
import { PRAZOS_SESSAO, tokenFalso } from '../testes/handlers';
import { servidor } from '../testes/setup';
import { ProvedorNotificacoes } from './ProvedorNotificacoes';
import { INTERVALO_SINO_MS, Sino } from './Sino';

/** Sino com a contagem (specs/029-notificacoes-frontend, US1; FR-001 a FR-007; R4, R7). */

function contagens(...valores: (number | 'falha')[]) {
  const estado = { consultas: 0 };
  servidor.use(
    http.get('*/api/v1/notificacoes/nao-lidas/contagem', () => {
      const valor = valores[Math.min(estado.consultas++, valores.length - 1)];
      return valor === 'falha' ? HttpResponse.error() : HttpResponse.json({ naoLidas: valor });
    }),
  );
  return estado;
}

function renderizar() {
  const sessao = criarSessao(tokenFalso('PessoaFisica'), PRAZOS_SESSAO);
  if (sessao) salvarSessao(sessao);
  return render(
    <MemoryRouter>
      <ProvedorSessao>
        <ProvedorNotificacoes>
          <Sino />
        </ProvedorNotificacoes>
      </ProvedorSessao>
    </MemoryRouter>,
  );
}

function definirVisibilidade(estado: DocumentVisibilityState) {
  Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => estado });
  document.dispatchEvent(new Event('visibilitychange'));
}

const avancar = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
const anuncio = () => screen.getByRole('status');

describe('Sino (US1)', () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true, toFake: ['setInterval', 'clearInterval'] });
  });

  afterEach(() => {
    Reflect.deleteProperty(document, 'visibilityState');
  });

  it.each([
    [3, 'Notificações, 3 não lidas', '3'],
    [1, 'Notificações, 1 não lida', '1'],
    [99, 'Notificações, 99 não lidas', '99'],
    [134, 'Notificações, 134 não lidas', '99+'],
  ])('com %i: nome "%s" e número "%s" decorativo', async (naoLidas, nome, numero) => {
    contagens(naoLidas);
    renderizar();

    const botao = await screen.findByRole('button', { name: nome });
    const visivel = screen.getByText(numero);
    expect(botao).toContainElement(visivel);
    expect(visivel).toHaveAttribute('aria-hidden', 'true');
  });

  it('com 0, sem número e "nenhuma não lida"', async () => {
    contagens(0);
    const { container } = renderizar();

    const botao = await screen.findByRole('button', { name: 'Notificações, nenhuma não lida' });
    expect(botao.textContent).toBe('');
    expect(container.querySelector('[aria-hidden="true"]:not(svg)')).toBeNull();
  });

  it('falha na contagem: sem número, nome "Notificações" e nenhuma mensagem de erro', async () => {
    const estado = contagens('falha');
    renderizar();

    await waitFor(() => expect(estado.consultas).toBe(1));
    const botao = screen.getByRole('button', { name: 'Notificações' });
    expect(botao.textContent).toBe('');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(anuncio()).toBeEmptyDOMElement();
  });

  it('botão de divulgação: aria-expanded falso e aria-controls do painel', async () => {
    contagens(2);
    renderizar();

    const botao = await screen.findByRole('button', { name: 'Notificações, 2 não lidas' });
    expect(botao).toHaveAttribute('aria-expanded', 'false');
    expect(botao.getAttribute('aria-controls')).toBeTruthy();
  });

  it('consulta ao montar e a cada 30 s', async () => {
    // Sem shouldAdvanceTime: o tempo real gasto até aqui não pode contar para os 30 s.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const estado = contagens(3, 4);
    renderizar();
    await screen.findByRole('button', { name: 'Notificações, 3 não lidas' });
    expect(estado.consultas).toBe(1);

    await avancar(INTERVALO_SINO_MS - 1);
    expect(estado.consultas).toBe(1);
    await avancar(1);
    await screen.findByRole('button', { name: 'Notificações, 4 não lidas' });
    expect(estado.consultas).toBe(2);
    expect(INTERVALO_SINO_MS).toBe(30_000);
  });

  it('aba oculta: nenhuma consulta; ao voltar, uma', async () => {
    const estado = contagens(3);
    renderizar();
    await waitFor(() => expect(estado.consultas).toBe(1));

    act(() => definirVisibilidade('hidden'));
    await avancar(5 * INTERVALO_SINO_MS);
    expect(estado.consultas).toBe(1);

    act(() => definirVisibilidade('visible'));
    await waitFor(() => expect(estado.consultas).toBe(2));
  });

  it('aba oculta ao montar: não consulta até voltar', async () => {
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'hidden' });
    const estado = contagens(3);
    renderizar();
    await avancar(INTERVALO_SINO_MS);
    expect(estado.consultas).toBe(0);

    act(() => definirVisibilidade('visible'));
    await screen.findByRole('button', { name: 'Notificações, 3 não lidas' });
  });

  it('anuncia só quando a contagem muda depois do primeiro valor, uma vez por mudança', async () => {
    contagens(3, 3, 4, 4, 0);
    renderizar();
    await screen.findByRole('button', { name: 'Notificações, 3 não lidas' });
    expect(anuncio()).toBeEmptyDOMElement();

    await avancar(INTERVALO_SINO_MS);
    expect(anuncio()).toBeEmptyDOMElement();

    await avancar(INTERVALO_SINO_MS);
    await waitFor(() => expect(anuncio()).toHaveTextContent('4 notificações não lidas'));
    expect(anuncio()).toHaveAttribute('aria-live', 'polite');

    await avancar(INTERVALO_SINO_MS);
    expect(anuncio()).toHaveTextContent(/^4 notificações não lidas$/);

    await avancar(INTERVALO_SINO_MS);
    await waitFor(() => expect(anuncio()).toHaveTextContent('Nenhuma notificação não lida'));
  });

  it('anuncia "1 notificação não lida" no singular', async () => {
    contagens(0, 1);
    renderizar();
    await screen.findByRole('button', { name: 'Notificações, nenhuma não lida' });

    await avancar(INTERVALO_SINO_MS);
    await waitFor(() => expect(anuncio()).toHaveTextContent('1 notificação não lida'));
  });
});
