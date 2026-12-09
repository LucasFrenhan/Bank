import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { api, type CartaoDigitado, type OpcaoParcelamento } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import {
  CARTAO_VAZIO,
  mascararCvv,
  mascararNumero,
  mascararValidade,
  paraEnvio,
  separarErrosDaApi,
  validarCartao,
  type CampoCartao,
  type ErrosCartao,
} from '../../cartao/validacao';
import { Botao } from '../../design/componentes/Botao';
import { CampoSelecao, CampoTexto } from '../../design/componentes/Campos';
import { AvisoErro, Carregando, Cartao } from '../../design/componentes/Feedback';
import { formatarCentavos, saldoEmCentavos } from '../../formatacao/valor';
import { useOperacao } from '../../operacoes/useOperacao';
import { focarPrimeiroErro } from '../avisosTransferencia';
import { useTitulo } from '../comum';
import { useConsulta } from '../useConsulta';
import type { CobrancaPronta } from './Cobranca';
import estilos from './Cobrancas.module.css';
import type { Parcelamento } from './ComprovanteCartao';
import { ResumoCobranca } from './ResumoCobranca';

/** Pagamento da cobrança com o cartão (specs/015-frontend-cartao-credito, US3; FR-013 a FR-017). */
export function PagarCobranca({ consulta, aoPagar }: { consulta: CobrancaPronta; aoPagar?: (parcelamento: Parcelamento) => void }) {
  useTitulo('Pagar cobrança');
  const cartao = useConsulta('cartao', api.obterMeuCartao);
  const semCartao = cartao.estado === 'erro' && cartao.erro.codigo === 'cartao-nao-encontrado' ? cartao.erro : null;

  return (
    <div className={estilos.pagina}>
      <h1>Pagar cobrança</h1>
      <ResumoCobranca cobranca={consulta.dados} />
      {cartao.estado === 'carregando' ? <Carregando texto="Carregando…" /> : null}
      {semCartao ? <AvisoErro erro={semCartao} /> : null}
      {cartao.estado !== 'carregando' && !semCartao ? (
        <Formulario consulta={consulta} aoFicarSemCartao={cartao.recarregar} aoPagar={aoPagar} />
      ) : null}
    </div>
  );
}

// Recusas da bandeira: o CVV é digitado de novo (specs/025-bandeira-externa acrescenta os três últimos). O 503 não entra: a
// nova tentativa reenvia os mesmos dados com a mesma chave.
const RECUSAS = new Set([
  'cartao-nao-autorizado',
  'cartao-bloqueado-fatura-vencida',
  'limite-cartao-insuficiente',
  'cartao-pendente-registro',
  'cartao-bloqueado',
  'recusada-pela-bandeira',
]);

const MASCARAS: Partial<Record<CampoCartao, (texto: string) => string>> = {
  numero: mascararNumero,
  validade: mascararValidade,
  cvv: mascararCvv,
};

const formatar = (valor: number | string) => formatarCentavos(saldoEmCentavos(valor));

/**
 * "3x de R$ 100,00 sem juros" ou "14x de R$ 74,28 (1ª R$ 74,36), juros de 4% (total R$ 1.040,00)"; a marca de acima do
 * limite é informativa: a opção continua selecionável (specs/026-parcelamento-compras, FR-007a; research R12).
 */
export function rotuloOpcao(opcao: OpcaoParcelamento): string {
  const parcelas = Number(opcao.parcelas);
  const acima = opcao.acimaDoLimiteDisponivel ? ' · acima do limite disponível' : '';
  if (parcelas === 1) return `À vista, ${formatar(opcao.total)}${acima}`;

  const demais = formatar(opcao.valorDemaisParcelas);
  const primeira = formatar(opcao.valorPrimeiraParcela);
  const valores = primeira === demais ? `${parcelas}x de ${demais}` : `${parcelas}x de ${demais} (1ª ${primeira})`;
  const juros = Number(opcao.jurosPercentual) > 0 ? `, juros de ${Number(opcao.jurosPercentual)}% (total ${formatar(opcao.total)})` : ' sem juros';
  return `${valores}${juros}${acima}`;
}

