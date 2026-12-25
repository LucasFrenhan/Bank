import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { Trilha } from './Trilha';

/** Caminho até a tela atual (specs/031-navegacao-faturas, US3; research R5). */
describe('Trilha', () => {
  it('navegação "Caminho" com os níveis anteriores como links e o atual identificado', () => {
    render(
      <MemoryRouter>
        <Trilha
          niveis={[
            { rotulo: 'Cartão', para: '/cartao' },
            { rotulo: 'Faturas', para: '/cartao/faturas?pagina=2' },
            { rotulo: 'Dezembro de 2026' },
          ]}
        />
      </MemoryRouter>,
    );

    const caminho = screen.getByRole('navigation', { name: 'Caminho' });
    const itens = within(within(caminho).getByRole('list')).getAllByRole('listitem');
    expect(itens).toHaveLength(3);
    expect(within(caminho).getByRole('link', { name: 'Cartão' })).toHaveAttribute('href', '/cartao');
    expect(within(caminho).getByRole('link', { name: 'Faturas' })).toHaveAttribute('href', '/cartao/faturas?pagina=2');
    expect(within(caminho).queryByRole('link', { name: 'Dezembro de 2026' })).not.toBeInTheDocument();
    expect(within(caminho).getByText('Dezembro de 2026')).toHaveAttribute('aria-current', 'page');
    // O separador é decorativo: o nome acessível de cada item é só o rótulo.
    for (const separador of caminho.querySelectorAll('[data-separador]')) {
      expect(separador).toHaveAttribute('aria-hidden', 'true');
    }
    expect(caminho.querySelectorAll('[data-separador]')).toHaveLength(2);
    expect(within(caminho).getByRole('link', { name: 'Cartão' }).textContent).toBe('Cartão');
  });
});
