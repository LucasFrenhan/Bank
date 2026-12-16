import { useId } from 'react';
import estilos from './GrupoOpcoes.module.css';

/** Escolha de uma opção em botões de rádio: bandeira do cartão (specs/015) e modo da cobrança (specs/030). */
export function GrupoOpcoes<T extends string>({
  legenda,
  opcoes,
  atual,
  aoEscolher,
  ladoALado = false,
  erro,
}: {
  legenda: string;
  opcoes: readonly { valor: T; rotulo: string }[];
  atual: T | null;
  aoEscolher: (valor: T) => void;
  /** Duas colunas a partir de 480 px. */
  ladoALado?: boolean;
  erro?: string | undefined;
}) {
  const id = useId();

  return (
    <fieldset className={estilos.grupo} aria-describedby={erro ? `${id}-erro` : undefined}>
      <legend>{legenda}</legend>
      <div className={[estilos.opcoes, ladoALado ? estilos.ladoALado : ''].join(' ')}>
        {opcoes.map(({ valor, rotulo }) => (
          <label key={valor} className={[estilos.opcao, atual === valor ? estilos.opcaoMarcada : ''].join(' ')}>
            <input type="radio" name={id} value={valor} checked={atual === valor} onChange={() => aoEscolher(valor)} />
            <span className={estilos.circulo} aria-hidden="true" />
            {rotulo}
          </label>
        ))}
      </div>
      {erro ? (
        <p id={`${id}-erro`} className={estilos.erro} role="alert">
          {erro}
        </p>
      ) : null}
    </fieldset>
  );
}
