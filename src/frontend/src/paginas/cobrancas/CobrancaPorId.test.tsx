import { act, screen, waitFor } from '@testing-library/react';
import { delay, http, HttpResponse } from 'msw';
import { cartaoCredito, CODIGO, cobranca, cobrancaDirecionada, cobrancaPorIdDe, ID_COBRANCA, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp, voltarNoHistorico } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';

/** Cobrança aberta pelo id, a partir da notificação (specs/029-notificacoes-frontend, FR-020; R3). */
describe('/cobrancas/id/:cobrancaId', () => {
  it.each(['PessoaFisica', 'PessoaJuridica'] as const)('%s: carrega e troca o endereço por /c/{codigo}', async (perfil) => {
    servidor.use(
      http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobranca())),
      http.get('*/api/v1/cobrancas/:cobrancaId', async () => {
        await delay(50);
        return HttpResponse.json(cobranca());
      }),
    );
    renderizarApp(`/cobrancas/id/${ID_COBRANCA}`, { sessao: perfil });

    expect(await screen.findByText('Carregando a cobrança…')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`));
    expect(await screen.findByRole('heading', { name: perfil === 'PessoaFisica' ? 'Pagar cobrança' : 'Cobrança', level: 1 })).toBeInTheDocument();
  });

  it('troca com replace: voltar não passa pela rota intermediária', async () => {
    servidor.use(http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobranca())));
    renderizarApp(`/cobrancas/id/${ID_COBRANCA}`, { sessao: 'PessoaJuridica', anteriores: ['/perfil'] });
    await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`));

    act(() => voltarNoHistorico());
    await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent(/^\/perfil$/));
  });

  it('destinatária, pela notificação: chega à aprovação (specs/030-cobrancas-recebidas, US1)', async () => {
    servidor.use(
      cobrancaPorIdDe({ [ID_COBRANCA]: cobrancaDirecionada() }),
      http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobrancaDirecionada())),
      http.get('*/api/v1/cartoes/meu', () => HttpResponse.json(cartaoCredito())),
    );
    renderizarApp(`/cobrancas/id/${ID_COBRANCA}`, { sessao: 'PessoaFisica' });

    expect(await screen.findByRole('button', { name: /^Aprovar R\$/ })).toBeInTheDocument();
    expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`);
  });

  it('404: "Cobrança não encontrada"', async () => {
    servidor.use(cobrancaPorIdDe({}));
    renderizarApp('/cobrancas/id/019a8f77-0000-7890-abcd-ef1234567890', { sessao: 'PessoaFisica' });

    expect(await screen.findByText('Cobrança não encontrada')).toBeInTheDocument();
    expect(screen.getByTestId('rota-atual')).toHaveTextContent('/cobrancas/id/');
  });

  it('erro inesperado: AvisoErro com "Tentar de novo", que consulta de novo', async () => {
    let chamadas = 0;
    servidor.use(
      http.get('*/api/v1/cobrancas/:cobrancaId', () => (++chamadas === 1 ? problema('qualquer', 500) : HttpResponse.json(cobranca()))),
      http.get('*/api/v1/cobrancas/codigo/:codigo', () => HttpResponse.json(cobranca())),
    );
    const { usuario } = renderizarApp(`/cobrancas/id/${ID_COBRANCA}`, { sessao: 'PessoaJuridica' });

    const alerta = await screen.findByRole('alert');
    expect(alerta).toHaveTextContent(TRACE_ID);
    await usuario.click(screen.getByRole('button', { name: 'Tentar de novo' }));
    await waitFor(() => expect(screen.getByTestId('rota-atual')).toHaveTextContent(`/c/${CODIGO}`));
  });
});
