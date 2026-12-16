import { useEffect, useRef } from 'react';
import type { Cobranca } from '../../api/cliente';
import { SeloSituacao } from '../../design/componentes/SeloSituacao';
import { formatarDataHora } from '../../formatacao/data';
import { formatarDia } from '../../formatacao/dia';
import { useTitulo } from '../comum';
import estilos from './Cobrancas.module.css';
import { ResumoCobranca } from './ResumoCobranca';

/** O que aconteceu com a cobrança (specs/030-cobrancas-recebidas, contracts/frontend.md "Encerrada"). */
function textoDoEncerramento({ status, recusadaEm, canceladaEm, validaAte }: Cobranca): string | null {
  if (status === 'Recusada' && recusadaEm) return `Você recusou esta cobrança em ${formatarDataHora(recusadaEm)}.`;
  if (status === 'Expirada' && validaAte) return `O prazo para responder terminou em ${formatarDia(validaAte)}.`;
  if (status === 'Cancelada' && canceladaEm) return `A loja cancelou esta cobrança em ${formatarDataHora(canceladaEm)}.`;
  return null;
}

/** Cobrança recusada, expirada ou cancelada, vista pela destinatária: sem ações (specs/030-cobrancas-recebidas, US1). */
export function CobrancaEncerrada({ cobranca, focar }: { cobranca: Cobranca; focar: boolean }) {
  useTitulo('Cobrança');
  const titulo = useRef<HTMLHeadingElement>(null);
  const texto = textoDoEncerramento(cobranca);

  // Depois de uma ação da pessoa, o botão que tinha o foco saiu da tela.
  useEffect(() => {
    if (focar) titulo.current?.focus();
  }, [focar]);

  return (
    <div className={estilos.pagina}>
      <div className={estilos.tituloComSelo}>
        <h1 ref={titulo} tabIndex={-1}>
          Cobrança
        </h1>
        <SeloSituacao situacao={cobranca.status} />
      </div>
      {texto ? <p className={estilos.apoio}>{texto}</p> : null}
      <ResumoCobranca cobranca={cobranca} />
    </div>
  );
}
