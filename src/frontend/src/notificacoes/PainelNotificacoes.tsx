import { useEffect, useRef } from 'react';
import { Link } from 'react-router';
import { api } from '../api/cliente';
import { Botao } from '../design/componentes/Botao';
import { Aviso, Carregando, EstadoVazio } from '../design/componentes/Feedback';
import { useConsulta } from '../paginas/useConsulta';
import { ItemNotificacao } from './ItemNotificacao';
import estilos from './PainelNotificacoes.module.css';
import { useNotificacoes } from './ProvedorNotificacoes';

/** Quantas notificações o painel mostra (FR-025). */
export const ITENS_PAINEL = 5;

function resumo(contagem: number): string {
  if (contagem === 0) return 'Tudo lido';
  return contagem === 1 ? '1 não lida' : `${contagem} não lidas`;
}

/**
 * Painel das notificações recentes (specs/029-notificacoes-frontend, FR-025 a FR-028; R6): região de divulgação, não
 * modal, consultada a cada abertura. O foco vai para o título; Tab percorre as notificações e "Ver todas".
 */
export function PainelNotificacoes({ id, aoFechar }: { id: string; aoFechar: (devolverFoco: boolean) => void }) {
  const { contagem, versao } = useNotificacoes();
  const consulta = useConsulta(`painel|${versao}`, () => api.listarNotificacoes(1, ITENS_PAINEL));
  const titulo = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    titulo.current?.focus();
  }, []);

  return (
    <section id={id} className={estilos.painel} aria-label="Notificações recentes">
      <div className={estilos.cabecalho}>
        <h2 ref={titulo} tabIndex={-1} className={estilos.titulo}>
          Notificações
        </h2>
        {contagem === null ? null : <span className={estilos.resumo}>{resumo(contagem)}</span>}
      </div>

      {consulta.estado === 'carregando' ? (
        <div className={estilos.estado}>
          <Carregando texto="Carregando notificações…" />
        </div>
      ) : consulta.estado === 'erro' ? (
        <div className={estilos.estado}>
          <Aviso variante="erro" titulo="Não foi possível carregar as notificações">
            <Botao variante="secundario" onClick={consulta.recarregar}>
              Tentar de novo
            </Botao>
          </Aviso>
        </div>
      ) : consulta.dados.itens.length === 0 ? (
        <div className={estilos.estado}>
          <EstadoVazio titulo="Nenhuma notificação por aqui" descricao="Avisos de transferências, cobranças e faturas aparecem aqui." />
        </div>
      ) : (
        <ul className={estilos.lista}>
          {consulta.dados.itens.map((n) => (
            <ItemNotificacao key={n.notificacaoId} notificacao={n} variante="painel" aoAbrir={() => aoFechar(false)} />
          ))}
        </ul>
      )}

      <Link to="/notificacoes" className={estilos.verTodas} onClick={() => aoFechar(false)}>
        Ver todas
      </Link>
    </section>
  );
}
