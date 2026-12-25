import { useEffect, useRef, useState } from 'react';
import { Link, useLocation, useParams, useSearchParams } from 'react-router';
import { api, type FaturaDetalhada, type LancamentoFatura } from '../../api/cliente';
import { traduzirErro, type MensagemErro } from '../../api/erros';
import { Aviso, AvisoErro, Carregando, Cartao } from '../../design/componentes/Feedback';
import { Botao } from '../../design/componentes/Botao';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { Trilha } from '../../design/componentes/Trilha';
import { useConfirmacao } from '../../design/componentes/useConfirmacao';
import { formatarDataHora } from '../../formatacao/data';
import { formatarCompetencia, formatarDia, formatarDiaCurto } from '../../formatacao/dia';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useTitulo } from '../comum';
import { SomentePerfil } from '../SomentePerfil';
import { useConsulta } from '../useConsulta';
import { competenciaValida, origemDaLista } from './faturaAtual';
import { diasDeAtraso, tituloFatura } from './Faturas';
import estilos from './Faturas.module.css';
import { PagarFatura } from './PagarFatura';

/**
 * Fatura de um mês e o seu pagamento (specs/015-frontend-cartao-credito, US4 e US5; FR-019 e FR-020), com as parcelas, o
 * quanto falta e o adiantamento (specs/026-parcelamento-compras, US5), o pagamento parcial, os lançamentos de saldo
 * anterior, juros, estorno e crédito e o estado do estorno de cada compra (specs/027-pagamento-parcial-estorno, US4).
 * `?sequencia=` escolhe a fatura seguinte de uma competência com fatura adiantada.
 */
export function Fatura() {
  useTitulo('Fatura');
  const { competencia = '' } = useParams();
  const [parametros] = useSearchParams();
  const local = useLocation();
  const lida = Number(parametros.get('sequencia') ?? '1');
  const sequencia = Number.isInteger(lida) && lida >= 1 ? lida : 1;

  return (
    <SomentePerfil tipo="PessoaFisica" titulo="Fatura">
      <div className={estilos.pagina}>
        <div>
          <Link to={origemDaLista(local.state)} className={estilos.link}>
            Voltar às faturas
          </Link>
          {/* Montada pelo endereço: aparece no carregamento e no erro (specs/031-navegacao-faturas, FR-014). */}
          <Trilha
            niveis={[
              { rotulo: 'Cartão', para: '/cartao' },
              { rotulo: 'Faturas', para: origemDaLista(local.state) },
              { rotulo: competenciaValida(competencia) ? tituloFatura({ competencia, sequencia }) : 'Fatura' },
            ]}
          />
        </div>
        <Conteudo key={`${competencia}-${sequencia}`} competencia={competencia} sequencia={sequencia} />
      </div>
    </SomentePerfil>
  );
}

const NAO_ENCONTRADA = traduzirErro(404, { type: 'urn:bank:problema:fatura-nao-encontrada' });

function Conteudo({ competencia, sequencia }: { competencia: string; sequencia: number }) {
  const consulta = useConsulta(`${competencia}-${sequencia}`, () => api.obterFatura(competencia, sequencia));

  if (consulta.estado === 'carregando') {
    return <Carregando texto="Carregando a fatura…" />;
  }

  if (consulta.estado === 'erro') {
    const inexistente = consulta.erro.codigo === 'fatura-nao-encontrada' || consulta.erro.codigo === 'validacao';
    return (
      <>
        <h1>Fatura</h1>
        <AvisoErro erro={inexistente ? NAO_ENCONTRADA : consulta.erro} aoTentarDeNovo={consulta.recarregar} />
      </>
    );
  }

  return <Detalhe fatura={consulta.dados} definir={consulta.definir} atualizar={consulta.atualizar} />;
}

function rotuloValor(situacao: string): string {
  switch (situacao) {
    case 'Paga':
      return 'Valor pago';
    case 'Disponivel':
    case 'Vencida':
      return 'Valor a pagar hoje';
    case 'Aberta':
      return 'Total até agora';
    default:
      return 'Total';
  }
}

