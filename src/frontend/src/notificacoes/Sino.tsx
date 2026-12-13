import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { IconeSino } from '../design/componentes/Icones';
import { useAtualizacaoAutomatica } from '../paginas/cobrancas/useAtualizacaoAutomatica';
import { PainelNotificacoes } from './PainelNotificacoes';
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
  const conteiner = useRef<HTMLDivElement>(null);
  const botao = useRef<HTMLButtonElement>(null);

  // Fecha por Esc, clique fora, novo clique no sino, "Ver todas" ou ao abrir uma notificação; sem navegar, o foco
  // volta ao sino (R6).
  const fechar = useCallback((devolverFoco: boolean) => {
    definirAberto(false);
    if (devolverFoco) botao.current?.focus();
  }, []);

  useEffect(() => {
    if (!aberto) return undefined;
    const aoTocar = (evento: PointerEvent) => {
      if (evento.target instanceof Node && !conteiner.current?.contains(evento.target)) fechar(true);
    };
    // Esc com o foco no sino ou no painel (fora dele, o painel não tem o foco e o Esc é de quem tem).
    const aoTeclar = (evento: KeyboardEvent) => {
      if (evento.key === 'Escape' && evento.target instanceof Node && conteiner.current?.contains(evento.target)) fechar(true);
    };
    document.addEventListener('pointerdown', aoTocar);
    document.addEventListener('keydown', aoTeclar);
    return () => {
      document.removeEventListener('pointerdown', aoTocar);
      document.removeEventListener('keydown', aoTeclar);
    };
  }, [aberto, fechar]);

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
    <div className={estilos.sino} ref={conteiner}>
      <button
        ref={botao}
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
      {aberto ? <PainelNotificacoes id={idPainel} aoFechar={fechar} /> : null}
    </div>
  );
}
