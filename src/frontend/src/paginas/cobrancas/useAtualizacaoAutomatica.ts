import { useEffect, useRef } from 'react';

export const INTERVALO_ATUALIZACAO_MS = 5_000;

/**
 * Chama `atualizar` a cada `intervaloMs` (padrão 5 s) enquanto `ativa` e com a aba visível, sem sobrepor chamadas
 * (specs/015, FR-012; research R7). Ao voltar para a aba, atualiza na hora. O sino usa 30 s (specs/029, R4).
 */
export function useAtualizacaoAutomatica(ativa: boolean, atualizar: () => Promise<unknown>, intervaloMs = INTERVALO_ATUALIZACAO_MS): void {
  const atualizarRef = useRef(atualizar);
  useEffect(() => {
    atualizarRef.current = atualizar;
  });

  useEffect(() => {
    if (!ativa) return undefined;
    let emAndamento = false;

    const executar = async () => {
      if (emAndamento || document.visibilityState !== 'visible') return;
      emAndamento = true;
      await atualizarRef.current();
      emAndamento = false;
    };
    const temporizador = window.setInterval(() => void executar(), intervaloMs);
    const aoMudar = () => void executar();
    document.addEventListener('visibilitychange', aoMudar);
    return () => {
      window.clearInterval(temporizador);
      document.removeEventListener('visibilitychange', aoMudar);
    };
  }, [ativa, intervaloMs]);
}
