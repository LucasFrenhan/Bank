import { act, renderHook } from '@testing-library/react';
import { INTERVALO_ATUALIZACAO_MS, useAtualizacaoAutomatica } from './useAtualizacaoAutomatica';

function definirVisibilidade(estado: DocumentVisibilityState) {
  Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => estado });
  document.dispatchEvent(new Event('visibilitychange'));
}

describe('atualização automática (specs/015, R7; intervalo informado na specs/029, R4)', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => 'visible' });
  });

  afterEach(() => {
    Reflect.deleteProperty(document, 'visibilityState');
  });

  it('padrão de 5 s, sem mudar os chamadores atuais', async () => {
    const atualizar = vi.fn(() => Promise.resolve());
    renderHook(() => useAtualizacaoAutomatica(true, atualizar));

    await act(() => vi.advanceTimersByTimeAsync(INTERVALO_ATUALIZACAO_MS - 1));
    expect(atualizar).not.toHaveBeenCalled();
    await act(() => vi.advanceTimersByTimeAsync(1));
    expect(atualizar).toHaveBeenCalledTimes(1);
    expect(INTERVALO_ATUALIZACAO_MS).toBe(5_000);
  });

  it('intervalo de 30 s quando informado', async () => {
    const atualizar = vi.fn(() => Promise.resolve());
    renderHook(() => useAtualizacaoAutomatica(true, atualizar, 30_000));

    await act(() => vi.advanceTimersByTimeAsync(29_999));
    expect(atualizar).not.toHaveBeenCalled();
    await act(() => vi.advanceTimersByTimeAsync(1));
    expect(atualizar).toHaveBeenCalledTimes(1);
    await act(() => vi.advanceTimersByTimeAsync(30_000));
    expect(atualizar).toHaveBeenCalledTimes(2);
  });

  it('aba oculta não chama; voltar à aba chama uma vez', async () => {
    const atualizar = vi.fn(() => Promise.resolve());
    renderHook(() => useAtualizacaoAutomatica(true, atualizar, 30_000));

    act(() => definirVisibilidade('hidden'));
    await act(() => vi.advanceTimersByTimeAsync(120_000));
    expect(atualizar).not.toHaveBeenCalled();

    act(() => definirVisibilidade('visible'));
    await act(() => vi.advanceTimersByTimeAsync(0));
    expect(atualizar).toHaveBeenCalledTimes(1);
  });

  it('sem chamadas sobrepostas', async () => {
    let terminar = () => undefined as void;
    const atualizar = vi.fn(() => new Promise<void>((resolver) => (terminar = resolver)));
    renderHook(() => useAtualizacaoAutomatica(true, atualizar, 1_000));

    await act(() => vi.advanceTimersByTimeAsync(5_000));
    expect(atualizar).toHaveBeenCalledTimes(1);
    act(() => terminar());
    await act(() => vi.advanceTimersByTimeAsync(1_000));
    expect(atualizar).toHaveBeenCalledTimes(2);
  });

  it('inativa não chama', async () => {
    const atualizar = vi.fn(() => Promise.resolve());
    renderHook(() => useAtualizacaoAutomatica(false, atualizar, 1_000));

    await act(() => vi.advanceTimersByTimeAsync(10_000));
    expect(atualizar).not.toHaveBeenCalled();
  });
});
