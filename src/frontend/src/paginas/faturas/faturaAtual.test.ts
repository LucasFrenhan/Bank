import { renderHook, waitFor } from '@testing-library/react';
import { http } from 'msw';
import type { Fatura } from '../../api/cliente';
import { FATURAS_ATUAL_COM_SEGUNDA, FATURAS_COM_FUTURAS, FATURAS_DUAS_PAGINAS, fatura, paginado, problema } from '../../testes/handlers';
import { servidor } from '../../testes/setup';
import { enderecoLista, faturaAtual, lerParametrosLista, origemDaLista, useFaturaAtual } from './faturaAtual';

/** Regras da navegação das faturas (specs/031-navegacao-faturas, data-model; research R1, R2 e R4). */

const comoFaturas = (itens: object[]) => itens as Fatura[];

describe('faturaAtual', () => {
  it('é a do período atual, não a primeira da lista (futura)', () => {
    expect(faturaAtual(comoFaturas(FATURAS_COM_FUTURAS))).toMatchObject({ competencia: '2026-12', periodo: 'atual' });
  });

  it('com duas no mês atual, é a de maior sequência', () => {
    expect(faturaAtual(comoFaturas(FATURAS_ATUAL_COM_SEGUNDA))).toMatchObject({ competencia: '2026-12', sequencia: 2 });
    expect(faturaAtual(comoFaturas([...FATURAS_ATUAL_COM_SEGUNDA].reverse()))).toMatchObject({ sequencia: 2 });
  });

  it('sem fatura do período atual, nenhuma', () => {
    expect(faturaAtual(comoFaturas([fatura({ periodo: 'passada' })]))).toBeNull();
    expect(faturaAtual([])).toBeNull();
  });
});

describe('enderecoLista', () => {
  it('sem fatura, a lista; com fatura, o destaque e a sequência só acima de 1', () => {
    expect(enderecoLista()).toBe('/cartao/faturas');
    expect(enderecoLista({ competencia: '2026-10', sequencia: 1 })).toBe('/cartao/faturas?destaque=2026-10');
    expect(enderecoLista({ competencia: '2026-10', sequencia: '2' })).toBe('/cartao/faturas?destaque=2026-10&sequencia=2');
  });
});

describe('lerParametrosLista', () => {
  const ler = (query: string) => lerParametrosLista(new URLSearchParams(query));

  it('destaque válido, com e sem sequência', () => {
    expect(ler('destaque=2026-10')).toEqual({ pagina: 1, destaque: { competencia: '2026-10', sequencia: 1 } });
    expect(ler('pagina=3&destaque=2026-10&sequencia=2')).toEqual({ pagina: 3, destaque: { competencia: '2026-10', sequencia: 2 } });
  });

  it.each(['destaque=2026-13', 'destaque=abc', 'destaque=2026-1', 'destaque=', 'destaque=2026-00', 'sequencia=2', ''])(
    '"%s": sem destaque',
    (query) => expect(ler(query).destaque).toBeNull(),
  );

  it.each(['0', '-1', '1.5', 'x', ''])('sequência "%s" vale 1', (sequencia) => {
    expect(ler(`destaque=2026-10&sequencia=${sequencia}`).destaque).toEqual({ competencia: '2026-10', sequencia: 1 });
  });

  it.each(['0', '-2', 'x', '1.5'])('página "%s" vale 1', (pagina) => expect(ler(`pagina=${pagina}`).pagina).toBe(1));
});

describe('origemDaLista', () => {
  it('aceita só um endereço da lista', () => {
    expect(origemDaLista({ lista: '/cartao/faturas?pagina=2&destaque=2026-10' })).toBe('/cartao/faturas?pagina=2&destaque=2026-10');
    expect(origemDaLista({ lista: '/cartao/faturas' })).toBe('/cartao/faturas');
  });

  it.each([null, undefined, 'texto', {}, { lista: 3 }, { lista: '/cobrancas' }, { lista: '/cartao/faturasx' }, { lista: '//exemplo.com/cartao/faturas' }])(
    '%j: a lista no estado inicial',
    (estado) => expect(origemDaLista(estado)).toBe('/cartao/faturas'),
  );
});

describe('useFaturaAtual', () => {
  it('lê 100 por vez e segue para a página seguinte até achar a atual', async () => {
    const pedidos: string[] = [];
    servidor.use(
      http.get('*/api/v1/faturas', ({ request }) => {
        pedidos.push(new URL(request.url).search);
      }),
      paginado('/api/v1/faturas', FATURAS_DUAS_PAGINAS),
    );
    const { result } = renderHook(() => useFaturaAtual());

    await waitFor(() => expect(result.current.estado).toBe('pronto'));
    expect(result.current.estado === 'pronto' && result.current.dados).toMatchObject({ competencia: '2026-12', total: 55 });
    expect(pedidos).toEqual(['?pagina=1&tamanhoPagina=100', '?pagina=2&tamanhoPagina=100']);
  });

  it('no caso comum, uma chamada só', async () => {
    let chamadas = 0;
    servidor.use(
      http.get('*/api/v1/faturas', () => {
        chamadas++;
      }),
      paginado('/api/v1/faturas', FATURAS_COM_FUTURAS),
    );
    const { result } = renderHook(() => useFaturaAtual());

    await waitFor(() => expect(result.current.estado).toBe('pronto'));
    expect(chamadas).toBe(1);
  });

  it('sem cartão ou sem a atual: nenhuma, sem erro; outra falha é erro', async () => {
    const semCartao = renderHook(() => useFaturaAtual());
    await waitFor(() => expect(semCartao.result.current).toMatchObject({ estado: 'pronto', dados: null }));
    semCartao.unmount();

    servidor.use(paginado('/api/v1/faturas', [fatura({ periodo: 'passada' })]));
    const semAtual = renderHook(() => useFaturaAtual());
    await waitFor(() => expect(semAtual.result.current).toMatchObject({ estado: 'pronto', dados: null }));
    semAtual.unmount();

    servidor.use(http.get('*/api/v1/faturas', () => problema('x', 500)));
    const falha = renderHook(() => useFaturaAtual());
    await waitFor(() => expect(falha.result.current.estado).toBe('erro'));
  });
});
