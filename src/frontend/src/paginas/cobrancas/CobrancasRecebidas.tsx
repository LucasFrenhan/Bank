import { useCallback } from 'react';
import { Link, useLocation } from 'react-router';
import { api } from '../../api/cliente';
import { caminhoDaCobranca } from '../../cobrancas/codigo';
import { textoDoPrazo } from '../../cobrancas/prazo';
import { FILTROS_SITUACAO, SITUACOES, STATUS_API } from '../../cobrancas/situacoes';
import { Filtros } from '../../design/componentes/Filtros';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useTitulo } from '../comum';
import { ListaPaginada } from '../ListaPaginada';
import linhas from '../ListaPaginada.module.css';
import { SomentePerfil } from '../SomentePerfil';
import { useFiltroPagina } from '../useFiltroPagina';
import estilos from './Cobrancas.module.css';

/** Cobranças enviadas por lojas à PF (specs/030-cobrancas-recebidas, US2; FR-012 a FR-015). */
export function CobrancasRecebidas() {
  useTitulo('Cobranças recebidas');

  return (
    <SomentePerfil tipo="PessoaFisica" titulo="Cobranças recebidas" descricao="As cobranças recebidas são para contas Pessoa Física.">
      <Conteudo />
    </SomentePerfil>
  );
}

function Conteudo() {
  const { filtro, pagina, irPara } = useFiltroPagina(SITUACOES);
  const { pathname, search } = useLocation();
  const irParaPagina = useCallback((p: number, substituir?: boolean) => irPara(filtro, p, substituir), [filtro, irPara]);

  return (
    <div className={estilos.pagina}>
      <h1>Cobranças recebidas</h1>
      <Filtros rotulo="Filtrar cobranças" opcoes={FILTROS_SITUACAO} atual={filtro} aoEscolher={(valor) => irPara(valor, 1)} />
      <ListaPaginada
        rotulo="Lista de cobranças recebidas"
        chave={filtro ?? 'todas'}
        buscar={(p, tamanhoPagina) =>
          api.listarCobrancasRecebidas({ pagina: p, tamanhoPagina, ...(filtro ? { status: STATUS_API[filtro] } : {}) })
        }
        idDe={(c) => c.cobrancaId}
        pagina={pagina}
        irParaPagina={irParaPagina}
        carregando="Carregando cobranças…"
        vazio={
          filtro
            ? { titulo: 'Nenhuma cobrança nesta situação' }
            : { titulo: 'Nenhuma cobrança recebida', descricao: 'Quando uma loja enviar uma cobrança para você, ela aparece aqui.' }
        }
      >
        {(itens) => (
          <ul className={linhas.linhas}>
            {itens.map((c) => {
              const prazo = textoDoPrazo(c);
              return (
                <li key={c.cobrancaId}>
                  {/* A volta da cobrança mantém o filtro e a página (R13). */}
                  <Link to={caminhoDaCobranca(c.codigo)} state={{ voltarPara: pathname + search }} className={linhas.linha}>
                    <span className={linhas.texto}>
                      <span className={linhas.nome}>{c.lojista.nome}</span>
                      <span className={linhas.detalhe}>{c.descricao}</span>
                      {prazo ? <span className={linhas.detalhe}>{prazo}</span> : null}
                    </span>
                    <SeloSituacao situacao={c.status} />
                    <span className={linhas.valor}>{formatarCentavos(saldoEmCentavos(c.valor))}</span>
                  </Link>
                </li>
              );
            })}
          </ul>
        )}
      </ListaPaginada>
    </div>
  );
}
