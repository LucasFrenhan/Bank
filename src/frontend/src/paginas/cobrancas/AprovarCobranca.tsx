import { useRef, useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import { api } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import { Botao } from '../../design/componentes/Botao';
import { Aviso, AvisoErro, Carregando, Cartao } from '../../design/componentes/Feedback';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { formatarDataHora } from '../../formatacao/data';
import { formatarDia } from '../../formatacao/dia';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useOperacao } from '../../operacoes/useOperacao';
import { useTitulo } from '../comum';
import { useConsulta } from '../useConsulta';
import { CampoParcelas } from './CampoParcelas';
import type { CobrancaPronta } from './Cobranca';
import estilos from './Cobrancas.module.css';
import type { Parcelamento } from './ComprovanteCartao';
import { comLimiteDisponivel } from './PagarCobranca';
import { ResumoCobranca } from './ResumoCobranca';

/**
 * Cobrança direcionada à pessoa, pendente: confere e aprova com o próprio cartão, sem digitar os dados dele
 * (specs/030-cobrancas-recebidas, US1; R12). Quem decide sobre validade, limite e bloqueio é a API.
 */
export function AprovarCobranca({
  consulta,
  aoPagar,
  aoResponder,
}: {
  consulta: CobrancaPronta;
  aoPagar: (parcelamento: Parcelamento) => void;
  /** A pessoa agiu e a situação da cobrança vai mudar na tela. */
  aoResponder: () => void;
}) {
  useTitulo('Cobrança');
  const cobranca = consulta.dados;
  const valor = formatarCentavos(saldoEmCentavos(cobranca.valor));
  const cartao = useConsulta('cartao', api.obterMeuCartao);
  const opcoes = useConsulta(`opcoes:${cobranca.codigo}`, () => api.consultarOpcoesParcelamento(Number(cobranca.valor)));
  const [parcelas, definirParcelas] = useState(1);
  const { enviando, erro, definirErro, executar } = useOperacao(`aprovacao:${cobranca.codigo}`);
  const formulario = useRef<HTMLFormElement>(null);

  async function aprovar(evento: FormEvent) {
    evento.preventDefault();
    const resultado = await executar((chave) => api.aprovarCobranca(cobranca.cobrancaId, parcelas, chave));
    if (!resultado) return;

    if (resultado.ok) {
      const { status, pagaEm, bandeira, ultimosDigitosCartao, codigoAutorizacao } = resultado.dados;
      aoPagar({ parcelas: Number(resultado.dados.parcelas), total: Number(resultado.dados.total) });
      consulta.definir({ ...cobranca, status, pagaEm, pagamento: { bandeira, ultimosDigitosCartao, codigoAutorizacao } });
      return;
    }

    await tratarRecusa(resultado.erro);
  }

  async function tratarRecusa(recusa: MensagemErro) {
    if (recusa.codigo === 'cobranca-nao-pendente' || recusa.codigo === 'cobranca-nao-encontrada') {
      aoResponder();
      consulta.recarregar(); // mostra a situação atual: comprovante, encerrada ou não encontrada.
    } else if (recusa.codigo === 'idempotencia-divergente') {
      await consulta.atualizar(); // se já aprovada por esta pessoa, vira o comprovante.
    } else if (recusa.codigo === 'limite-cartao-insuficiente') {
      definirErro(await comLimiteDisponivel(recusa));
    }
  }

  const semCartao = cartao.estado === 'erro' && cartao.erro.codigo === 'cartao-nao-encontrado';
  const emRegistro = cartao.estado === 'pronto' && cartao.dados.estado === 'pendente-registro';

  return (
    <div className={estilos.pagina}>
      <div className={estilos.tituloComSelo}>
        <h1>Cobrança</h1>
        <SeloSituacao situacao={cobranca.status} />
      </div>
      <p className={estilos.apoio}>{cobranca.lojista.nome} cobra de você</p>
      <ResumoCobranca cobranca={cobranca}>
        <div>
          <dt>Enviada em</dt>
          <dd>{formatarDataHora(cobranca.criadoEm)}</dd>
        </div>
        {cobranca.validaAte ? (
          <div>
            <dt>Vale até</dt>
            <dd>{formatarDia(cobranca.validaAte)}</dd>
          </div>
        ) : null}
      </ResumoCobranca>

      {cartao.estado === 'carregando' ? <Carregando texto="Carregando o cartão…" /> : null}
      {cartao.estado === 'erro' && !semCartao ? <AvisoErro erro={cartao.erro} aoTentarDeNovo={cartao.recarregar} /> : null}
      {semCartao ? <AvisoCartao titulo="Você precisa de um cartão ativo para aprovar" /> : null}
      {emRegistro ? <AvisoCartao titulo="O seu cartão ainda está sendo registrado" /> : null}
      {cartao.estado === 'pronto' && !emRegistro ? (
        <form ref={formulario} onSubmit={(e) => void aprovar(e)} noValidate>
          <Cartao className={estilos.quadro} rotulo="Dados do cartão">
            <h2>Cartão One Bank</h2>
            <p>
              {cartao.dados.bandeira.nome} final {cartao.dados.ultimosDigitos}
            </p>
            <CampoParcelas
              valor={cobranca.valor}
              opcoes={opcoes.estado === 'pronto' ? opcoes.dados.opcoes : []}
              parcelas={parcelas}
              aoEscolher={definirParcelas}
              erros={erro?.campos?.parcelas}
            />
            {erro ? (
              <AvisoErro
                erro={erro}
                aoTentarDeNovo={() => formulario.current?.requestSubmit()}
                aoAgir={() => {
                  definirErro(null);
                  consulta.recarregar();
                }}
              />
            ) : null}
            <Botao type="submit" largo carregando={enviando}>
              Aprovar {valor}
            </Botao>
          </Cartao>
        </form>
      ) : null}
    </div>
  );
}

function AvisoCartao({ titulo }: { titulo: string }) {
  return (
    <Aviso variante="info" titulo={titulo}>
      <p>
        <Link to="/cartao">Ir para o cartão</Link>
      </p>
    </Aviso>
  );
}
