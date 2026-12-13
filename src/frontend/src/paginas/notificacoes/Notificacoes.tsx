import { useCallback, useRef, useState } from 'react';
import { api } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import { Botao } from '../../design/componentes/Botao';
import { AvisoErro } from '../../design/componentes/Feedback';
import { Filtros } from '../../design/componentes/Filtros';
import { ItemNotificacao } from '../../notificacoes/ItemNotificacao';
import { useNotificacoes } from '../../notificacoes/ProvedorNotificacoes';
import { useTitulo } from '../comum';
import { ListaPaginada } from '../ListaPaginada';
import { useFiltroPagina } from '../useFiltroPagina';
import { useLarguraDesktop } from '../useLarguraDesktop';
import estilos from './Notificacoes.module.css';

const VALORES = ['nao-lidas'] as const;

function confirmacao(marcadas: number): string {
  return marcadas === 1 ? '1 notificação marcada como lida.' : `${marcadas} notificações marcadas como lidas.`;
}

/**
 * Histórico de notificações dos últimos 90 dias (specs/029-notificacoes-frontend, FR-008 a FR-013; R8): filtro "Todas /
 * Não lidas" e página no endereço, lista paginada do sistema e "Marcar todas como lidas".
 */
export function Notificacoes() {
  useTitulo('Notificações');
  const desktop = useLarguraDesktop();
  const { contagem, versao, aoMudar } = useNotificacoes();
  const { filtro, pagina, irPara } = useFiltroPagina(VALORES);
  const irParaPagina = useCallback((p: number, substituir?: boolean) => irPara(filtro, p, substituir), [filtro, irPara]);
  const [naoLidaNaPagina, definirNaoLidaNaPagina] = useState(false);
  const [marcando, definirMarcando] = useState(false);
  // Trava síncrona: um segundo clique chega antes de o estado "marcando" renderizar.
  const emAndamento = useRef(false);
  const [anuncio, definirAnuncio] = useState('');
  const [erro, definirErro] = useState<MensagemErro | null>(null);

  // Com a contagem desconhecida, a página decide pelo que mostra (data-model, "Página /notificacoes").
  const temNaoLidas = contagem === null ? naoLidaNaPagina : contagem > 0;

  async function marcarTodas() {
    if (emAndamento.current) return;
    emAndamento.current = true;
    definirMarcando(true);
    definirErro(null);
    const resultado = await api.marcarTodasNotificacoesLidas();
    emAndamento.current = false;
    definirMarcando(false);
    if (!resultado.ok) {
      if (!resultado.erro.encerrarSessao) definirErro(resultado.erro);
      return;
    }

    definirAnuncio(confirmacao(Number(resultado.dados.marcadas)));
    await aoMudar();
  }

  const botaoMarcar = temNaoLidas ? (
    <Botao variante="secundario" carregando={marcando} onClick={() => void marcarTodas()}>
      Marcar todas como lidas
    </Botao>
  ) : null;

  return (
    <div className={estilos.pagina}>
      <div className={estilos.topo}>
        <h1>Notificações</h1>
        {desktop ? null : botaoMarcar}
      </div>

      <div className={estilos.linhaFiltros}>
        <div className={estilos.filtros}>
          <Filtros
            rotulo="Mostrar"
            opcoes={[
              { rotulo: 'Todas', valor: null },
              { rotulo: contagem ? `Não lidas (${contagem})` : 'Não lidas', valor: 'nao-lidas' as const },
            ]}
            atual={filtro}
            aoEscolher={(valor) => {
              definirAnuncio('');
              irPara(valor, 1);
            }}
          />
        </div>
        {desktop ? botaoMarcar : null}
      </div>

      <p className={estilos.confirmacao} role="status" aria-live="polite">
        {anuncio}
      </p>
      {erro ? <AvisoErro erro={erro} aoTentarDeNovo={() => void marcarTodas()} /> : null}

      <ListaPaginada
        rotulo="Lista de notificações"
        chave={`${filtro ?? 'todas'}|${versao}`}
        buscar={async (p, tamanhoPagina) => {
          const resultado = await api.listarNotificacoes(p, tamanhoPagina, filtro === 'nao-lidas');
          if (resultado.ok) definirNaoLidaNaPagina(resultado.dados.itens.some((n) => n.lidaEm === null));
          return resultado;
        }}
        idDe={(n) => n.notificacaoId}
        pagina={pagina}
        irParaPagina={irParaPagina}
        carregando="Carregando notificações…"
        vazio={
          filtro
            ? {
                titulo: 'Nenhuma notificação não lida',
                descricao: 'Você já viu tudo o que chegou.',
                acao: (
                  <Botao variante="secundario" onClick={() => irPara(null, 1)}>
                    Ver todas
                  </Botao>
                ),
              }
            : {
                titulo: 'Ainda não há notificações',
                descricao:
                  'Quando você receber uma transferência, uma cobrança ou o aviso de uma fatura, ele aparece aqui. Guardamos os últimos 90 dias.',
              }
        }
      >
        {(itens) => (
          <ul className={estilos.lista}>
            {itens.map((n) => (
              <ItemNotificacao key={n.notificacaoId} notificacao={n} variante="pagina" />
            ))}
          </ul>
        )}
      </ListaPaginada>
    </div>
  );
}
