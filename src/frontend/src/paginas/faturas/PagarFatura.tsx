import { useEffect, useState } from 'react';
import { api, type FaturaDetalhada, type SimulacaoPagamento } from '../../api/cliente';
import { traduzirErro, type MensagemErro } from '../../api/erros';
import { Botao } from '../../design/componentes/Botao';
import { CampoValor } from '../../design/componentes/CampoValor';
import { AcoesConfirmacao, Confirmacao, LinhaConfirmacao, LinhasConfirmacao } from '../../design/componentes/Confirmacao';
import { AvisoErro, Carregando } from '../../design/componentes/Feedback';
import { formatarCompetencia, nomeMes } from '../../formatacao/dia';
import { centavosParaNumero, formatarCentavos, interpretarValor, saldoEmCentavos } from '../../formatacao/valor';
import { useOperacao } from '../../operacoes/useOperacao';
import { useConsulta } from '../useConsulta';
import estilos from './Faturas.module.css';

/** A situação mudou: a fatura é recarregada em vez de oferecer o pagamento de novo. */
const MUDOU = new Set(['fatura-nao-disponivel', 'fatura-nao-encontrada', 'idempotencia-divergente', 'fatura-vencida-pendente']);

/** Espera depois da última tecla antes de simular (specs/027-pagamento-parcial-estorno, US4). */
const ESPERA_SIMULACAO_MS = 300;

/** Valor em centavos no formato do campo ("1000,00"). */
function textoDoCampo(centavos: number): string {
  return (centavos / 100).toFixed(2).replace('.', ',');
}

/**
 * Confirmação e pagamento da fatura com o saldo (specs/015-frontend-cartao-credito, US5; FR-020). Na fatura disponível ou
 * vencida, o valor vem preenchido com o total e pode ir até o mínimo: restante, juros e competência de destino vêm da
 * simulação da API, sem cálculo local (specs/027-pagamento-parcial-estorno, US1 e US4; FR-001 a FR-003). No adiantamento
 * (fatura aberta), paga o total até aqui, sem juros, e avisa que as compras seguintes vão para outra fatura da mesma
 * competência (specs/026-parcelamento-compras, FR-016, FR-018).
 */
export function PagarFatura({
  fatura,
  adiantamento = false,
  aoFechar,
  aoPagar,
  aoMudar,
}: {
  fatura: FaturaDetalhada;
  adiantamento?: boolean;
  aoFechar: () => void;
  aoPagar: (fatura: FaturaDetalhada) => void;
  aoMudar: (erro: MensagemErro) => void;
}) {
  const carteira = useConsulta('carteira', api.obterMinhaCarteira);
  const sequencia = Number(fatura.sequencia);
  const total = saldoEmCentavos(fatura.valorAPagar ?? fatura.total);
  const minimo = fatura.pagamentoMinimo === null || adiantamento ? null : saldoEmCentavos(fatura.pagamentoMinimo);
  const [texto, definirTexto] = useState(() => textoDoCampo(total));
  const interpretado = minimo === null ? ({ ok: true, centavos: total } as const) : interpretarValor(texto);
  const valor = interpretado.ok ? interpretado.centavos : null;
  const parcial = valor !== null && valor < total;
  const base = sequencia > 1 ? `fatura:${fatura.competencia}:${sequencia}` : `fatura:${fatura.competencia}`;
  // A chave acompanha o valor: outro valor é outra operação, e não um reenvio com dados divergentes.
  const { enviando, erro, definirErro, executar } = useOperacao(parcial ? `${base}:${valor}` : base);
  const simulacao = useSimulacao(fatura.competencia, sequencia, parcial ? valor : null);
  const juros = saldoEmCentavos(fatura.juros);
  const saldo = carteira.estado === 'pronto' ? saldoEmCentavos(carteira.dados.saldo) : null;
  const insuficiente = (saldo !== null && valor !== null && saldo < valor) || erro?.codigo === 'saldo-insuficiente';
  const errosCampo = !interpretado.ok
    ? [interpretado.erro]
    : (erro?.campos?.valor ?? (simulacao.estado === 'erro' ? simulacao.erro.campos?.valor : undefined));
  const podePagar = valor !== null && !errosCampo && simulacao.estado !== 'carregando';

  async function pagar() {
    if (valor === null) return;
    const resultado = await executar((chave) =>
      api.pagarFatura(fatura.competencia, chave, sequencia, parcial ? centavosParaNumero(valor) : undefined),
    );
    if (!resultado) return;
    if (resultado.ok) {
      aoPagar(resultado.dados);
    } else if (MUDOU.has(resultado.erro.codigo)) {
      aoMudar(resultado.erro);
    } else if (resultado.erro.codigo === 'saldo-insuficiente') {
      void carteira.atualizar();
    }
  }

  const avisoDeSaldo: MensagemErro | null =
    insuficiente && saldo !== null && valor !== null
      ? {
          ...traduzirErro(422, { type: 'urn:bank:problema:saldo-insuficiente' }, 'fatura'),
          detalhe: `Você tem ${formatarCentavos(saldo)} e ${parcial ? 'o pagamento' : 'a fatura'} é de ${formatarCentavos(valor)}.`,
        }
      : null;
  const erroGeral = erro && !MUDOU.has(erro.codigo) && !avisoDeSaldo && !erro.campos?.valor ? erro : null;

  return (
    <Confirmacao titulo={adiantamento ? 'Confira antes de adiantar' : 'Confira antes de pagar'} aoFechar={() => (enviando ? undefined : aoFechar())}>
      {adiantamento ? (
        <p>
          Você paga agora o total lançado até aqui, sem juros. Compras feitas depois do pagamento vão para outra fatura de{' '}
          {nomeMes(fatura.competencia)}, com o mesmo vencimento.
        </p>
      ) : null}
      {minimo !== null ? (
        <CampoValor
          rotulo="Quanto você quer pagar"
          valor={texto}
          aoAlterar={(novo) => {
            definirTexto(novo);
            definirErro(null);
          }}
          erros={errosCampo}
          dica={`Mínimo ${formatarCentavos(minimo)} · total ${formatarCentavos(total)}`}
        />
      ) : null}
      {parcial ? <ResultadoSimulacao simulacao={simulacao} /> : null}
      {carteira.estado === 'carregando' ? <Carregando texto="Consultando o saldo…" /> : null}
      {carteira.estado === 'erro' ? <AvisoErro erro={carteira.erro} aoTentarDeNovo={carteira.recarregar} /> : null}
      {saldo !== null && valor !== null ? (
        <LinhasConfirmacao>
          {juros > 0 ? (
            <>
              <LinhaConfirmacao rotulo="Total das compras" valor={formatarCentavos(saldoEmCentavos(fatura.total))} />
              <LinhaConfirmacao rotulo="Juros" valor={formatarCentavos(juros)} />
            </>
          ) : null}
          <LinhaConfirmacao rotulo={parcial ? 'Você paga agora' : 'Valor a pagar'} valor={formatarCentavos(valor)} destaque={juros > 0 || parcial} />
          <LinhaConfirmacao rotulo="Seu saldo" valor={formatarCentavos(saldo)} />
          {insuficiente ? null : <LinhaConfirmacao rotulo="Saldo depois" valor={formatarCentavos(saldo - valor)} />}
        </LinhasConfirmacao>
      ) : null}
      {avisoDeSaldo ? <AvisoErro erro={avisoDeSaldo} aoAgir={aoFechar} /> : null}
      {erroGeral ? <AvisoErro erro={erroGeral} aoTentarDeNovo={() => void pagar()} aoAgir={aoFechar} /> : null}
      <AcoesConfirmacao>
        <Botao carregando={enviando} disabled={enviando || saldo === null || insuficiente || !podePagar} onClick={() => void pagar()}>
          {adiantamento ? 'Adiantar' : 'Pagar'} {valor === null ? '' : formatarCentavos(valor)}
        </Botao>
        <Botao variante="secundario" disabled={enviando} onClick={aoFechar}>
          Voltar
        </Botao>
      </AcoesConfirmacao>
    </Confirmacao>
  );
}

