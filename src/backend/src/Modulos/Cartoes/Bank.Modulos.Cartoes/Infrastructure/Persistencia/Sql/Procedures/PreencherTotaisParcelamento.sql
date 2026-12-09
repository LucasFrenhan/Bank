-- Origem: specs/026-parcelamento-compras (research R11; data-model §3 e §4). Executado pela migration Parcelamento de
-- Cartões, depois de criar a coluna total (nula) e antes de torná-la obrigatória.
-- Compras e autorizações anteriores ao parcelamento são à vista e sem juros: o total no cartão é o próprio valor.
-- As duas tabelas são imutáveis (ProtegerRegistrosDeCartao.sql): o trigger fica desligado só durante o preenchimento,
-- dentro da transação da migration, e volta antes do fim dela.

ALTER TABLE cartoes.compras_cartao DISABLE TRIGGER tg_compras_cartao_imutavel;
UPDATE cartoes.compras_cartao SET total = valor WHERE total IS NULL;
ALTER TABLE cartoes.compras_cartao ENABLE TRIGGER tg_compras_cartao_imutavel;

ALTER TABLE cartoes.autorizacoes_cartao DISABLE TRIGGER tg_autorizacoes_cartao_imutavel;
UPDATE cartoes.autorizacoes_cartao SET total = valor WHERE total IS NULL;
ALTER TABLE cartoes.autorizacoes_cartao ENABLE TRIGGER tg_autorizacoes_cartao_imutavel;
