import { Link } from 'react-router';
import estilos from './Trilha.module.css';

export interface NivelTrilha {
  rotulo: string;
  /** Destino do nível; o último (a tela atual) não tem. */
  para?: string;
}

/**
 * Caminho até a tela atual, como "Cartão › Faturas › Dezembro de 2026" (specs/031-navegacao-faturas, US3; research
 * R5). Anunciado como navegação; o nível atual leva `aria-current="page"` e o separador é decorativo.
 */
export function Trilha({ niveis }: { niveis: NivelTrilha[] }) {
  return (
    <nav aria-label="Caminho" className={estilos.trilha}>
      <ol className={estilos.niveis}>
        {niveis.map((nivel, i) => (
          <li key={`${i}-${nivel.rotulo}`} className={estilos.nivel}>
            {i > 0 ? (
              <span className={estilos.separador} aria-hidden="true" data-separador>
                ›
              </span>
            ) : null}
            {nivel.para !== undefined && i < niveis.length - 1 ? (
              <Link to={nivel.para} className={estilos.link}>
                {nivel.rotulo}
              </Link>
            ) : (
              <span className={estilos.atual} aria-current="page">
                {nivel.rotulo}
              </span>
            )}
          </li>
        ))}
      </ol>
    </nav>
  );
}
