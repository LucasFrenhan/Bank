-- Origem: specs/030-cobrancas-recebidas (FR-005; research R9). Executado na migration CobrancasRecebidas, depois de
-- criada a coluna e antes das restrições. As cobranças direcionadas pendentes, que não tinham prazo, passam a valer 7
-- dias contados da implantação, no calendário de Brasília. As já encerradas e as por link ficam sem prazo.

UPDATE cobrancas.cobrancas
SET valida_ate = (now() AT TIME ZONE 'America/Sao_Paulo')::date + 7
WHERE destinatario_usuario_id IS NOT NULL
  AND status = 'Pendente';
