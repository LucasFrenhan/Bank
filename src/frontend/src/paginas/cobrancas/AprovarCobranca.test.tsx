import { screen, waitFor, within } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { CHAVE_OPERACOES } from '../../operacoes/chaves';
import {
  aprovacaoDe,
  cartaoCredito,
  CODIGO,
  COBRANCA_CANCELADA,
  COBRANCA_PAGA,
  COBRANCA_RECUSADA,
  cobrancaDirecionada,
  pagamento,
  problema,
} from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Aprovação da cobrança direcionada pela destinatária (specs/030-cobrancas-recebidas, US1; R12). */

type Resposta = () => Response;

function api(respostas: Resposta[] = [], cartao: Resposta = () => HttpResponse.json(cartaoCredito({ limiteDisponivel: 150 }))) {
  const estado = { cobranca: cobrancaDirecionada() as object };
  const aprovacao = aprovacaoDe(...respostas);
  servidor.use(
    http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(estado.cobranca)),
    http.get('*/api/v1/cartoes/meu', () => cartao()),
    aprovacao.handler,
  );
  return { estado, pedidos: aprovacao.pedidos };
}

const abrir = () => renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaFisica' });
const botaoAprovar = () => screen.findByRole('button', { name: /^Aprovar R\$\s299,90$/ });

