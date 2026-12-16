import { focarPrimeiroErro } from './avisosTransferencia';

describe('focarPrimeiroErro', () => {
  it('espera o erro que ainda não foi pintado', async () => {
    const raiz = document.createElement('form');
    raiz.innerHTML = '<input id="certo"><input id="errado">';
    document.body.append(raiz);
    const errado = raiz.querySelector<HTMLInputElement>('#errado')!;

    focarPrimeiroErro(raiz);
    await new Promise((seguir) => setTimeout(seguir));
    errado.setAttribute('aria-invalid', 'true');

    await vi.waitFor(() => expect(errado).toHaveFocus());
    raiz.remove();
  });
});