function Detalhe({
  fatura,
  definir,
  atualizar,
}: {
  fatura: FaturaDetalhada;
  definir: (fatura: FaturaDetalhada) => void;
  atualizar: () => Promise<FaturaDetalhada | null>;
}) {
  const { aberta, abrir, fechar, gatilho } = useConfirmacao();
  const [aviso, definirAviso] = useState<MensagemErro | null>(null);
  const [paga, definirPaga] = useState(false);
  const titulo = useRef<HTMLHeadingElement>(null);
  const liberada = fatura.situacao === 'Disponivel' || fatura.situacao === 'Vencida';
  // Aberta (do ciclo atual ou futura) com valor: pode ser adiantada, salvo com fatura vencida no cartão (FR-016, FR-016a).
  const adiantavel = fatura.situacao === 'Aberta' && saldoEmCentavos(fatura.total) > 0;
  const pagavel = liberada || (adiantavel && fatura.adiantamento.disponivel);
  const juros = saldoEmCentavos(fatura.juros);
  const credito = saldoEmCentavos(fatura.creditoDisponivel);
  const sequencia = Number(fatura.sequencia);

  // Depois de pagar ou de a situação mudar, o foco vai para o título: o botão que o tinha saiu da tela.
  const eraPagavel = useRef(pagavel);
  useEffect(() => {
    if (eraPagavel.current && !pagavel) titulo.current?.focus();
    eraPagavel.current = pagavel;
  }, [pagavel]);

  return (
    <>
      <div className={estilos.cabecalho}>
        <h1 ref={titulo} tabIndex={-1}>
          Fatura de {formatarCompetencia(fatura.competencia)}
          {sequencia > 1 ? ` · ${sequencia}ª fatura` : ''}
        </h1>
        <SeloSituacao situacao={fatura.situacao} />
      </div>
      <p className="apenas-leitor-de-tela" role="status" aria-live="polite">
        {paga ? 'Fatura paga' : ''}
      </p>
      {fatura.situacao === 'Vencida' ? (
        <Aviso variante="atencao" titulo={`Fatura vencida há ${diasDeAtraso(fatura.diasAtraso).replace(' de atraso', '')}`}>
          <p>O cartão está bloqueado para novas compras até o pagamento.</p>
        </Aviso>
      ) : null}
      {aviso ? <AvisoErro erro={aviso} /> : null}

      <div className={estilos.grade}>
        <Cartao rotulo="Resumo" className={estilos.quadro}>
          <div>
            <p className={estilos.apoio}>{rotuloValor(fatura.situacao)}</p>
            <p className={estilos.valorGrande}>{formatarCentavos(saldoEmCentavos(fatura.valorPago ?? fatura.valorAPagar ?? fatura.total))}</p>
          </div>
          <dl className={estilos.linhas}>
            <Linha rotulo="Total das compras" valor={formatarCentavos(saldoEmCentavos(fatura.total))} />
            {juros > 0 ? <Linha rotulo={`Juros (${diasDeAtraso(fatura.diasAtraso)})`} valor={formatarCentavos(juros)} /> : null}
            <Linha rotulo="Período" valor={`${formatarDiaCurto(fatura.inicio)} a ${formatarDiaCurto(fatura.fechamento)}`} />
            <Linha rotulo="Fechamento" valor={formatarDia(fatura.fechamento)} />
            <Linha rotulo="Vencimento" valor={formatarDia(fatura.vencimento)} />
            {fatura.pagaEm ? <Linha rotulo={fatura.adiantada ? 'Adiantada em' : 'Paga em'} valor={formatarDataHora(fatura.pagaEm)} /> : null}
            {fatura.pagamentoParcial ? <Linha rotulo="Pagamento" valor="Parcial: o restante foi para a fatura seguinte" /> : null}
            {credito > 0 ? <Linha rotulo="Crédito de estorno" valor={`${formatarCentavos(credito)} para abater as próximas compras`} /> : null}
            {fatura.situacao === 'Encerrada' ? <Linha rotulo="Pagamento" valor="Nada a pagar: os créditos cobriram a fatura" /> : null}
            {fatura.situacao === 'Fechada' ? <Linha rotulo="Pagamento" valor="Liberado após o processamento" /> : null}
          </dl>
          {pagavel && aberta ? (
            <PagarFatura
              fatura={fatura}
              adiantamento={adiantavel}
              aoFechar={fechar}
              aoPagar={(atual) => {
                definirAviso(null);
                definirPaga(true);
                definir(atual);
              }}
              aoMudar={(erro) => {
                definirAviso(erro);
                fechar();
                void atualizar();
              }}
            />
          ) : null}
          {liberada && !aberta ? (
            <Botao ref={gatilho} onClick={abrir}>
              Pagar fatura
            </Botao>
          ) : null}
          {adiantavel && !aberta ? (
            <div className={estilos.adiantar}>
              <Botao ref={gatilho} variante="secundario" disabled={!fatura.adiantamento.disponivel} onClick={abrir} aria-describedby="motivo-adiantamento">
                Adiantar pagamento
              </Botao>
              <p id="motivo-adiantamento" className={estilos.apoio}>
                {fatura.adiantamento.disponivel
                  ? `Pague agora o total até aqui, sem juros, e libere ${formatarCentavos(saldoEmCentavos(fatura.total))} de limite.`
                  : motivoSemAdiantamento(fatura.adiantamento.motivo)}
              </p>
            </div>
          ) : null}
        </Cartao>

        <Cartao rotulo="Lançamentos" className={estilos.lancamentos}>
          <h2>Lançamentos</h2>
          {fatura.lancamentos.length === 0 ? (
            <p className={estilos.apoio}>Nenhum lançamento ainda.</p>
          ) : (
            <ul>
              {fatura.lancamentos.map((l, i) => {
                const valor = saldoEmCentavos(l.valor);
                const tipo = TIPOS_LANCAMENTO[l.tipo];
                return (
                  <li key={i}>
                    <span className={estilos.textoLancamento}>
                      <span className={estilos.forte}>{l.estabelecimento}</span>
                      <span className={estilos.legenda}>
                        {tipo ? `${tipo} · ` : ''}
                        {l.descricao} · {formatarDiaCurto(l.dataCompra)}
                      </span>
                      {l.parcela ? <span className={estilos.legenda}>{textoParcela(l)}</span> : null}
                      {l.tipo === 'JurosSaldoAnterior' && l.taxaPercentual !== null ? (
                        <span className={estilos.legenda}>Taxa de {String(l.taxaPercentual).replace('.', ',')}% ao mês</span>
                      ) : null}
                      {l.estorno ? (
                        <span className={estilos.estornoLancamento}>
                          Estorno: <SeloSituacao situacao={l.estorno.estado} />
                        </span>
                      ) : null}
                    </span>
                    <span className={[estilos.valor, valor < 0 ? estilos.credito : ''].join(' ')}>{formatarCentavos(valor)}</span>
                  </li>
                );
              })}
            </ul>
          )}
        </Cartao>
      </div>
    </>
  );
}

