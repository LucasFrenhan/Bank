import { act, render, screen, waitFor } from '@testing-library/react';
import { useEffect } from 'react';
import { http, HttpResponse } from 'msw';
import type { Notificacao } from '../api/cliente';
import { criarSessao, salvarSessao } from '../sessao/armazenamento';
import { ProvedorSessao } from '../sessao/ContextoSessao';
import { notificacao, PRAZOS_SESSAO, problema, sessaoEmitida, tokenFalso } from '../testes/handlers';
import { servidor } from '../testes/setup';
import { ProvedorNotificacoes, useNotificacoes, type ContextoNotificacoesValor } from './ProvedorNotificacoes';

const capturado: { valor: ContextoNotificacoesValor | null } = { valor: null };
const contexto = {
  atualizarContagem: () => capturado.valor!.atualizarContagem(),
  abrir: (n: Notificacao) => capturado.valor!.abrir(n),
  get versao() {
    return capturado.valor!.versao;
  },
};

function Expor() {
  const valor = useNotificacoes();
  useEffect(() => {
    capturado.valor = valor;
  });
  return <output data-testid="contagem">{valor.contagem === null ? 'desconhecida' : String(valor.contagem)}</output>;
}

function renderizar() {
  const sessao = criarSessao(tokenFalso('PessoaFisica'), PRAZOS_SESSAO);
  if (sessao) salvarSessao(sessao);
  render(
    <ProvedorSessao>
      <ProvedorNotificacoes>
        <Expor />
      </ProvedorNotificacoes>
    </ProvedorSessao>,
  );
}

function contagemDe(...respostas: (number | 'falha' | 'nao-autenticado')[]) {
  let chamada = 0;
  servidor.use(
    http.get('*/api/v1/notificacoes/nao-lidas/contagem', () => {
      const resposta = respostas[Math.min(chamada++, respostas.length - 1)];
      if (resposta === 'falha') return HttpResponse.error();
      if (resposta === 'nao-autenticado') return problema('nao-autenticado', 401);
      return HttpResponse.json({ naoLidas: resposta });
    }),
  );
  return () => chamada;
}

function marcacoes(status: 200 | 404 | 'falha' = 200) {
  const ids: string[] = [];
  servidor.use(
    http.post('*/api/v1/notificacoes/:id/lida', ({ params }) => {
      ids.push(String(params.id));
      if (status === 'falha') return HttpResponse.error();
      if (status === 404) return problema('notificacao-nao-encontrada', 404);
      return HttpResponse.json(notificacao({ notificacaoId: String(params.id), lidaEm: '2026-12-13T12:00:00Z' }));
    }),
  );
  return ids;
}

const texto = () => screen.getByTestId('contagem').textContent;

describe('ProvedorNotificacoes (specs/029-notificacoes-frontend, R4)', () => {
  it('começa desconhecida e guarda o número depois de atualizar', async () => {
    contagemDe(3);
    renderizar();
    expect(texto()).toBe('desconhecida');

    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('3');
  });

  it('falha volta a desconhecida sem lançar', async () => {
    contagemDe(3, 'falha');
    renderizar();
    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('3');

    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('desconhecida');
  });

  it('401 fica com a sessão: encerrada, o sino some e nada mais é consultado', async () => {
    const chamadas = contagemDe(2, 'nao-autenticado');
    renderizar();
    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('2');

    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('desconhecida');
    const depoisDoEncerramento = chamadas();
    await act(() => contexto.atualizarContagem());
    expect(chamadas()).toBe(depoisDoEncerramento);
  });

  it('401 com a sessão renovada repete a consulta e guarda o número', async () => {
    contagemDe(2, 'nao-autenticado', 5);
    servidor.use(http.post('*/api/v1/autenticacao/renovar', () => HttpResponse.json(sessaoEmitida())));
    renderizar();
    await act(() => contexto.atualizarContagem());

    await act(() => contexto.atualizarContagem());
    expect(texto()).toBe('5');
  });

  it('abrir uma não lida marca uma vez e depois atualiza a contagem', async () => {
    const chamadas = contagemDe(2, 1);
    const ids = marcacoes();
    renderizar();
    await act(() => contexto.atualizarContagem());

    const n: Notificacao = notificacao({ notificacaoId: 'n-1', lidaEm: null });
    act(() => contexto.abrir(n));

    await waitFor(() => expect(texto()).toBe('1'));
    expect(ids).toEqual(['n-1']);
    expect(chamadas()).toBe(2);
  });

  it('abrir uma lida não marca', async () => {
    contagemDe(0);
    const ids = marcacoes();
    renderizar();

    act(() => contexto.abrir(notificacao({ lidaEm: '2026-12-12T12:00:00Z' })));
    await act(() => new Promise((r) => setTimeout(r, 20)));
    expect(ids).toEqual([]);
  });

  it.each([404, 'falha'] as const)('marcação com %s não lança e a contagem segue', async (status) => {
    contagemDe(2, 2);
    const ids = marcacoes(status);
    renderizar();

    act(() => contexto.abrir(notificacao({ notificacaoId: 'n-2', lidaEm: null })));
    await waitFor(() => expect(texto()).toBe('2'));
    expect(ids).toEqual(['n-2']);
  });

  it('abrir sinaliza que a lista mudou', async () => {
    contagemDe(1);
    marcacoes();
    renderizar();
    const antes = contexto.versao;

    act(() => contexto.abrir(notificacao({ lidaEm: null })));
    await waitFor(() => expect(contexto.versao).toBeGreaterThan(antes));
  });
});
