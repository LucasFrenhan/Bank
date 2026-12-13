import { createContext, use, useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { api, type Notificacao } from '../api/cliente';
import { useSessao } from '../sessao/ContextoSessao';

export interface ContextoNotificacoesValor {
  /** Não lidas; `null` = desconhecida (antes da 1ª resposta ou depois de uma falha): o sino fica sem número (FR-007). */
  contagem: number | null;
  /** Consulta a contagem; nunca lança. 401 fica com a sessão. */
  atualizarContagem: () => Promise<void>;
  /**
   * Abre uma notificação: a não lida é marcada sem esperar a resposta (a navegação segue na hora; FR-014, FR-015) e,
   * ao terminar, a contagem é atualizada. Falha ou 404 não fazem nada além disso.
   */
  abrir: (notificacao: Notificacao) => void;
  /** Muda quando alguma notificação foi marcada: o painel e a página consultam de novo. */
  versao: number;
  /** Avisa que as notificações mudaram (marcar todas) e atualiza a contagem. */
  aoMudar: () => Promise<void>;
}

const ContextoNotificacoes = createContext<ContextoNotificacoesValor | null>(null);

/**
 * Contagem de não lidas compartilhada pelo sino, pelo painel e pela página (specs/029-notificacoes-frontend, R4), acima
 * das rotas para durar entre páginas. Só consulta com sessão ativa.
 */
export function ProvedorNotificacoes({ children }: { children: ReactNode }) {
  const { sessao } = useSessao();
  const ativa = sessao !== null;
  const [contagem, definirContagem] = useState<number | null>(null);
  const [versao, definirVersao] = useState(0);
  // A resposta mais recente vence: uma consulta lenta não sobrescreve outra que já voltou.
  const sequencia = useRef(0);

  // Desmontado (saída do app ou fim de um teste), nenhuma resposta pendente muda o estado.
  useEffect(
    () => () => {
      sequencia.current++;
    },
    [],
  );

  const atualizarContagem = useCallback(async () => {
    if (!ativa) return;
    const minha = ++sequencia.current;
    const resultado = await api.contarNotificacoesNaoLidas();
    if (minha !== sequencia.current) return;
    if (resultado.ok) {
      definirContagem(Number(resultado.dados.naoLidas));
    } else if (!resultado.erro.encerrarSessao) {
      definirContagem(null);
    }
  }, [ativa]);

  const aoMudar = useCallback(async () => {
    definirVersao((v) => v + 1);
    await atualizarContagem();
  }, [atualizarContagem]);

  const abrir = useCallback(
    (notificacao: Notificacao) => {
      if (notificacao.lidaEm !== null) return;
      void api.marcarNotificacaoLida(notificacao.notificacaoId).then(aoMudar);
    },
    [aoMudar],
  );

  const valor = useMemo(
    () => ({ contagem: ativa ? contagem : null, atualizarContagem, abrir, versao, aoMudar }),
    [ativa, contagem, atualizarContagem, abrir, versao, aoMudar],
  );
  return <ContextoNotificacoes value={valor}>{children}</ContextoNotificacoes>;
}

export function useNotificacoes(): ContextoNotificacoesValor {
  const valor = use(ContextoNotificacoes);
  if (!valor) {
    throw new Error('useNotificacoes precisa estar dentro de ProvedorNotificacoes.');
  }

  return valor;
}
