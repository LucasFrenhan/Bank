import type { ReactNode } from 'react';
import { Link } from 'react-router';
import type { Notificacao } from '../api/cliente';
import { IconeCartao, IconeRecebida, IconeRecibo, IconeInformacao } from '../design/componentes/Icones';
import { formatarDataHora, formatarTempoRelativo } from '../formatacao/data';
import { destinoDe } from './destino';
import estilos from './ItemNotificacao.module.css';
import { useNotificacoes } from './ProvedorNotificacoes';

function icone(tipo: string): ReactNode {
  switch (tipo) {
    case 'transferencia':
      return <IconeRecebida />;
    case 'cobranca':
      return <IconeRecibo />;
    case 'fatura':
      return <IconeCartao />;
    default:
      return <IconeInformacao />;
  }
}

/**
 * Uma notificação, no painel ou na página (specs/029-notificacoes-frontend, FR-012 a FR-017; R5): um único link para o
 * recurso — ou um botão, se o recurso é desconhecido — que marca a não lida sem segurar a navegação. A não lida não
 * depende só da cor: ponto, título em negrito e o texto "Não lida" (no painel, só para leitor de tela).
 */
export function ItemNotificacao({
  notificacao,
  variante,
  aoAbrir,
}: {
  notificacao: Notificacao;
  variante: 'painel' | 'pagina';
  /** Chamado ao abrir (o painel fecha). */
  aoAbrir?: () => void;
}) {
  const { abrir } = useNotificacoes();
  const destino = destinoDe(notificacao);
  const naoLida = notificacao.lidaEm === null;
  const classe = [estilos.item, naoLida ? estilos.naoLida : '', variante === 'pagina' ? estilos.pagina : ''].join(' ');
  const aoClicar = () => {
    abrir(notificacao);
    aoAbrir?.();
  };

  const conteudo = (
    <>
      <span className={estilos.icone} aria-hidden="true">
        {icone(notificacao.recurso.tipo)}
      </span>
      <span className={estilos.texto}>
        <span className={estilos.cabecalho}>
          {naoLida ? <span className={estilos.ponto} aria-hidden="true" /> : null}
          <span className={estilos.titulo}>{notificacao.titulo}</span>
          {naoLida ? (
            <span className={variante === 'pagina' ? estilos.selo : 'apenas-leitor-de-tela'}>Não lida</span>
          ) : null}
          <time className={estilos.quando} dateTime={notificacao.criadoEm} title={formatarDataHora(notificacao.criadoEm)}>
            {formatarTempoRelativo(notificacao.criadoEm)}
          </time>
        </span>
        <span className={estilos.mensagem}>{notificacao.mensagem}</span>
      </span>
    </>
  );

  return (
    <li className={estilos.linha}>
      {destino ? (
        <Link to={destino} className={classe} onClick={aoClicar}>
          {conteudo}
        </Link>
      ) : (
        <button type="button" className={classe} onClick={aoClicar}>
          {conteudo}
        </button>
      )}
    </li>
  );
}
