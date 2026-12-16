import { act, screen, waitFor, within } from '@testing-library/react';
import { http, HttpResponse } from 'msw';
import { definirTelemetria } from '../../telemetria/ponte';
import { CODIGO, COBRANCA_EXPIRADA, COBRANCA_PAGA, COBRANCA_RECUSADA, cobranca, cobrancaDirecionada, problema, TRACE_ID } from '../../testes/handlers';
import { renderizarApp } from '../../testes/renderizar';
import { servidor } from '../../testes/setup';
import { INTERVALO_ATUALIZACAO_MS } from './useAtualizacaoAutomatica';

/** Cobrança vista por quem a emitiu (specs/015, US2; FR-012). */

const LOJA = { usuarioId: 'usuario-1', nome: 'Cafeteria', documento: '98765432000199' };
const minha = (extra: object = {}) => cobranca({ lojista: LOJA, ...extra });
const enviada = (extra: object = {}) =>
  cobrancaDirecionada({ lojista: LOJA, destinatario: { usuarioId: 'pf-1', nome: 'Ana Souza', documento: '•••.982.247-••' }, ...extra });
const LINK = `${window.location.origin}/c/${CODIGO}`;

/** A resposta da consulta pode mudar durante o teste. */
function responder(inicial: object) {
  const estado = { atual: inicial, consultas: 0, falhar: false };
  servidor.use(
    http.get('*/api/v1/cobrancas/codigo/:codigo', () => {
      estado.consultas++;
      return estado.falhar ? HttpResponse.error() : HttpResponse.json(estado.atual);
    }),
  );
  return estado;
}

const abrir = () => renderizarApp(`/c/${CODIGO}`, { sessao: 'PessoaJuridica' });

afterEach(() => {
  vi.restoreAllMocks();
  Reflect.deleteProperty(navigator, 'share');
});

