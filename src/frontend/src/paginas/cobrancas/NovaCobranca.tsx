import { useRef, useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router';
import { api } from '../../api/cliente';
import type { MensagemErro } from '../../api/erros';
import { caminhoDaCobranca } from '../../cobrancas/codigo';
import { Botao } from '../../design/componentes/Botao';
import { CampoTexto, CampoTextoLongo } from '../../design/componentes/Campos';
import { CampoValor } from '../../design/componentes/CampoValor';
import { Aviso, AvisoErro, Cartao } from '../../design/componentes/Feedback';
import { GrupoOpcoes } from '../../design/componentes/GrupoOpcoes';
import { LayoutEtapas } from '../../design/componentes/LayoutEtapas';
import { formatarDia, hojeBrasilia, somarDias } from '../../formatacao/dia';
import { cpfValido, mascararCpf, normalizarDocumento } from '../../formatacao/mascaras';
import { centavosParaNumero, interpretarValor, TAXA_ANTECIPACAO_PERCENTUAL } from '../../formatacao/valor';
import { focarPrimeiroErro } from '../avisosTransferencia';
import { useTitulo } from '../comum';
import { SomentePerfil } from '../SomentePerfil';
import estilos from './Cobrancas.module.css';

export const LIMITE_DESCRICAO = 200;

/** Nomes dos campos na API, na ordem da tela. */
const CAMPOS = ['destinatarioDocumento', 'prazoDias', 'valor', 'descricao'] as const;
type Campo = (typeof CAMPOS)[number];
type Erros = Partial<Record<Campo, string[]>>;

const MODOS = [
  { valor: 'link', rotulo: 'Gerar um link' },
  { valor: 'pessoa', rotulo: 'Enviar para uma pessoa' },
] as const;
type Modo = (typeof MODOS)[number]['valor'];

const PRAZO_PADRAO = '7';
const PRAZO_MAXIMO = 30;

/** Inteiro de 1 a 30, ou nulo. */
function lerPrazo(texto: string): number | null {
  const prazo = /^\d+$/.test(texto.trim()) ? Number(texto) : 0;
  return prazo >= 1 && prazo <= PRAZO_MAXIMO ? prazo : null;
}

/**
 * Emissão de cobrança pela PJ (specs/015-frontend-cartao-credito, US2; FR-010), por link ou enviada a uma PF com prazo
 * (specs/030-cobrancas-recebidas, US4).
 */
export function NovaCobranca() {
  useTitulo('Nova cobrança');

  return (
    <LayoutEtapas voltar={{ rotulo: 'Voltar às cobranças', para: '/cobrancas' }}>
      <SomentePerfil tipo="PessoaJuridica" titulo="Nova cobrança">
        <Formulario />
      </SomentePerfil>
    </LayoutEtapas>
  );
}

function Formulario() {
  const navegar = useNavigate();
  const [modo, definirModo] = useState<Modo>('link');
  const [cpf, definirCpf] = useState('');
  const [prazo, definirPrazo] = useState(PRAZO_PADRAO);
  const [valor, definirValor] = useState('');
  const [descricao, definirDescricao] = useState('');
  const [erros, definirErros] = useState<Erros>({});
  const [aviso, definirAviso] = useState<MensagemErro | null>(null);
  const [enviando, definirEnviando] = useState(false);
  const enviandoRef = useRef(false);
  const formulario = useRef<HTMLFormElement>(null);
  const prazoDias = lerPrazo(prazo);

  const limparErro = (campo: Campo) =>
    definirErros((atuais) => {
      const outros = { ...atuais };
      delete outros[campo];
      return outros;
    });

  async function emitir(evento: FormEvent) {
    evento.preventDefault();
    if (enviandoRef.current) return;

    const interpretado = interpretarValor(valor);
    const texto = descricao.trim();
    const paraPessoa = modo === 'pessoa';
    const locais: Erros = {
      ...(paraPessoa && !cpfValido(cpf) ? { destinatarioDocumento: [cpf ? 'Confira o CPF' : 'Informe o CPF de quem vai pagar'] } : {}),
      ...(paraPessoa && prazoDias === null ? { prazoDias: [`Informe um prazo de 1 a ${PRAZO_MAXIMO} dias`] } : {}),
      ...(interpretado.ok ? {} : { valor: [interpretado.erro] }),
      ...(texto ? {} : { descricao: ['Informe a descrição da cobrança'] }),
    };
    definirErros(locais);
    definirAviso(null);
    if (!interpretado.ok || Object.keys(locais).length > 0) {
      focarPrimeiroErro(formulario.current);
      return;
    }

    enviandoRef.current = true;
    definirEnviando(true);
    const resultado = await api.emitirCobranca(
      centavosParaNumero(interpretado.centavos),
      texto,
      paraPessoa && prazoDias !== null ? { destinatarioDocumento: normalizarDocumento(cpf), prazoDias } : undefined,
    );
    enviandoRef.current = false;
    definirEnviando(false);

    if (resultado.ok) {
      void navegar(caminhoDaCobranca(resultado.dados.codigo), { replace: true });
      return;
    }

    const { erro } = resultado;
    if (erro.encerrarSessao) return;
    const campos = erro.campos ?? {};
    const daTela = Object.fromEntries(CAMPOS.flatMap((campo) => (campos[campo] ? [[campo, campos[campo]]] : []))) as Erros;
    definirErros(daTela);
    if (Object.keys(daTela).length === 0) {
      const restantes = Object.values(campos).flat().join(' ');
      definirAviso(restantes ? { ...erro, detalhe: restantes } : erro);
    }
    focarPrimeiroErro(formulario.current);
  }

  return (
    <form ref={formulario} className={estilos.pagina} onSubmit={(e) => void emitir(e)} noValidate>
      <h1>Nova cobrança</h1>
      <GrupoOpcoes legenda="Como você quer cobrar?" opcoes={MODOS} atual={modo} aoEscolher={definirModo} ladoALado />
      <Cartao className={estilos.quadro} rotulo="Dados da cobrança">
        {modo === 'pessoa' ? (
          <div className={estilos.destinatario}>
            <CampoTexto
              rotulo="CPF de quem vai pagar"
              value={cpf}
              onChange={(e) => {
                definirCpf(mascararCpf(e.target.value));
                limparErro('destinatarioDocumento');
              }}
              erros={erros.destinatarioDocumento}
              inputMode="numeric"
              autoComplete="off"
              spellCheck={false}
              placeholder="000.000.000-00"
            />
            <CampoTexto
              rotulo="Prazo (dias)"
              value={prazo}
              onChange={(e) => {
                definirPrazo(e.target.value);
                limparErro('prazoDias');
              }}
              erros={erros.prazoDias}
              dica={prazoDias === null ? `De 1 a ${PRAZO_MAXIMO} dias.` : `Vale até ${formatarDia(somarDias(hojeBrasilia(), prazoDias))}`}
              inputMode="numeric"
              autoComplete="off"
              maxLength={4}
            />
          </div>
        ) : null}
        <CampoValor
          valor={valor}
          aoAlterar={(texto) => {
            definirValor(texto);
            limparErro('valor');
          }}
          erros={erros.valor}
          dica="Mínimo de R$ 0,01."
        />
        <CampoTextoLongo
          rotulo="Descrição"
          value={descricao}
          onChange={(e) => {
            definirDescricao(e.target.value);
            limparErro('descricao');
          }}
          erros={erros.descricao}
          maxLength={LIMITE_DESCRICAO}
          rows={3}
          dica={`${descricao.length}/${LIMITE_DESCRICAO}`}
        />
        <Aviso variante="info" titulo="Quando você recebe">
          <p>
            {`O valor integral cai em 30 dias úteis depois do pagamento. Para receber antes, a taxa é de ${TAXA_ANTECIPACAO_PERCENTUAL}%.`}
          </p>
        </Aviso>
      </Cartao>
      {aviso ? <AvisoErro erro={aviso} aoTentarDeNovo={() => formulario.current?.requestSubmit()} /> : null}
      <Botao type="submit" largo carregando={enviando}>
        Emitir cobrança
      </Botao>
    </form>
  );
}