/** Legenda dos lançamentos que não são compra (specs/027-pagamento-parcial-estorno, contracts/bank-api.md). */
const TIPOS_LANCAMENTO: Record<string, string> = {
  SaldoAnterior: 'Saldo anterior',
  JurosSaldoAnterior: 'Juros do saldo anterior',
  Estorno: 'Estorno',
  CreditoEstorno: 'Crédito de estorno',
  CreditoTransferido: 'Crédito levado à fatura seguinte',
};

/** Motivo do botão desabilitado (FR-016a). */
function motivoSemAdiantamento(motivo: string | null): string {
  return motivo === 'fatura-vencida-pendente' ? 'Pague a fatura vencida antes de adiantar esta.' : 'Esta fatura não pode ser adiantada agora.';
}

/** "Parcela 1 de 3 · faltam R$ 200,00 (2 parcelas)", "última parcela" e as já adiantadas (FR-013). */
export function textoParcela({ parcela, restante }: LancamentoFatura): string {
  if (!parcela) return '';
  const numero = Number(parcela.numero);
  const quantidade = Number(parcela.quantidade);
  const partes = [`Parcela ${numero} de ${quantidade}`];
  const faltam = restante ? Number(restante.parcelas) : 0;
  const adiantadas = restante ? Number(restante.parcelasAdiantadas) : 0;
  if (restante && faltam > 0) {
    partes.push(`faltam ${formatarCentavos(saldoEmCentavos(restante.valor))} (${faltam === 1 ? '1 parcela' : `${faltam} parcelas`})`);
  } else if (numero === quantidade) {
    partes.push('última parcela');
  }

  if (adiantadas > 0) partes.push(adiantadas === 1 ? '1 parcela já adiantada' : `${adiantadas} parcelas já adiantadas`);
  return partes.join(' · ');
}

function Linha({ rotulo, valor }: { rotulo: string; valor: string }) {
  return (
    <div className={estilos.linha}>
      <dt>{rotulo}</dt>
      <dd>{valor}</dd>
    </div>
  );
}
