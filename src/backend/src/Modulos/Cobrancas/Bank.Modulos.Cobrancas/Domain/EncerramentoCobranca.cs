using Bank.Modulos.Cobrancas.Contratos;
using Bank.Modulos.Identidade.Contratos;
using Bank.SharedKernel;

namespace Bank.Modulos.Cobrancas.Domain;

/// <summary>
/// Fato do encerramento de uma cobrança sem pagamento (specs/030-cobrancas-recebidas, data-model §2), para a saída de
/// eventos. Gerado pela própria mudança de situação, portanto no máximo uma vez por cobrança.
/// </summary>
internal abstract record EncerramentoCobranca(EventoId EventoId, CobrancaId CobrancaId, UsuarioId LojistaUsuarioId, decimal Valor, DateTimeOffset OcorridoEm);