/** Os dados digitados vivem só neste componente (FR-008). */
function Formulario({
  consulta,
  aoFicarSemCartao,
  aoPagar,
}: {
  consulta: CobrancaPronta;
  aoFicarSemCartao: () => void;
  aoPagar: ((parcelamento: Parcelamento) => void) | undefined;
}) {
  const cobranca = consulta.dados;
  const [cartao, definirCartao] = useState<CartaoDigitado>(CARTAO_VAZIO);
  const [erros, definirErros] = useState<ErrosCartao>({});
  // Opções de parcelamento do valor da cobrança (specs/026-parcelamento-compras, US5); sem elas, só à vista.
  const opcoes = useConsulta(`opcoes:${cobranca.codigo}`, () => api.consultarOpcoesParcelamento(Number(cobranca.valor)));
  const lista = opcoes.estado === 'pronto' ? opcoes.dados.opcoes : [];
  const [parcelas, definirParcelas] = useState(1);
  const [errosParcelas, definirErrosParcelas] = useState<string[] | undefined>(undefined);
  const [buscando, definirBuscando] = useState(false);
  const { enviando, erro, definirErro, executar } = useOperacao(`cobranca:${cobranca.codigo}`);
  const formulario = useRef<HTMLFormElement>(null);
  const cvv = useRef<HTMLInputElement>(null);
  const valor = formatarCentavos(saldoEmCentavos(cobranca.valor));

  // A página não pode voltar do cache do navegador com o cartão preenchido.
  useEffect(() => {
    const limpar = () => {
      definirCartao(CARTAO_VAZIO);
      definirErros({});
    };
    window.addEventListener('pagehide', limpar);
    return () => window.removeEventListener('pagehide', limpar);
  }, []);

  const alterar = useCallback((campo: CampoCartao, texto: string) => {
    definirCartao((atual) => ({ ...atual, [campo]: MASCARAS[campo]?.(texto) ?? texto }));
    definirErros((atuais) => ({ ...atuais, [campo]: undefined }));
  }, []);

  /** Preenche nome, número e validade; o CVV é sempre digitado (FR-014). */
  async function usarMeuCartao() {
    definirBuscando(true);
    definirErro(null);
    // Limpo no clique, e não na resposta, para não apagar um CVV digitado enquanto os dados chegam.
    alterar('cvv', '');
    const resultado = await api.obterDadosCartao();
    definirBuscando(false);

    if (resultado.ok) {
      const { nomeImpresso, numero, validade } = resultado.dados;
      definirCartao((atual) => ({ ...atual, nome: nomeImpresso, numero: mascararNumero(numero), validade }));
      definirErros({});
      cvv.current?.focus();
    } else if (resultado.erro.codigo === 'cartao-nao-encontrado') {
      aoFicarSemCartao();
    } else if (!resultado.erro.encerrarSessao) {
      definirErro({ ...resultado.erro, acao: undefined });
    }
  }

  async function pagar(evento: FormEvent) {
    evento.preventDefault();
    const locais = validarCartao(cartao);
    definirErros(locais);
    if (Object.keys(locais).length > 0) {
      focarPrimeiroErro(formulario.current);
      return;
    }

    const resultado = await executar((chave) => api.pagarCobranca(cobranca.cobrancaId, paraEnvio(cartao), chave, parcelas));
    if (!resultado) return;

    if (resultado.ok) {
      const { status, pagaEm, bandeira, ultimosDigitosCartao, codigoAutorizacao } = resultado.dados;
      aoPagar?.({ parcelas: Number(resultado.dados.parcelas), total: Number(resultado.dados.total) });
      consulta.definir({ ...cobranca, status, pagaEm, pagamento: { bandeira, ultimosDigitosCartao, codigoAutorizacao } });
      return;
    }

    await tratarRecusa(resultado.erro);
  }

  async function tratarRecusa(recusa: MensagemErro) {
    if (recusa.campos) {
      const { parcelas: daParcela, ...doCartao } = recusa.campos;
      const { erros: daApi, restantes } = separarErrosDaApi(doCartao);
      definirErros(daApi);
      definirErrosParcelas(daParcela);
      const comCampo = Object.keys(daApi).length > 0 || !!daParcela;
      definirErro(restantes.length > 0 ? { ...recusa, detalhe: restantes.join(' ') } : comCampo ? null : recusa);
      focarPrimeiroErro(formulario.current);
      return;
    }

    if (recusa.codigo === 'cobranca-nao-pendente' || recusa.codigo === 'cobranca-nao-encontrada') {
      consulta.recarregar(); // mostra a situação atual: comprovante, indisponível ou não encontrada.
      return;
    }

    if (recusa.codigo === 'idempotencia-divergente') {
      await consulta.atualizar(); // se já paga por esta pessoa, vira o comprovante.
      alterar('cvv', '');
      return;
    }

    if (RECUSAS.has(recusa.codigo)) {
      alterar('cvv', '');
      cvv.current?.focus();
    } else {
      focarPrimeiroErro(formulario.current);
    }

    if (recusa.codigo === 'limite-cartao-insuficiente') {
      const atual = await api.obterMeuCartao();
      if (atual.ok) {
        const disponivel = formatarCentavos(saldoEmCentavos(atual.dados.limiteDisponivel));
        definirErro({ ...recusa, detalhe: `Você tem ${disponivel} de limite disponível.` });
      }
    }
  }

  return (
    <form ref={formulario} onSubmit={(e) => void pagar(e)} noValidate>
      <Cartao className={estilos.quadro} rotulo="Dados do cartão">
        <div className={estilos.cabecalho}>
          <h2>Cartão One Bank</h2>
          <Botao variante="secundario" carregando={buscando} disabled={enviando || buscando} onClick={() => void usarMeuCartao()}>
            Usar meu cartão
          </Botao>
        </div>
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
        <CampoTexto
          rotulo="Nome impresso no cartão"
          value={cartao.nome}
          onChange={(e) => alterar('nome', e.target.value)}
          erros={erros.nome}
          autoComplete="cc-name"
          autoCapitalize="characters"
          spellCheck={false}
          maxLength={150}
        />
        <CampoTexto
          rotulo="Número do cartão"
          value={cartao.numero}
          onChange={(e) => alterar('numero', e.target.value)}
          erros={erros.numero}
          autoComplete="cc-number"
          inputMode="numeric"
        />
        <div className={estilos.doisCampos}>
          <CampoTexto
            rotulo="Validade"
            value={cartao.validade}
            onChange={(e) => alterar('validade', e.target.value)}
            erros={erros.validade}
            autoComplete="cc-exp"
            inputMode="numeric"
            placeholder="MM/AA"
          />
          <CampoTexto
            ref={cvv}
            rotulo="CVV"
            value={cartao.cvv}
            onChange={(e) => alterar('cvv', e.target.value)}
            erros={erros.cvv}
            autoComplete="cc-csc"
            inputMode="numeric"
            placeholder="3 dígitos"
          />
        </div>
        <CampoSelecao
          rotulo="Parcelas"
          value={parcelas}
          onChange={(e) => {
            definirParcelas(Number(e.target.value));
            definirErrosParcelas(undefined);
          }}
          erros={errosParcelas}
          disabled={lista.length <= 1}
          dica={lista.length === 1 && Number(cobranca.valor) < 60 ? 'Parcelas de pelo menos R$ 30,00: este valor é só à vista.' : undefined}
        >
          {lista.length === 0 ? <option value={1}>À vista, {valor}</option> : null}
          {lista.map((o) => (
            <option key={o.parcelas} value={Number(o.parcelas)}>
              {rotuloOpcao(o)}
            </option>
          ))}
        </CampoSelecao>
        <Botao type="submit" largo carregando={enviando}>
          Pagar {valor}
        </Botao>
        <p className={estilos.nota}>
          Os dados do cartão não ficam guardados. Se a conexão cair, pode tentar de novo: a cobrança não é paga duas vezes.
        </p>
      </Cartao>
    </form>
  );
}
