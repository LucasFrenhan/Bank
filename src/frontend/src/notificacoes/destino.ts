import type { Notificacao } from '../api/cliente';
import { enderecoLista } from '../paginas/faturas/faturaAtual';

/**
 * Para onde a notificação leva (specs/029-notificacoes-frontend, R5): o comprovante, a cobrança pelo id (R3) ou a lista
 * de faturas com a fatura exata em destaque (specs/031-navegacao-faturas, FR-010, que substitui o R2 da spec 029). Sem
 * competência, a lista com a atual. Recurso desconhecido não tem destino (`null`): a notificação só é marcada como lida
 * (FR-017).
 */
export function destinoDe(notificacao: Notificacao): string | null {
  const { tipo, id, competencia, sequencia } = notificacao.recurso;
  const caminhoId = encodeURIComponent(id);
  switch (tipo) {
    case 'transferencia':
      return `/transferencias/${caminhoId}`;
    case 'cobranca':
      return `/cobrancas/id/${caminhoId}`;
    case 'fatura':
      return competencia ? enderecoLista({ competencia: encodeURIComponent(competencia), sequencia: sequencia ?? 1 }) : enderecoLista();
    default:
      return null;
  }
}