describe('Aprovar cobrança direcionada', () => {
  it('mostra quem cobra, os dados, o prazo, o cartão e as parcelas, sem pedir dados do cartão', async () => {
    api();
    abrir();

    expect(await screen.findByRole('heading', { level: 1, name: 'Cobrança' })).toBeInTheDocument();
    await waitFor(() => expect(document.title).toBe('Cobrança · One Bank'));
    expect(screen.getByText('Pendente')).toBeInTheDocument();
    expect(screen.getByText('Cafeteria Grão Especial LTDA cobra de você')).toBeInTheDocument();
    const dados = screen.getByRole('region', { name: 'Cobrança' });
    expect(dados).toHaveTextContent(/R\$\s299,90/);
    expect(dados).toHaveTextContent('CNPJ 98.765.432/0001-99');
    expect(dados).toHaveTextContent('Kit 3 Pacotes');
    expect(dados).toHaveTextContent('Enviada em24 nov 2026, 13:30');
    expect(dados).toHaveTextContent('Vale até22 dez 2099');

    expect(await screen.findByText('Visa final 7899')).toBeInTheDocument();
    expect(await screen.findByRole('option', { name: /^3x de R\$\s99,9\d/ })).toBeInTheDocument();
    expect(await botaoAprovar()).toBeEnabled();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Menu principal' })).not.toBeInTheDocument();
  });

  it('aprova em 3x com a chave de idempotência e mostra o comprovante com o foco', async () => {
    const { pedidos } = api();
    const { usuario } = abrir();
    await screen.findByRole('option', { name: /^3x de/ });
    await usuario.selectOptions(screen.getByLabelText('Parcelas'), '3');
    await usuario.click(await botaoAprovar());

    const titulo = await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' });
    await waitFor(() => expect(titulo).toHaveFocus());
    const comprovante = screen.getByRole('region', { name: 'Comprovante' });
    for (const texto of ['Visa final 7899', 'AUT84K', 'Parcelas3x']) expect(comprovante).toHaveTextContent(texto);
    expect(pedidos).toEqual([{ parcelas: 3, chave: expect.stringMatching(/^[0-9a-f-]{36}$/) as string }]);
    expect(sessionStorage.getItem(CHAVE_OPERACOES)).toBe('{}');
  });

  it('clique duplo faz um só envio', async () => {
    const { pedidos } = api();
    servidor.use(
      http.post('*/api/v1/cobrancas/:cobrancaId/aprovar', async ({ request }) => {
        pedidos.push({ parcelas: null, chave: request.headers.get('Idempotency-Key') });
        await delay(30);
        return HttpResponse.json(pagamento());
      }),
    );
    const { usuario } = abrir();
    await usuario.dblClick(await botaoAprovar());

    expect(await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' })).toBeInTheDocument();
    expect(pedidos).toHaveLength(1);
  });

  it('503: "Tentar de novo" reenvia com a mesma chave', async () => {
    const { pedidos } = api([() => problema('servico-pagamento-indisponivel', 503)]);
    const { usuario } = abrir();
    await usuario.click(await botaoAprovar());

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent('Serviço de pagamento indisponível');
    await usuario.click(within(alerta).getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' })).toBeInTheDocument();
    expect(pedidos).toHaveLength(2);
    expect(pedidos[1]!.chave).toBe(pedidos[0]!.chave);
  });

  it.each([
    ['limite-cartao-insuficiente', 'Limite insuficiente', /^Você tem R\$\s150,00 de limite disponível\.$/],
    ['cartao-vencido', 'O seu cartão está vencido', 'A compra não foi feita.'],
    ['sem-cartao-credito', 'Você não tem cartão de crédito', 'Peça o seu para aprovar esta cobrança.'],
  ])('422 %s: mostra o motivo e mantém a ação', async (codigo, titulo, detalhe) => {
    api([() => problema(codigo, 422)]);
    const { usuario } = abrir();
    await usuario.click(await botaoAprovar());

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent(titulo);
    expect(await within(alerta).findByText(detalhe)).toBeInTheDocument();
    expect(await botaoAprovar()).toBeEnabled();
  });

  it.each([
    ['sem cartão', () => problema('cartao-nao-encontrado', 404), 'Você precisa de um cartão ativo para aprovar'],
    ['cartão pendente de registro', () => HttpResponse.json(cartaoCredito({ estado: 'pendente-registro' })), 'O seu cartão ainda está sendo registrado'],
  ] as const)('%s: aviso com o link do cartão no lugar de "Aprovar"', async (_caso, cartao, texto) => {
    api([], cartao);
    abrir();

    expect(await screen.findByText(texto)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ir para o cartão' })).toHaveAttribute('href', '/cartao');
    expect(screen.queryByRole('button', { name: /^Aprovar/ })).not.toBeInTheDocument();
  });

  it('falha ao consultar o cartão: "Tentar de novo" consulta outra vez', async () => {
    let consultas = 0;
    api([], () => (++consultas === 1 ? problema('qualquer', 500) : HttpResponse.json(cartaoCredito())));
    const { usuario } = abrir();

    await usuario.click(await screen.findByRole('button', { name: 'Tentar de novo' }));
    expect(await screen.findByText('Visa final 7899')).toBeInTheDocument();
    expect(await botaoAprovar()).toBeEnabled();
  });

  it('409: recarrega, mostra a situação atual com o foco no título e a anuncia', async () => {
    const { estado } = api([() => problema('cobranca-nao-pendente', 409)]);
    const { usuario } = abrir();
    const botao = await botaoAprovar();
    estado.cobranca = cobrancaDirecionada(COBRANCA_CANCELADA);
    await usuario.click(botao);

    expect(await screen.findByText(/^A loja cancelou esta cobrança em/)).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Cobrança' })).toHaveFocus());
    expect(screen.getByRole('status')).toHaveTextContent('Cobrança cancelada');
    expect(screen.queryByRole('button', { name: /^Aprovar/ })).not.toBeInTheDocument();
  });

  describe('recusar', () => {
    function recusaDe(resposta: Resposta = () => HttpResponse.json(cobrancaDirecionada(COBRANCA_RECUSADA))) {
      const pedidos: string[] = [];
      servidor.use(
        http.post('*/api/v1/cobrancas/:cobrancaId/recusar', async ({ params }) => {
          pedidos.push(params.cobrancaId as string);
          await delay(10);
          return resposta();
        }),
      );
      return pedidos;
    }
    const botaoRecusar = () => screen.findByRole('button', { name: 'Recusar cobrança' });

    it.each(['Voltar', 'Esc'])('%s não chama a API e devolve o foco', async (saida) => {
      api();
      const pedidos = recusaDe();
      const { usuario } = abrir();
      await usuario.click(await botaoRecusar());

      const confirmacao = screen.getByRole('region', { name: 'Recusar esta cobrança?' });
      expect(confirmacao).toHaveTextContent('A loja será avisada e não dá para desfazer.');
      expect(within(confirmacao).getByRole('heading')).toHaveFocus();
      if (saida === 'Esc') await usuario.keyboard('{Escape}');
      else await usuario.click(within(confirmacao).getByRole('button', { name: 'Voltar' }));

      expect(await botaoRecusar()).toHaveFocus();
      expect(pedidos).toEqual([]);
    });

    it('confirma uma vez e mostra a situação com o foco no título', async () => {
      api();
      const pedidos = recusaDe();
      const { usuario } = abrir();
      await usuario.click(await botaoRecusar());
      await usuario.dblClick(screen.getByRole('button', { name: 'Recusar' }));

      expect(await screen.findByText(/^Você recusou esta cobrança em/)).toBeInTheDocument();
      await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Cobrança' })).toHaveFocus());
      expect(screen.getByRole('status')).toHaveTextContent('Cobrança recusada');
      expect(screen.queryByRole('button', { name: /Aprovar|Recusar/ })).not.toBeInTheDocument();
      expect(pedidos).toEqual([cobrancaDirecionada().cobrancaId]);
    });

    it('409: recarrega e mostra a situação atual', async () => {
      const { estado } = api();
      recusaDe(() => problema('cobranca-nao-pendente', 409));
      const { usuario } = abrir();
      await usuario.click(await botaoRecusar());
      estado.cobranca = cobrancaDirecionada(COBRANCA_CANCELADA);
      await usuario.click(screen.getByRole('button', { name: 'Recusar' }));

      expect(await screen.findByText(/^A loja cancelou esta cobrança em/)).toBeInTheDocument();
    });

    it('falha: avisa na confirmação e "Tentar de novo" recusa', async () => {
      api();
      let tentativas = 0;
      recusaDe(() => (++tentativas === 1 ? problema('qualquer', 500) : HttpResponse.json(cobrancaDirecionada(COBRANCA_RECUSADA))));
      const { usuario } = abrir();
      await usuario.click(await botaoRecusar());
      await usuario.click(screen.getByRole('button', { name: 'Recusar' }));

      await usuario.click(within(await screen.findByRole('alert')).getByRole('button', { name: 'Tentar de novo' }));
      expect(await screen.findByText(/^Você recusou esta cobrança em/)).toBeInTheDocument();
    });

    it.each([
      ['sem cartão', () => problema('cartao-nao-encontrado', 404), 'Você precisa de um cartão ativo para aprovar'],
      ['cartão pendente', () => HttpResponse.json(cartaoCredito({ estado: 'pendente-registro' })), 'O seu cartão ainda está sendo registrado'],
      ['falha do cartão', () => problema('qualquer', 500), 'Tentar de novo'],
    ] as const)('%s: dá para recusar', async (_caso, cartao, texto) => {
      api([], cartao);
      recusaDe();
      const { usuario } = abrir();
      await screen.findByText(texto);
      await usuario.click(await botaoRecusar());
      await usuario.click(screen.getByRole('button', { name: 'Recusar' }));

      expect(await screen.findByText(/^Você recusou esta cobrança em/)).toBeInTheDocument();
    });

    it('fica desabilitado durante a aprovação', async () => {
      api();
      servidor.use(
        http.post('*/api/v1/cobrancas/:cobrancaId/aprovar', async () => {
          await delay(100);
          return HttpResponse.json(pagamento());
        }),
      );
      const { usuario } = abrir();
      await usuario.click(await botaoAprovar());

      expect(await botaoRecusar()).toBeDisabled();
      expect(await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' })).toBeInTheDocument();
    });
  });

  it('chave já usada com outras parcelas: mostra a cobrança como ela está', async () => {
    const { estado } = api([() => problema('idempotencia-divergente', 409)]);
    const { usuario } = abrir();
    const botao = await botaoAprovar();
    estado.cobranca = cobrancaDirecionada(COBRANCA_PAGA);
    await usuario.click(botao);

    expect(await screen.findByRole('heading', { level: 1, name: 'Pagamento aprovado' })).toBeInTheDocument();
  });
});
