import { screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { formatarDia, hojeBrasilia, somarDias } from '../../formatacao/dia';
import { CODIGO, cobranca, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Emissão de cobrança (specs/015, US2; FR-010). */

const abrir = () => renderizarApp('/cobrancas/nova', { sessao: 'PessoaJuridica' });
const minha = (extra: object = {}) => cobranca({ lojista: { usuarioId: 'usuario-1', nome: 'Loja', documento: '98765432000199' }, ...extra });

function emitir(resposta: () => Response | Promise<Response>) {
  const corpos: unknown[] = [];
  servidor.use(
    http.post('*/api/v1/cobrancas', async ({ request }) => {
      corpos.push(await request.json());
      return resposta();
    }),
    http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(minha())),
  );
  return corpos;
}

describe('Nova cobrança', () => {
  it('emite uma só vez e mostra o detalhe com código e link', async () => {
    const corpos = emitir(async () => {
      await delay(20);
      return HttpResponse.json(minha(), { status: 201 });
    });
    const { usuario } = abrir();
    await usuario.type(await screen.findByLabelText('Valor'), '1.299,90');
    await usuario.type(screen.getByLabelText('Descrição'), '  Kit 3 Pacotes ');
    await usuario.dblClick(screen.getByRole('button', { name: 'Emitir cobrança' }));

    const link = await screen.findByRole('region', { name: 'Link de pagamento' });
    expect(link).toHaveTextContent(CODIGO);
    expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`);
    expect(corpos).toEqual([{ valor: 1299.9, descricao: 'Kit 3 Pacotes' }]);
  });

  it('valor e descrição inválidos: erro em cada campo, nada enviado', async () => {
    const corpos = emitir(() => HttpResponse.json(minha(), { status: 201 }));
    const { usuario } = abrir();
    await usuario.type(await screen.findByLabelText('Valor'), '1,999');
    await usuario.type(screen.getByLabelText('Descrição'), '   ');
    await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

    expect(screen.getByLabelText('Valor')).toHaveAccessibleDescription(/Use no máximo 2 casas decimais/);
    expect(screen.getByLabelText('Descrição')).toHaveAccessibleDescription(/Informe a descrição da cobrança/);
    await waitFor(() => expect(screen.getByLabelText('Valor')).toHaveFocus());
    expect(corpos).toEqual([]);

    await usuario.type(screen.getByLabelText('Valor'), '{Backspace}');
    expect(screen.getByLabelText('Valor')).not.toHaveAttribute('aria-invalid');
    expect(screen.getByLabelText('Descrição')).toHaveAttribute('aria-invalid');
  });

  describe('enviar para uma pessoa (specs/030-cobrancas-recebidas, US4)', () => {
    const CPF = 'CPF de quem vai pagar';
    const PRAZO = 'Prazo (dias)';
    const valeAte = (dias: number) => `Vale até ${formatarDia(somarDias(hojeBrasilia(), dias))}`;

    async function preencher(cpf: string) {
      const { usuario } = abrir();
      expect(await screen.findByRole('radio', { name: 'Gerar um link' })).toBeChecked();
      expect(screen.queryByLabelText(CPF)).not.toBeInTheDocument();
      await usuario.type(screen.getByLabelText('Valor'), '250');
      await usuario.type(screen.getByLabelText('Descrição'), 'Pedido 1234');
      await usuario.click(screen.getByRole('radio', { name: 'Enviar para uma pessoa' }));
      if (cpf) await usuario.type(screen.getByLabelText(CPF), cpf);
      return usuario;
    }

    it('envia CPF e prazo, com "Vale até" acompanhando o prazo', async () => {
      const corpos = emitir(() => HttpResponse.json(minha(), { status: 201 }));
      const usuario = await preencher('52998224725');
      expect(screen.getByLabelText(CPF)).toHaveValue('529.982.247-25');
      const prazo = screen.getByLabelText(PRAZO);
      expect(prazo).toHaveValue('7');
      expect(prazo).toHaveAccessibleDescription(valeAte(7));

      await usuario.clear(prazo);
      expect(prazo).toHaveAccessibleDescription('De 1 a 30 dias.');
      await usuario.type(prazo, '30');
      expect(prazo).toHaveAccessibleDescription(valeAte(30));
      await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

      await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`));
      expect(corpos).toEqual([{ valor: 250, descricao: 'Pedido 1234', destinatarioDocumento: '52998224725', prazoDias: 30 }]);
    });

    it.each(['0', '31', '1.5', 'abc'])('CPF errado e prazo "%s": erro em cada campo, foco no CPF, nada enviado', async (dias) => {
      const corpos = emitir(() => HttpResponse.json(minha(), { status: 201 }));
      const usuario = await preencher('52998224724');
      await usuario.clear(screen.getByLabelText(PRAZO));
      await usuario.type(screen.getByLabelText(PRAZO), dias);
      await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

      expect(screen.getByLabelText(CPF)).toHaveAccessibleDescription(/Confira o CPF/);
      expect(screen.getByLabelText(PRAZO)).toHaveAccessibleDescription(/Informe um prazo de 1 a 30 dias/);
      await waitFor(() => expect(screen.getByLabelText(CPF)).toHaveFocus());
      expect(corpos).toEqual([]);
    });

    it('sem CPF: pede o CPF', async () => {
      const usuario = await preencher('');
      await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));
      expect(screen.getByLabelText(CPF)).toHaveAccessibleDescription(/Informe o CPF de quem vai pagar/);
    });

    it('erros da API no CPF e no prazo, com o foco no primeiro e os valores mantidos', async () => {
      emitir(() =>
        problema('validacao', 400, {
          errors: { prazoDias: ['Informe um prazo de 1 a 30 dias.'], destinatarioDocumento: ['Este cliente não tem cartão de crédito ativo.'] },
        }),
      );
      const usuario = await preencher('52998224725');
      await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

      await waitFor(() => expect(screen.getByLabelText(CPF)).toHaveAccessibleDescription('Este cliente não tem cartão de crédito ativo.'));
      expect(screen.getByLabelText(PRAZO)).toHaveAccessibleDescription(/Informe um prazo de 1 a 30 dias\./);
      await waitFor(() => expect(screen.getByLabelText(CPF)).toHaveFocus());
      expect(screen.getByLabelText(CPF)).toHaveValue('529.982.247-25');
      expect(screen.getByLabelText('Valor')).toHaveValue('250');
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    });

    it('voltar para o link preserva valor e descrição, e não envia CPF nem prazo', async () => {
      const corpos = emitir(() => HttpResponse.json(minha(), { status: 201 }));
      const usuario = await preencher('52998224725');
      await usuario.click(screen.getByRole('radio', { name: 'Gerar um link' }));
      expect(screen.getByLabelText('Valor')).toHaveValue('250');
      expect(screen.getByLabelText('Descrição')).toHaveValue('Pedido 1234');
      await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

      await waitFor(() => expect(corpos).toEqual([{ valor: 250, descricao: 'Pedido 1234' }]));
    });
  });

  it('contador e limite de 200 caracteres', async () => {
    const { usuario } = abrir();
    const campo = await screen.findByLabelText('Descrição');
    expect(campo).toHaveAttribute('maxLength', '200');
    await usuario.type(campo, 'Café');
    expect(campo).toHaveAccessibleDescription('4/200');
  });

  it('erros da API por campo mantêm o que foi digitado', async () => {
    emitir(() => problema('validacao', 400, { errors: { valor: ['Valor acima do permitido.'] } }));
    const { usuario } = abrir();
    await usuario.type(await screen.findByLabelText('Valor'), '10');
    await usuario.type(screen.getByLabelText('Descrição'), 'Café');
    await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

    await waitFor(() => expect(screen.getByLabelText('Valor')).toHaveAccessibleDescription(/Valor acima do permitido\./));
    expect(screen.getByLabelText('Valor')).toHaveValue('10');
    expect(screen.getByLabelText('Descrição')).toHaveValue('Café');
  });

  it('falha de rede: orienta a conferir a lista, sem reenviar nem oferecer "Tentar de novo"', async () => {
    const corpos = emitir(() => HttpResponse.error());
    const { usuario } = abrir();
    await usuario.type(await screen.findByLabelText('Valor'), '10');
    await usuario.type(screen.getByLabelText('Descrição'), 'Café');
    await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent('Confira na lista se a cobrança foi criada antes de enviar de novo.');
    expect(within(alerta).getByRole('link', { name: 'Ver cobranças' })).toHaveAttribute('href', '/cobrancas');
    expect(within(alerta).queryByRole('button')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Descrição')).toHaveValue('Café');
    expect(corpos).toHaveLength(1);
  });

  it('erro inesperado: código de suporte', async () => {
    emitir(() => problema('x', 500));
    const { usuario } = abrir();
    await usuario.type(await screen.findByLabelText('Valor'), '10');
    await usuario.type(screen.getByLabelText('Descrição'), 'Café');
    await usuario.click(screen.getByRole('button', { name: 'Emitir cobrança' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID);
  });
});
