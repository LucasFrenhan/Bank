import { useEffect, useRef, useState, type FormEvent } from 'react';
import { api, type CartaoCredito, type LimitesCartao } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import { Botao } from '../../design/componentes/Botao';
import { CampoValor } from '../../design/componentes/CampoValor';
import { Aviso, AvisoErro } from '../../design/componentes/Feedback';
import { centavosParaNumero, formatarCentavos, interpretarValor, saldoEmCentavos } from '../../formatacao/valor';
import { focarPrimeiroErro } from '../avisosTransferencia';
import estilos from './Cartao.module.css';

const BANDEIRAS = [
  { codigo: '001', nome: 'Visa' },
  { codigo: '002', nome: 'Mastercard' },
];

/** Faixa em centavos, a partir da resposta da API (números ou textos decimais). */
interface Faixa {
  minimo: number;
  maximo: number;
  padrao: number;
}

function faixaDe(limites: LimitesCartao): Faixa {
  return { minimo: saldoEmCentavos(limites.minimo), maximo: saldoEmCentavos(limites.maximo), padrao: saldoEmCentavos(limites.padrao) };
}

/** Texto do campo no formato brasileiro, sem o "R$" (o campo já mostra o prefixo). */
function textoDe(centavos: number): string {
  return formatarCentavos(centavos).replace(/R\$\s?/u, '').trim();
}

/**
 * Validação local do limite (specs/025-bandeira-externa, R14): mínimo, máximo e centavos. O servidor continua sendo a
 * fonte da regra; o erro dele aparece no mesmo campo.
 */
export function validarLimite(texto: string, faixa: Faixa): { ok: true; centavos: number } | { ok: false; erro: string } {
  const lido = interpretarValor(texto);
  if (!lido.ok) return lido;
  if (lido.centavos < faixa.minimo || lido.centavos > faixa.maximo) {
    return { ok: false, erro: `Escolha um limite entre ${formatarCentavos(faixa.minimo)} e ${formatarCentavos(faixa.maximo)}` };
  }

  return lido;
}

/**
 * Solicitação do cartão: bandeira obrigatória e definitiva (specs/015-frontend-cartao-credito, FR-005) e o limite
 * escolhido dentro da faixa da API (specs/025-bandeira-externa, FR-012).
 */
export function SolicitarCartao({
  aoEmitir,
  aoJaExistir,
}: {
  aoEmitir: (cartao: CartaoCredito) => void;
  aoJaExistir: (erro: MensagemErro) => void;
}) {
  const [bandeira, definirBandeira] = useState<string | null>(null);
  const [semBandeira, definirSemBandeira] = useState(false);
  const [faixa, definirFaixa] = useState<Faixa | null>(null);
  const [limite, definirLimite] = useState('');
  const [errosLimite, definirErrosLimite] = useState<string[] | undefined>();
  const [erro, definirErro] = useState<MensagemErro | null>(null);
  const [enviando, definirEnviando] = useState(false);
  const formulario = useRef<HTMLFormElement>(null);
  const nome = BANDEIRAS.find((b) => b.codigo === bandeira)?.nome;

  useEffect(() => {
    let ativo = true;
    void api.obterLimitesCartao().then((resultado) => {
      if (!ativo || !resultado.ok) return;
      const lida = faixaDe(resultado.dados);
      definirFaixa(lida);
      definirLimite((atual) => (atual === '' ? textoDe(lida.padrao) : atual));
    });
    return () => {
      ativo = false;
    };
  }, []);

  async function solicitar(evento: FormEvent) {
    evento.preventDefault();
    if (enviando) return;
    if (!bandeira) {
      definirSemBandeira(true);
      formulario.current?.querySelector<HTMLInputElement>('input')?.focus();
      return;
    }

    let centavos: number | undefined;
    if (faixa) {
      const validado = validarLimite(limite, faixa);
      if (!validado.ok) {
        definirErrosLimite([validado.erro]);
        focarPrimeiroErro(formulario.current);
        return;
      }

      centavos = validado.centavos;
    }

    definirEnviando(true);
    definirErro(null);
    const resultado = await api.solicitarCartao(bandeira, centavos === undefined ? undefined : centavosParaNumero(centavos));
    definirEnviando(false);

    if (resultado.ok) {
      aoEmitir(resultado.dados);
    } else if (resultado.erro.codigo === 'cartao-ja-existente') {
      aoJaExistir(resultado.erro);
    } else if (resultado.erro.campos?.limite) {
      definirErrosLimite(resultado.erro.campos.limite);
      focarPrimeiroErro(formulario.current);
    } else if (!resultado.erro.encerrarSessao) {
      definirErro(resultado.erro);
      focarPrimeiroErro(formulario.current);
    }
  }

  return (
    <form ref={formulario} className={[estilos.pagina, estilos.estreita].join(' ')} onSubmit={(e) => void solicitar(e)} noValidate>
      <div>
        <h1>Peça o seu cartão de crédito</h1>
        <p className={estilos.apoio}>Escolha a bandeira e o limite.</p>
      </div>

      <fieldset className={estilos.bandeiras} aria-describedby={semBandeira ? 'erro-bandeira' : undefined}>
        <legend>Escolha a bandeira</legend>
        <div className={estilos.opcoes}>
          {BANDEIRAS.map((opcao) => (
            <label key={opcao.codigo} className={[estilos.opcao, bandeira === opcao.codigo ? estilos.opcaoMarcada : ''].join(' ')}>
              <input
                type="radio"
                name="bandeira"
                value={opcao.codigo}
                checked={bandeira === opcao.codigo}
                onChange={() => {
                  definirBandeira(opcao.codigo);
                  definirSemBandeira(false);
                }}
              />
              <span className={estilos.circulo} aria-hidden="true" />
              {opcao.nome}
            </label>
          ))}
        </div>
        {semBandeira ? (
          <p id="erro-bandeira" className={estilos.erroBandeira} role="alert">
            Escolha a bandeira
          </p>
        ) : null}
      </fieldset>

      {faixa ? (
        <CampoValor
          rotulo="Limite do cartão"
          valor={limite}
          aoAlterar={(texto) => {
            definirLimite(texto);
            definirErrosLimite(undefined);
          }}
          erros={errosLimite}
          dica={`De ${formatarCentavos(faixa.minimo)} a ${formatarCentavos(faixa.maximo)}.`}
        />
      ) : null}

      <Aviso variante="info" titulo="Escolha com calma">
        <p>A bandeira não pode ser trocada depois, e cada CPF pode ter só um cartão.</p>
      </Aviso>

      {erro ? <AvisoErro erro={erro} aoTentarDeNovo={() => formulario.current?.requestSubmit()} /> : null}

      <Botao type="submit" largo carregando={enviando}>
        Solicitar cartão{nome ? ` ${nome}` : ''}
      </Botao>
    </form>
  );
}