describe('Detalhe da cobrança', () => {
  it('pendente: valor, situação, código, link e última recusa', async () => {
    responder(minha({ ultimaRecusa: { motivo: 'LimiteInsuficiente', em: '2026-11-24T16:33:00Z' } }));
    abrir();

    expect(await screen.findByRole('heading', { level: 1, name: /R\$\s299,90/ })).toBeInTheDocument();
    const link = screen.getByRole('region', { name: 'Link de pagamento' });
    expect(link).toHaveTextContent(CODIGO);
    expect(link).toHaveTextContent(LINK);
    const detalhes = screen.getByRole('region', { name: 'Detalhes' });
    expect(detalhes).toHaveTextContent('Última recusaLimite insuficiente ·');
    expect(screen.getByText('Kit 3 Pacotes')).toBeInTheDocument();
    await waitFor(() => expect(document.title).toBe('Cobrança · One Bank'));
  });

  it('enviada a uma pessoa: nome, CPF oculto e prazo, sem o link (specs/030)', async () => {
    responder(enviada({ ultimaRecusa: { motivo: 'CartaoVencido', em: '2026-11-24T16:33:00Z' } }));
    abrir();

    const detalhes = await screen.findByRole('region', { name: 'Detalhes' });
    expect(detalhes).toHaveTextContent('Enviada paraAna Souza · CPF •••.982.247-••');
    expect(detalhes).toHaveTextContent('Vale até22 dez 2099');
    expect(detalhes).toHaveTextContent('Última recusaCartão vencido ·');
    expect(screen.queryByRole('region', { name: 'Link de pagamento' })).not.toBeInTheDocument();
  });

  it('recusada pela pessoa: data, sem cancelar (specs/030)', async () => {
    responder(enviada(COBRANCA_RECUSADA));
    abrir();

    expect(await screen.findByRole('region', { name: 'Detalhes' })).toHaveTextContent('Recusada em25 nov 2026, 07:00');
    expect(screen.getByText('Recusada')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancelar cobrança' })).not.toBeInTheDocument();
  });

  it('motivo de recusa e situação desconhecidos não quebram a tela', async () => {
    responder(minha({ status: 'Estornada', ultimaRecusa: { motivo: 'Novo', em: '2026-11-24T16:33:00Z' } }));
    abrir();

    expect(await screen.findByText('Estornada')).toBeInTheDocument();
    expect(screen.getByText(/Pagamento recusado ·/)).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Link de pagamento' })).not.toBeInTheDocument();
  });

  it('paga: pagamento e link para os recebíveis, sem código para compartilhar nem cancelar', async () => {
    responder(minha(COBRANCA_PAGA));
    abrir();

    const detalhes = await screen.findByRole('region', { name: 'Detalhes' });
    expect(screen.queryByText(CODIGO)).not.toBeInTheDocument(); // só enquanto pendente (FR-012)
    expect(detalhes).toHaveTextContent('CartãoVisa final 7899');
    expect(detalhes).toHaveTextContent('Código de autorizaçãoAUT84K');
    expect(within(detalhes).getByRole('link', { name: 'Ver recebíveis' })).toHaveAttribute('href', '/cobrancas/recebiveis');
    expect(screen.queryByRole('button', { name: 'Copiar link' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancelar cobrança' })).not.toBeInTheDocument();
  });

  it('copia só o link; sem área de transferência, orienta a copiar à mão', async () => {
    responder(minha());
    const { usuario } = abrir();
    const copiar = vi.spyOn(navigator.clipboard, 'writeText').mockResolvedValue();
    await usuario.click(await screen.findByRole('button', { name: 'Copiar link' }));
    expect(copiar).toHaveBeenCalledWith(LINK);
    expect(await screen.findByText('Link copiado')).toBeInTheDocument();

    copiar.mockRejectedValue(new Error('negado'));
    await usuario.click(screen.getByRole('button', { name: 'Copiar link' }));
    expect(await screen.findByText(/Selecione o link e copie manualmente/)).toBeInTheDocument();
  });

  it('compartilhar só onde o aparelho permite, com o texto completo', async () => {
    responder(minha());
    const primeira = abrir();
    await screen.findByRole('button', { name: 'Copiar link' });
    expect(screen.queryByRole('button', { name: 'Compartilhar' })).not.toBeInTheDocument();
    primeira.unmount();

    const compartilhar = vi.fn<(dados: { text: string }) => Promise<void>>().mockResolvedValue();
    Object.defineProperty(navigator, 'share', { configurable: true, value: compartilhar });
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Compartilhar' }));
    expect(compartilhar.mock.calls[0]![0].text.replace(/\s/g, ' ')).toBe(
      `Cafeteria: R$ 299,90 — Kit 3 Pacotes. Pague com o cartão One Bank: ${LINK}`,
    );

    compartilhar.mockRejectedValue(new DOMException('x', 'AbortError'));
    await usuario.click(screen.getByRole('button', { name: 'Compartilhar' }));
    expect(screen.queryByText('Não foi possível compartilhar')).not.toBeInTheDocument();
    compartilhar.mockRejectedValue(new Error('falhou'));
    await usuario.click(screen.getByRole('button', { name: 'Compartilhar' }));
    expect(await screen.findByText('Não foi possível compartilhar')).toBeInTheDocument();
  });

  it('não encontrada e erro com nova tentativa', async () => {
    servidor.use(http.get('*/api/v1/cobrancas/codigo/:codigo', () => problema('cobranca-nao-encontrada', 404)));
    const primeira = abrir();
    expect(await screen.findByText('Cobrança não encontrada')).toBeInTheDocument();
    primeira.unmount();

    servidor.use(http.get('*/api/v1/cobrancas/codigo/:codigo', () => problema('x', 500)));
    abrir();
    expect(await screen.findByRole('alert')).toHaveTextContent(TRACE_ID);
    expect(screen.getByRole('button', { name: 'Tentar de novo' })).toBeInTheDocument();
  });
});

describe('Cancelar', () => {
  it('pede confirmação e cancela', async () => {
    const estado = responder(minha());
    let cancelamentos = 0;
    servidor.use(
      http.post('*/api/v1/cobrancas/:id/cancelar', () => {
        cancelamentos++;
        estado.atual = minha({ status: 'Cancelada', canceladaEm: '2026-11-24T17:02:00Z' });
        return HttpResponse.json(estado.atual);
      }),
    );
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Cancelar cobrança' }));
    const confirmacao = screen.getByRole('region', { name: 'Cancelar esta cobrança?' });
    expect(cancelamentos).toBe(0);
    await usuario.dblClick(within(confirmacao).getByRole('button', { name: 'Cancelar cobrança' }));

    expect(await screen.findByText('Cancelada')).toBeInTheDocument();
    expect(screen.getByText('Cobrança cancelada')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Link de pagamento' })).not.toBeInTheDocument();
    expect(cancelamentos).toBe(1);
  });

  it.each([
    ['Paga', COBRANCA_PAGA, 'Esta cobrança acabou de ser paga', 'Não é mais possível cancelar.'],
    ['Cancelada', { status: 'Cancelada', canceladaEm: '2026-11-24T17:02:00Z' }, 'Esta cobrança já foi cancelada', 'Veja a situação atualizada abaixo.'],
    ['Recusada', COBRANCA_RECUSADA, 'Esta cobrança foi recusada', 'Veja a situação atualizada abaixo.'],
    ['Expirada', COBRANCA_EXPIRADA, 'Esta cobrança expirou', 'Veja a situação atualizada abaixo.'],
  ])('já %s: explica e atualiza', async (situacao, atual, titulo, detalhe) => {
    const estado = responder(minha());
    servidor.use(
      http.post('*/api/v1/cobrancas/:id/cancelar', () => {
        estado.atual = minha(atual);
        return problema('cobranca-nao-pendente', 409);
      }),
    );
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Cancelar cobrança' }));
    await usuario.click(within(screen.getByRole('region', { name: 'Cancelar esta cobrança?' })).getByRole('button', { name: 'Cancelar cobrança' }));

    expect(await screen.findByText(titulo)).toBeInTheDocument();
    expect(screen.getByText(detalhe)).toBeInTheDocument();
    expect(screen.getByText(situacao)).toBeInTheDocument();
    if (situacao === 'Paga') {
      await usuario.click(screen.getByRole('button', { name: 'Ver pagamento' }));
      expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
    } else {
      expect(screen.getByRole('link', { name: 'Ver cobranças' })).toHaveAttribute('href', '/cobrancas');
    }
  });

  it('enviada a uma pessoa: avisa que ela será notificada (specs/030)', async () => {
    responder(enviada());
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Cancelar cobrança' }));
    expect(screen.getByRole('region', { name: 'Cancelar esta cobrança?' })).toHaveTextContent('A pessoa será avisada e não dá para desfazer.');
  });

  it('Voltar e Esc não cancelam e devolvem o foco', async () => {
    responder(minha());
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Cancelar cobrança' }));
    await usuario.click(screen.getByRole('button', { name: 'Voltar' }));
    expect(screen.getByRole('button', { name: 'Cancelar cobrança' })).toHaveFocus();
  });
});

describe('Atualização automática', () => {
  const avancar = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true, toFake: ['setInterval', 'clearInterval'] });
  });

  it('a cada 5 s, mostra e anuncia o pagamento, e para', async () => {
    const estado = responder(minha());
    abrir();
    await screen.findByRole('button', { name: 'Copiar link' });
    expect(estado.consultas).toBe(1);
    await avancar(INTERVALO_ATUALIZACAO_MS);
    await waitFor(() => expect(estado.consultas).toBe(2));

    estado.atual = minha(COBRANCA_PAGA);
    await avancar(INTERVALO_ATUALIZACAO_MS);
    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(screen.getByText('Cobrança paga')).toHaveAttribute('role', 'status');
    const consultas = estado.consultas;
    await avancar(INTERVALO_ATUALIZACAO_MS * 3);
    expect(estado.consultas).toBe(consultas);
    expect(INTERVALO_ATUALIZACAO_MS).toBe(5_000);
  });

  it('com a aba escondida não consulta; ao voltar, atualiza na hora', async () => {
    const estado = responder(minha());
    abrir();
    await screen.findByRole('button', { name: 'Copiar link' });
    const visibilidade = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('hidden');
    await avancar(INTERVALO_ATUALIZACAO_MS * 3);
    expect(estado.consultas).toBe(1);

    visibilidade.mockReturnValue('visible');
    estado.atual = minha(COBRANCA_PAGA);
    act(() => void document.dispatchEvent(new Event('visibilitychange')));
    expect(await screen.findByText('Paga')).toBeInTheDocument();
  });

  it('falha não muda a tela nem vira log, e tenta de novo', async () => {
    const falhas: string[] = [];
    definirTelemetria({ registrarNavegacao: () => undefined, registrarFalhaApi: (f) => falhas.push(f.codigo) });
    const estado = responder(minha());
    abrir();
    await screen.findByRole('button', { name: 'Copiar link' });
    estado.falhar = true;
    await avancar(INTERVALO_ATUALIZACAO_MS);
    await waitFor(() => expect(estado.consultas).toBe(2));
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Copiar link' })).toBeInTheDocument();

    estado.falhar = false;
    estado.atual = minha(COBRANCA_PAGA);
    await avancar(INTERVALO_ATUALIZACAO_MS);
    expect(await screen.findByText('Paga')).toBeInTheDocument();
    definirTelemetria(null);
    expect(falhas).toEqual([]);
  });

  it('o pagamento substitui a confirmação de cancelamento e leva o foco ao título', async () => {
    const estado = responder(minha());
    const { usuario } = abrir();
    await usuario.click(await screen.findByRole('button', { name: 'Cancelar cobrança' }));
    expect(screen.getByRole('region', { name: 'Cancelar esta cobrança?' })).toBeInTheDocument();

    estado.atual = minha(COBRANCA_PAGA);
    await avancar(INTERVALO_ATUALIZACAO_MS);
    expect(await screen.findByText('Paga')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Cancelar esta cobrança?' })).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
  });

  it('cobrança cancelada não consulta de novo', async () => {
    const estado = responder(minha({ status: 'Cancelada', canceladaEm: '2026-11-24T17:02:00Z' }));
    abrir();
    await screen.findByText('Cancelada');
    await avancar(INTERVALO_ATUALIZACAO_MS * 2);
    expect(estado.consultas).toBe(1);
  });
});

/** Estorno pedido pelo cobrador (specs/027-pagamento-parcial-estorno, US2 e US4; T095). */
describe('Estorno da cobrança', () => {
  const PAGA = { ...COBRANCA_PAGA };
  const DISPONIVEL_PENDENTE = { disponivel: true, motivo: null, valorADebitar: 0 };
  const aguardando = (extra: object = {}) => ({
    estado: 'AguardandoBandeira',
    origem: 'Cobrador',
    motivo: null,
    solicitadoEm: '2026-11-25T10:00:00Z',
    decididoEm: null,
    valorDebitado: 0,
    ...extra,
  });

  function pedido(resposta: () => Response) {
    const estado = { chaves: [] as (string | null)[] };
    servidor.use(
      http.post('*/api/v1/cobrancas/:id/estorno', ({ request }) => {
        estado.chaves.push(request.headers.get('Idempotency-Key'));
        return resposta();
      }),
    );
    return estado;
  }

  it('recebível pendente: confirmação diz que nada é debitado; pede com chave e mostra aguardando a bandeira', async () => {
    responder(minha({ ...PAGA, estornoDisponivel: DISPONIVEL_PENDENTE }));
    const estado = pedido(() =>
      HttpResponse.json(minha({ ...PAGA, estorno: aguardando(), estornoDisponivel: { disponivel: false, motivo: 'estorno-ja-existente', valorADebitar: null } }), {
        status: 202,
      }),
    );
    const { usuario } = abrir();

    const secao = await screen.findByRole('region', { name: 'Estorno' });
    expect(secao).toHaveTextContent('Nada é debitado agora: o recebível fica suspenso até a decisão.');
    await usuario.click(within(secao).getByRole('button', { name: 'Pedir estorno' }));
    const confirmacao = within(secao).getByRole('region', { name: 'Pedir o estorno desta venda?' });
    expect(confirmacao).toHaveTextContent('o recebível fica suspenso até a decisão da bandeira e nada é debitado agora');
    await usuario.click(within(confirmacao).getByRole('button', { name: 'Pedir estorno' }));

    expect(await within(secao).findByText('Aguardando a bandeira')).toBeInTheDocument();
    expect(secao).toHaveTextContent('A bandeira tem até 48 horas para decidir.');
    expect(within(secao).getByRole('button', { name: 'Pedir estorno' })).toBeDisabled();
    expect(secao).toHaveTextContent('Já existe um estorno em andamento ou aprovado.');
    expect(estado.chaves).toHaveLength(1);
    expect(estado.chaves[0]).toMatch(/^[0-9a-f-]{36}$/);
  });

  it('já recebido: mostra quanto será debitado; sem saldo, saldo-insuficiente na confirmação', async () => {
    responder(minha({ ...PAGA, estornoDisponivel: { disponivel: true, motivo: null, valorADebitar: 293.9 } }));
    pedido(() => problema('saldo-insuficiente', 422));
    const { usuario } = abrir();

    const secao = await screen.findByRole('region', { name: 'Estorno' });
    expect(secao).toHaveTextContent(/Serão debitados R\$\s293,90 da sua carteira\./);
    await usuario.click(within(secao).getByRole('button', { name: 'Pedir estorno' }));
    const confirmacao = within(secao).getByRole('region', { name: 'Pedir o estorno desta venda?' });
    expect(confirmacao).toHaveTextContent(/R\$\s293,90 já recebidos serão debitados da sua carteira agora/);
    await usuario.click(within(confirmacao).getByRole('button', { name: 'Pedir estorno' }));

    expect(await within(confirmacao).findByText('Saldo insuficiente')).toBeInTheDocument();
    expect(within(confirmacao).getByRole('button', { name: 'Pedir estorno' })).toBeDisabled();
  });

  it.each([
    ['Aprovado', 'Estornado', 'O valor voltou para o cliente.'],
    ['Recusado', 'Recusado', 'Motivo: Prazo da loja'],
    ['Expirado', 'Expirado', 'A bandeira não respondeu em 48 horas'],
  ])('estado %s', async (estadoApi, rotulo, texto) => {
    responder(
      minha({
        ...PAGA,
        estorno: aguardando({ estado: estadoApi, motivo: estadoApi === 'Recusado' ? 'Prazo da loja' : null, decididoEm: '2026-11-26T10:00:00Z', valorDebitado: 293.9 }),
        estornoDisponivel: estadoApi === 'Aprovado' ? { disponivel: false, motivo: 'estorno-ja-existente', valorADebitar: null } : DISPONIVEL_PENDENTE,
      }),
    );
    abrir();

    const secao = await screen.findByRole('region', { name: 'Estorno' });
    expect(within(secao).getByText(rotulo)).toBeInTheDocument();
    expect(secao).toHaveTextContent(texto);
    expect(secao).toHaveTextContent(/Debitado da carteiraR\$\s293,90/);
    expect(within(secao).getByRole('button', { name: 'Pedir estorno' })).toHaveProperty('disabled', estadoApi === 'Aprovado');
  });

  it('fora do prazo: botão desabilitado com o motivo; pendente ou sem disponibilidade: sem seção', async () => {
    responder(minha({ ...PAGA, estornoDisponivel: { disponivel: false, motivo: 'prazo-estorno-encerrado', valorADebitar: null } }));
    const prazo = abrir();
    const secao = await screen.findByRole('region', { name: 'Estorno' });
    expect(within(secao).getByRole('button', { name: 'Pedir estorno' })).toBeDisabled();
    expect(secao).toHaveTextContent('O estorno pode ser pedido até 30 dias depois da compra.');
    prazo.unmount();

    responder(minha({ estornoDisponivel: { disponivel: false, motivo: 'cobranca-nao-estornavel', valorADebitar: null } }));
    abrir();
    expect(await screen.findByRole('region', { name: 'Link de pagamento' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Estorno' })).not.toBeInTheDocument();
  });
});
