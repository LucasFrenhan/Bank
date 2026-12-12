import { useCallback } from 'react';
import { Link, useSearchParams } from 'react-router';
import { api, type Fatura } from '../../api/cliente';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { formatarData } from '../../formatacao/data';
import { formatarDiaCurto, tituloCompetencia } from '../../formatacao/dia';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useTitulo } from '../comum';
import { ListaPaginada } from '../ListaPaginada';
import linhas from '../ListaPaginada.module.css';
import { SomentePerfil } from '../SomentePerfil';
import estilos from './Faturas.module.css';

/**
 * Faturas da PF por mês, da mais nova para a mais antiga (specs/015-frontend-cartao-credito, US4; FR-019), em seções
 * futuras, atual e passadas (specs/026-parcelamento-compras, FR-014; research R12).
 */
export function Faturas() {
  useTitulo('Faturas');

  return (
    <SomentePerfil tipo="PessoaFisica" titulo="Faturas">
      <Conteudo />
    </SomentePerfil>
  );
}

/** Endereço do detalhe; a sequência só acima de 1 (specs/026-parcelamento-compras). */
export function enderecoFatura(fatura: Pick<Fatura, 'competencia' | 'sequencia'>): string {
  const sequencia = Number(fatura.sequencia);
  return `/cartao/faturas/${fatura.competencia}${sequencia > 1 ? `?sequencia=${sequencia}` : ''}`;
}

/** "Maio de 2027" ou, numa competência com fatura adiantada, "Maio de 2027 · 2ª fatura". */
export function tituloFatura(fatura: Pick<Fatura, 'competencia' | 'sequencia'>): string {
  const sequencia = Number(fatura.sequencia);
  return sequencia > 1 ? `${tituloCompetencia(fatura.competencia)} · ${sequencia}ª fatura` : tituloCompetencia(fatura.competencia);
}

const SECOES = [
  { periodo: 'futura', titulo: 'Próximas faturas' },
  { periodo: 'atual', titulo: 'Fatura atual' },
  { periodo: 'passada', titulo: 'Faturas anteriores' },
] as const;

function detalhe(fatura: Fatura): string {
  switch (fatura.situacao) {
    case 'Paga':
      if (fatura.adiantada) return fatura.pagaEm ? `Adiantada em ${formatarData(fatura.pagaEm)}` : 'Adiantada';
      // Pagamento parcial (specs/027-pagamento-parcial-estorno): o restante foi para a fatura seguinte.
      if (fatura.pagamentoParcial) return fatura.pagaEm ? `Paga parcialmente em ${formatarData(fatura.pagaEm)}` : 'Paga parcialmente';
      return fatura.pagaEm ? `Paga em ${formatarData(fatura.pagaEm)}` : 'Paga';
    case 'Encerrada':
      return 'Nada a pagar';
    case 'Vencida':
      return `Venceu em ${formatarDiaCurto(fatura.vencimento)} · ${diasDeAtraso(fatura.diasAtraso)}`;
    default:
      return `Vence em ${formatarDiaCurto(fatura.vencimento)}`;
  }
}

export function diasDeAtraso(dias: number | string): string {
  return Number(dias) === 1 ? '1 dia de atraso' : `${Number(dias)} dias de atraso`;
}

function Conteudo() {
  const [parametros, definirParametros] = useSearchParams();
  const numero = Number(parametros.get('pagina'));
  const pagina = Number.isInteger(numero) && numero >= 1 ? numero : 1;
  const irParaPagina = useCallback(
    (p: number, substituir?: boolean) => definirParametros(p > 1 ? { pagina: String(p) } : {}, { replace: substituir }),
    [definirParametros],
  );

  return (
    <div className={estilos.pagina}>
      <div>
        <Link to="/cartao" className={estilos.link}>
          Voltar ao cartão
        </Link>
        <h1>Faturas</h1>
      </div>
      <ListaPaginada
          rotulo="Lista de faturas"
          chave="faturas"
          buscar={(p, tamanhoPagina) => api.listarFaturas({ pagina: p, tamanhoPagina })}
          idDe={(f) => `${f.competencia}-${f.sequencia}`}
          pagina={pagina}
          irParaPagina={irParaPagina}
          carregando="Carregando faturas…"
          vazio={{ titulo: 'Nenhuma fatura ainda' }}
        >
          {(itens) => (
            <div className={estilos.secoes}>
              {SECOES.map(({ periodo, titulo }) => {
                const daSecao = itens.filter((f) => f.periodo === periodo);
                return daSecao.length === 0 ? null : (
                  <section key={periodo} aria-label={titulo} className={estilos.secao}>
                    <h2>{titulo}</h2>
                    <ul className={linhas.linhas}>
                      {daSecao.map((f) => (
                        <li key={`${f.competencia}-${f.sequencia}`}>
                          <Link to={enderecoFatura(f)} className={linhas.linha}>
                            <span className={linhas.texto}>
                              <span className={linhas.nome}>{tituloFatura(f)}</span>
                              <span className={linhas.detalhe}>{detalhe(f)}</span>
                            </span>
                            <SeloSituacao situacao={f.situacao} />
                            <span className={linhas.valor}>{formatarCentavos(saldoEmCentavos(f.valorPago ?? f.valorAPagar ?? f.total))}</span>
                          </Link>
                        </li>
                      ))}
                    </ul>
                  </section>
                );
              })}
            </div>
          )}
      </ListaPaginada>
    </div>
  );
}
