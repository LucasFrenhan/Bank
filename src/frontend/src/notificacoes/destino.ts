import type { Notificacao } from '../api/cliente';

/**
 * Para onde a notificação leva (specs/029-notificacoes-frontend, R5): o comprovante, a cobrança pelo id (R3) ou a fatura
 * exata (R2). Recurso desconhecido não tem destino (`null`): a notificação só é marcada como lida (FR-017).
 */
export function destinoDe(notificacao: Notificacao): string | null {
  const { tipo, id, competencia, sequencia } = notificacao.recurso;
  const caminhoId = encodeURIComponent(id);
  switch (tipo) {
    case 'transferencia':
      return `/transferencias/${caminhoId}`;
    case 'cobranca':
      return `/cobrancas/id/${caminhoId}`;
    case 'fatura': {
      if (!competencia) return '/cartao/faturas';
      const n = Number(sequencia ?? 1);
      return `/cartao/faturas/${encodeURIComponent(competencia)}${n > 1 ? `?sequencia=${n}` : ''}`;
    }
    default:
      return null;
  }
}
