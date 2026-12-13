import { useEffect, useId, useState } from 'react';
import { IconeSino } from '../design/componentes/Icones';
import { useAtualizacaoAutomatica } from '../paginas/cobrancas/useAtualizacaoAutomatica';
import { useNotificacoes } from './ProvedorNotificacoes';
import estilos from './Sino.module.css';

/** A contagem é consultada a cada 30 s com a aba visível (FR-002, FR-003; SC-003, SC-004). */
export const INTERVALO_SINO_MS = 30_000;

/** Nome acessível do botão (contracts/frontend.md, "Sino"). */
export function nomeDoSino(contagem: number | null): string {
  if (contagem === null) return 'Notificações';
  if (contagem === 0) return 'Notificações, nenhuma não lida';
  return contagem === 1 ? 'Notificações, 1 não lida' : `Notificações, ${contagem} não lidas`;
}

function textoAnuncio(contagem: number): string {
  if (contagem === 0) return 'Nenhuma notificação não lida';
  return contagem === 1 ? '1 notificação não lida' : `${contagem} notificações não lidas`;
}

/**
 * Sino com a contagem de não lidas (specs/029-notificacoes-frontend, US1; R4, R6, R7): botão de divulgação que abre o
 * painel; número decorativo ("99+" acima de 99); a mudança da contagem é anunciada numa região educada.
 */
export function Sino() {
  const { contagem, atualizarContagem } = useNotificacoes();
  const idPainel = useId();
  const [aberto, definirAberto] = useState(false);

  useEffect(() => {
    if (document.visibilityState === 'visible') void atualizarContagem();
  }, [atualizarContagem]);
  useAtualizacaoAutomatica(true, atualizarContagem, INTERVALO_SINO_MS);

  // Anúncio só quando a contagem muda depois do primeiro valor conhecido neste sino (R7).
  const [vista, definirVista] = useState(contagem);
  const [anuncio, definirAnuncio] = useState('');
  if (contagem !== null && contagem !== vista) {
    definirVista(contagem);
    if (vista !== null) definirAnuncio(textoAnuncio(contagem));
  }

  return (
    <div className={estilos.sino}>
      <button
        type="button"
        className={estilos.botao}
        aria-label={nomeDoSino(contagem)}
        aria-expanded={aberto}
        aria-controls={idPainel}
        onClick={() => definirAberto((a) => !a)}
      >
        <IconeSino />
        {contagem ? (
          <span className={estilos.numero} aria-hidden="true">
            {contagem > 99 ? '99+' : contagem}
          </span>
        ) : null}
      </button>
      <span className="apenas-leitor-de-tela" role="status" aria-live="polite">
        {anuncio}
      </span>
    </div>
  );
}
