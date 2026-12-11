import { useRef } from 'react';
import { api, type EstornoCobranca } from '../../api/cliente';
import { Botao } from '../../design/componentes/Botao';
import { AcoesConfirmacao, Confirmacao } from '../../design/componentes/Confirmacao';
import { AvisoErro, Cartao } from '../../design/componentes/Feedback';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { useConfirmacao } from '../../design/componentes/useConfirmacao';
import { formatarDataHora } from '../../formatacao/data';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useOperacao } from '../../operacoes/useOperacao';
import type { CobrancaPronta } from './Cobranca';
import estilos from './Cobrancas.module.css';
import { Linha } from './ComprovanteCartao';

/** O estado mudou enquanto a tela estava aberta: a cobrança é recarregada. */
const MUDOU = new Set(['estorno-ja-existente', 'prazo-estorno-encerrado', 'cobranca-nao-estornavel']);

const MOTIVOS_INDISPONIVEL: Record<string, string> = {
  'prazo-estorno-encerrado': 'O estorno pode ser pedido até 30 dias depois da compra.',
  'estorno-ja-existente': 'Já existe um estorno em andamento ou aprovado.',
};

const EXPLICACOES: Record<string, string> = {
  AguardandoBandeira: 'A bandeira tem até 48 horas para decidir.',
  Aprovado: 'O valor voltou para o cliente.',
  Expirado: 'A bandeira não respondeu em 48 horas; o que foi debitado voltou para a sua carteira. Você pode pedir de novo.',
};

/**
 * Pedido e acompanhamento do estorno pelo cobrador (specs/027-pagamento-parcial-estorno, US2 e US4; FR-022): antes de
 * confirmar, mostra quanto será debitado agora (ou que o recebível fica suspenso); depois, o estado do estorno.
 */
export function SecaoEstorno({ consulta }: { consulta: CobrancaPronta }) {
  const cobranca = consulta.dados;
  const disponibilidade = cobranca.estornoDisponivel;
  const { aberta, abrir, fechar, gatilho } = useConfirmacao();
  const { enviando, erro, executar } = useOperacao(`estorno:${cobranca.cobrancaId}`);
  const titulo = useRef<HTMLHeadingElement>(null);
  const valorADebitar = disponibilidade?.valorADebitar === null || disponibilidade?.valorADebitar === undefined
    ? 0
    : saldoEmCentavos(disponibilidade.valorADebitar);

  async function pedir() {
    const resultado = await executar((chave) => api.pedirEstorno(cobranca.cobrancaId, chave));
    if (!resultado) return;
    if (resultado.ok) {
      consulta.definir(resultado.dados);
      fechar();
      titulo.current?.focus();
    } else if (MUDOU.has(resultado.erro.codigo)) {
      fechar();
      void consulta.atualizar();
    }
  }

  return (
    <Cartao className={estilos.quadro} rotulo="Estorno">
      <h2 ref={titulo} tabIndex={-1}>
        Estorno
      </h2>
      {cobranca.estorno ? <EstadoEstorno estorno={cobranca.estorno} /> : null}
      {erro && erro.codigo !== 'saldo-insuficiente' ? <AvisoErro erro={erro} /> : null}
      {aberta && disponibilidade?.disponivel ? (
        <Confirmacao titulo="Pedir o estorno desta venda?" aoFechar={() => (enviando ? undefined : fechar())}>
          <p className={estilos.apoio}>
            {valorADebitar > 0
              ? `${formatarCentavos(valorADebitar)} já recebidos serão debitados da sua carteira agora. Se a bandeira recusar ou não responder em 48 horas, o valor volta.`
              : 'Você ainda não recebeu esta venda: o recebível fica suspenso até a decisão da bandeira e nada é debitado agora.'}
          </p>
          {erro?.codigo === 'saldo-insuficiente' ? <AvisoErro erro={erro} aoAgir={fechar} /> : null}
          <AcoesConfirmacao>
            <Botao carregando={enviando} disabled={enviando || erro?.codigo === 'saldo-insuficiente'} onClick={() => void pedir()}>
              Pedir estorno
            </Botao>
            <Botao variante="secundario" disabled={enviando} onClick={fechar}>
              Voltar
            </Botao>
          </AcoesConfirmacao>
        </Confirmacao>
      ) : null}
      {!aberta && disponibilidade ? (
        <div className={estilos.acoes}>
          <Botao ref={gatilho} variante="secundario" disabled={!disponibilidade.disponivel} onClick={abrir} aria-describedby="motivo-estorno">
            Pedir estorno
          </Botao>
          <p id="motivo-estorno" className={estilos.apoio}>
            {disponibilidade.disponivel
              ? valorADebitar > 0
                ? `Serão debitados ${formatarCentavos(valorADebitar)} da sua carteira.`
                : 'Nada é debitado agora: o recebível fica suspenso até a decisão.'
              : (MOTIVOS_INDISPONIVEL[disponibilidade.motivo ?? ''] ?? 'O estorno não pode ser pedido agora.')}
          </p>
        </div>
      ) : null}
    </Cartao>
  );
}

function EstadoEstorno({ estorno }: { estorno: EstornoCobranca }) {
  const explicacao = estorno.estado === 'Recusado' ? (estorno.motivo ?? 'Recusado pela bandeira') : EXPLICACOES[estorno.estado];
  return (
    <>
      <div className={estilos.cabecalhoDetalhe}>
        <SeloSituacao situacao={estorno.estado} />
        {estorno.origem === 'Bandeira' ? <span className={estilos.apoio}>Aberto pelo cliente na bandeira</span> : null}
      </div>
      {explicacao ? <p className={estilos.apoio}>{estorno.estado === 'Recusado' ? `Motivo: ${explicacao}` : explicacao}</p> : null}
      <dl className={[estilos.linhas, estilos.semMargem].join(' ')}>
        <Linha rotulo="Pedido em" valor={formatarDataHora(estorno.solicitadoEm)} />
        {estorno.decididoEm ? <Linha rotulo="Decidido em" valor={formatarDataHora(estorno.decididoEm)} /> : null}
        {estorno.valorDebitado !== null && saldoEmCentavos(estorno.valorDebitado) > 0 ? (
          <Linha rotulo="Debitado da carteira" valor={formatarCentavos(saldoEmCentavos(estorno.valorDebitado))} />
        ) : null}
      </dl>
    </>
  );
}
