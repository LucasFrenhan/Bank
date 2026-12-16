import { screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import {
  cartaoCredito,
  CODIGO,
  COBRANCA_CANCELADA,
  COBRANCA_EXPIRADA,
  COBRANCA_PAGA,
  COBRANCA_RECUSADA,
  cobrancaDirecionada,
  paginado,
  problema,
} from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Lista das cobranças recebidas pela PF (specs/030-cobrancas-recebidas, US2; FR-012 a FR-015). */

const ROTA = '/api/v1/cobrancas/recebidas';
const FILTRO = { parametro: 'status', campo: 'status' };
const TODAS = [
  cobrancaDirecionada({ descricao: 'Pendente agora', validaAte: '2026-12-22' }),
  ...[COBRANCA_PAGA, COBRANCA_RECUSADA, COBRANCA_CANCELADA, COBRANCA_EXPIRADA].map((situacao) =>
    cobrancaDirecionada({ cobrancaId: situacao.status, codigo: 'ABCD-EFGH', descricao: `Já ${situacao.status}`, ...situacao }),
  ),
];

const abrir = (rota = '/cobrancas/recebidas') => renderizarApp(rota, { sessao: 'PessoaFisica' });
const lista = () => screen.findByRole('region', { name: 'Lista de cobranças recebidas' });

describe('Cobranças recebidas', () => {
  it('linhas com lojista, descrição, situação, valor e prazo', async () => {
    servidor.use(paginado(ROTA, TODAS, FILTRO));
    abrir();

    const linhas = within(await lista()).getAllByRole('link');
    expect(linhas).toHaveLength(5);
    expect(linhas[0]).toHaveAttribute('href', `/c/${CODIGO}`);
    expect(linhas[0]).toHaveTextContent(/Cafeteria Grão Especial LTDA.*Pendente agora.*vale até 22 dez.*Pendente.*R\$\s299,90/);
    expect(linhas[4]).toHaveTextContent(/expirou em 1 dez.*Expirada/);
    for (const i of [1, 2, 3]) expect(linhas[i]).not.toHaveTextContent(/vale até|expirou em/);
    expect(screen.getByRole('heading', { level: 1, name: 'Cobranças recebidas' })).toBeInTheDocument();
    await waitFor(() => expect(document.title).toBe('Cobranças recebidas · One Bank'));
  });

  it.each([
    ['Pendentes', 'pendentes', 'Pendente agora'],
    ['Pagas', 'pagas', 'Já Paga'],
    ['Recusadas', 'recusadas', 'Já Recusada'],
    ['Canceladas', 'canceladas', 'Já Cancelada'],
    ['Expiradas', 'expiradas', 'Já Expirada'],
  ])('filtro %s no endereço', async (botao, situacao, descricao) => {
    servidor.use(paginado(ROTA, TODAS, FILTRO));
    const { usuario } = abrir();
    await lista();
    await usuario.click(screen.getByRole('button', { name: botao }));

    await waitFor(async () => expect(within(await lista()).getAllByRole('link')).toHaveLength(1));
    expect(screen.getByRole('link', { name: new RegExp(descricao) })).toBeInTheDocument();
    expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/cobrancas/recebidas?situacao=${situacao}`);
  });

  it('o filtro do endereço vale ao abrir e na volta da cobrança', async () => {
    servidor.use(
      paginado(ROTA, TODAS, FILTRO),
      http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobrancaDirecionada())),
      http.get('*/api/v1/cartoes/meu', () => HttpResponse.json(cartaoCredito())),
    );
    const { usuario } = abrir('/cobrancas/recebidas?situacao=pendentes');

    expect(await screen.findByRole('button', { name: 'Pendentes' })).toHaveAttribute('aria-pressed', 'true');
    await usuario.click(await screen.findByRole('link', { name: /Pendente agora/ }));
    expect(await screen.findByRole('button', { name: /^Aprovar/ })).toBeInTheDocument();
    await usuario.click(screen.getByRole('link', { name: 'Voltar às cobranças' }));

    expect(await screen.findByRole('link', { name: /Pendente agora/ })).toBeInTheDocument();
    expect(screen.getByTestId('rota-atual')).toHaveTextContent('/cobrancas/recebidas?situacao=pendentes');
  });

  it('sem origem, a volta da cobrança é a lista inteira', async () => {
    servidor.use(http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobrancaDirecionada(COBRANCA_RECUSADA))));
    abrir(`/c/${CODIGO}`);
    expect(await screen.findByRole('link', { name: 'Voltar às cobranças' })).toHaveAttribute('href', '/cobrancas/recebidas');
  });

  it('vazia, com e sem filtro', async () => {
    const { usuario } = abrir();
    expect(await screen.findByText('Nenhuma cobrança recebida')).toBeInTheDocument();
    expect(screen.getByText('Quando uma loja enviar uma cobrança para você, ela aparece aqui.')).toBeInTheDocument();

    await usuario.click(screen.getByRole('button', { name: 'Recusadas' }));
    expect(await screen.findByText('Nenhuma cobrança nesta situação')).toBeInTheDocument();
  });

  it('erro: "Tentar de novo" consulta outra vez', async () => {
    let chamadas = 0;
    servidor.use(
      http.get(`*${ROTA}`, () =>
        ++chamadas === 1 ? problema('x', 500) : HttpResponse.json({ itens: TODAS, paginaAtual: 1, tamanhoPagina: 20, totalItens: 5 }),
      ),
    );
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Tentar de novo' }));
    expect(await screen.findByRole('link', { name: /Pendente agora/ })).toBeInTheDocument();
  });

  it('PJ: área de Pessoa Física, sem chamar a API', async () => {
    let chamadas = 0;
    servidor.use(http.get(`*${ROTA}`, () => { chamadas++; return HttpResponse.json({}); }));
    renderizarApp('/cobrancas/recebidas', { sessao: 'PessoaJuridica' });

    expect(await screen.findByText('Área indisponível para o seu tipo de conta')).toBeInTheDocument();
    expect(screen.getByText('As cobranças recebidas são para contas Pessoa Física.')).toBeInTheDocument();
    expect(chamadas).toBe(0);
  });
});