type EstadoSimulacao =
  | { estado: 'inativa' }
  | { estado: 'carregando' }
  | { estado: 'pronta'; dados: SimulacaoPagamento }
  | { estado: 'erro'; erro: MensagemErro };

/** Simula o pagamento parcial de `valor` (centavos) depois de uma pausa na digitação; a resposta antiga é descartada. */
function useSimulacao(competencia: string, sequencia: number, valor: number | null): EstadoSimulacao {
  const [resultado, definirResultado] = useState<{ valor: number; estado: EstadoSimulacao } | null>(null);

  useEffect(() => {
    if (valor === null) return undefined;
    const controle = new AbortController();
    const espera = setTimeout(() => {
      void api.simularPagamentoFatura(competencia, centavosParaNumero(valor), sequencia, controle.signal).then((resposta) => {
        if (controle.signal.aborted) return;
        definirResultado({ valor, estado: resposta.ok ? { estado: 'pronta', dados: resposta.dados } : { estado: 'erro', erro: resposta.erro } });
      });
    }, ESPERA_SIMULACAO_MS);
    return () => {
      clearTimeout(espera);
      controle.abort();
    };
  }, [competencia, sequencia, valor]);

  if (valor === null) return { estado: 'inativa' };
  return resultado?.valor === valor ? resultado.estado : { estado: 'carregando' };
}

function ResultadoSimulacao({ simulacao }: { simulacao: EstadoSimulacao }) {
  if (simulacao.estado === 'carregando') return <Carregando texto="Calculando o restante…" />;
  if (simulacao.estado === 'erro') {
    return simulacao.erro.campos?.valor ? null : <AvisoErro erro={simulacao.erro} />;
  }
  if (simulacao.estado !== 'pronta') return null;

  const { restante, juros, taxaJurosPercentual, competenciaDestino } = simulacao.dados;
  return (
    <div className={estilos.simulacao} role="status" aria-live="polite">
      <LinhasConfirmacao>
        <LinhaConfirmacao rotulo="Restante" valor={formatarCentavos(saldoEmCentavos(restante))} />
        <LinhaConfirmacao rotulo={`Juros do mês (${String(taxaJurosPercentual).replace('.', ',')}%)`} valor={formatarCentavos(saldoEmCentavos(juros))} />
      </LinhasConfirmacao>
      {competenciaDestino ? (
        <p className={estilos.apoio}>
          O restante e os juros vão para a fatura de {formatarCompetencia(competenciaDestino)}, e só o valor pago agora volta ao limite.
        </p>
      ) : null}
    </div>
  );
}
