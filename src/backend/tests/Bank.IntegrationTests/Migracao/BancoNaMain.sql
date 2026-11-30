-- Banco na versão da main imediatamente anterior à spec 024 (commit 1918b2e).
-- Origem: specs/024-remover-nucleo-antigo, research R9 (FR-020a).
-- NÃO EDITAR À MÃO: script congelado. Uma diferença de estrutura se corrige no código.
--
-- Gerado assim:
--   1. PostgreSQL 18 vazio; Bank.Api de 1918b2e em ASPNETCORE_ENVIRONMENT=Testing,
--      que aplica as migrations na inicialização (sem cadastros, sem lançamentos de abertura).
--   2. pg_dump --no-owner --no-privileges --inserts --schema=public --schema=identidade
--      --schema=contas --schema=transferencias --schema=cartoes --schema=cobrancas --schema=notificacoes
--   3. Removidos \restrict/\unrestrict, o set_config do search_path e o CREATE SCHEMA public,
--      que o Npgsql não executa ou que já existem num banco novo.
--   4. Conferido: aplicado pelo Npgsql num banco vazio e despejado de novo, dá o mesmo dump,
--      exceto o texto de 13 CHECK com IN (...), que o PostgreSQL reescreve de forma equivalente
--      (ANY ((ARRAY[...])::text[]) vira ANY (ARRAY[(...)::text, ...])). A comparação de estrutura
--      de MigracaoBancoTests normaliza essa forma.

--
-- PostgreSQL database dump
--


-- Dumped from database version 18.7 (Debian 18.7-1.pgdg13+5)
-- Dumped by pg_dump version 18.7 (Debian 18.7-1.pgdg13+5)

SET statement_timeout = 0;
SET lock_timeout = 0;
SET idle_in_transaction_session_timeout = 0;
SET transaction_timeout = 0;
SET client_encoding = 'UTF8';
SET standard_conforming_strings = on;
SET check_function_bodies = false;
SET xmloption = content;
SET client_min_messages = warning;
SET row_security = off;

--
-- Name: cartoes; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA cartoes;


--
-- Name: cobrancas; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA cobrancas;


--
-- Name: contas; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA contas;


--
-- Name: identidade; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA identidade;


--
-- Name: notificacoes; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA notificacoes;


--
-- Name: public; Type: SCHEMA; Schema: -; Owner: -
--



--
-- Name: SCHEMA public; Type: COMMENT; Schema: -; Owner: -
--

COMMENT ON SCHEMA public IS 'standard public schema';


--
-- Name: transferencias; Type: SCHEMA; Schema: -; Owner: -
--

CREATE SCHEMA transferencias;


--
-- Name: impedir_alteracao_de_registro_de_cartao(); Type: FUNCTION; Schema: cartoes; Owner: -
--

CREATE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;


--
-- Name: calcular_digito_conta(text, text); Type: FUNCTION; Schema: contas; Owner: -
--

CREATE FUNCTION contas.calcular_digito_conta(agencia text, numero text) RETURNS character
    LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
    AS $$
    SELECT (((10 - (sum(
               CASE
                   WHEN posicao % 2 = 1 THEN
                       CASE WHEN digito * 2 > 9 THEN digito * 2 - 9 ELSE digito * 2 END
                   ELSE digito
               END) % 10)) % 10))::text::char(1)
    FROM (
        SELECT substr(agencia || numero, length(agencia || numero) - posicao + 1, 1)::int AS digito,
               posicao
        FROM generate_series(1, length(agencia || numero)) AS posicao
    ) AS digitos
$$;


--
-- Name: impedir_alteracao_de_lancamento(); Type: FUNCTION; Schema: contas; Owner: -
--

CREATE FUNCTION contas.impedir_alteracao_de_lancamento() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;


--
-- Name: impedir_alteracao_de_registro_imutavel(); Type: FUNCTION; Schema: public; Owner: -
--

CREATE FUNCTION public.impedir_alteracao_de_registro_imutavel() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;


--
-- Name: impedir_alteracao_de_transferencia(); Type: FUNCTION; Schema: transferencias; Owner: -
--

CREATE FUNCTION transferencias.impedir_alteracao_de_transferencia() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    RAISE EXCEPTION 'Registro imutável: % em % não é permitido.', TG_OP, TG_TABLE_NAME
        USING ERRCODE = 'restrict_violation';
END;
$$;


SET default_tablespace = '';

SET default_table_access_method = heap;

--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: autorizacoes_cartao; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.autorizacoes_cartao (
    id uuid NOT NULL,
    cobranca_id uuid NOT NULL,
    pagador_usuario_id uuid NOT NULL,
    cartao_id uuid,
    codigo_bandeira character(3),
    ultimos_digitos character(4) NOT NULL,
    valor numeric(18,2) NOT NULL,
    resultado character varying(10) NOT NULL,
    motivo character varying(30),
    codigo_autorizacao character varying(6),
    chave_idempotencia uuid NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_autorizacoes_cartao_motivo CHECK (((motivo)::text = ANY ((ARRAY['CartaoNaoAutorizado'::character varying, 'FaturaVencida'::character varying, 'LimiteInsuficiente'::character varying])::text[]))),
    CONSTRAINT ck_autorizacoes_cartao_resultado CHECK (((resultado)::text = ANY ((ARRAY['Aprovada'::character varying, 'Recusada'::character varying])::text[]))),
    CONSTRAINT ck_autorizacoes_cartao_resultado_coerente CHECK (((((resultado)::text = 'Aprovada'::text) = (codigo_autorizacao IS NOT NULL)) AND (((resultado)::text = 'Aprovada'::text) = (motivo IS NULL)) AND (((resultado)::text = 'Recusada'::text) OR ((cartao_id IS NOT NULL) AND (codigo_bandeira IS NOT NULL))))),
    CONSTRAINT ck_autorizacoes_cartao_ultimos_digitos CHECK ((ultimos_digitos ~ '^[0-9]{4}$'::text)),
    CONSTRAINT ck_autorizacoes_cartao_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Name: bandeiras; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.bandeiras (
    codigo character(3) NOT NULL,
    nome character varying(30) NOT NULL
);


--
-- Name: cartoes; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.cartoes (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    codigo_bandeira character(3) NOT NULL,
    nome_impresso character varying(150) NOT NULL,
    ultimos_digitos character(4) NOT NULL,
    validade_ano integer NOT NULL,
    validade_mes integer NOT NULL,
    variacao integer NOT NULL,
    impressao_digital character varying(44) NOT NULL,
    limite_total numeric(18,2) NOT NULL,
    limite_utilizado numeric(18,2) NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_cartoes_limite CHECK (((limite_total > (0)::numeric) AND ((limite_utilizado >= (0)::numeric) AND (limite_utilizado <= limite_total)))),
    CONSTRAINT ck_cartoes_ultimos_digitos CHECK ((ultimos_digitos ~ '^[0-9]{4}$'::text)),
    CONSTRAINT ck_cartoes_validade CHECK (((validade_mes >= 1) AND (validade_mes <= 12))),
    CONSTRAINT ck_cartoes_variacao CHECK (((variacao >= 0) AND (variacao <= 4)))
);


--
-- Name: compras_cartao; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.compras_cartao (
    id uuid NOT NULL,
    cartao_id uuid NOT NULL,
    cobranca_id uuid NOT NULL,
    autorizacao_id uuid NOT NULL,
    fatura_id uuid NOT NULL,
    estabelecimento character varying(150) NOT NULL,
    descricao character varying(200) NOT NULL,
    valor numeric(18,2) NOT NULL,
    data_compra date NOT NULL,
    autorizada_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_compras_cartao_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Name: faturas; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.faturas (
    id uuid NOT NULL,
    cartao_id uuid NOT NULL,
    competencia date NOT NULL,
    inicio date NOT NULL,
    fechamento date NOT NULL,
    vencimento date NOT NULL,
    total numeric(18,2) NOT NULL,
    liberada_em timestamp with time zone,
    paga_em timestamp with time zone,
    taxa_juros_mensal numeric(5,2),
    dias_atraso integer,
    juros numeric(18,2),
    valor_pago numeric(18,2),
    chave_idempotencia uuid,
    CONSTRAINT ck_faturas_datas CHECK (((inicio < fechamento) AND (fechamento < vencimento) AND (EXTRACT(day FROM competencia) = (1)::numeric))),
    CONSTRAINT ck_faturas_pagamento_coerente CHECK (((num_nonnulls(paga_em, taxa_juros_mensal, dias_atraso, juros, valor_pago, chave_idempotencia) = ANY (ARRAY[0, 6])) AND ((paga_em IS NULL) OR ((liberada_em IS NOT NULL) AND (dias_atraso >= 0) AND (juros >= (0)::numeric) AND (valor_pago = (total + juros)))))),
    CONSTRAINT ck_faturas_total CHECK ((total >= (0)::numeric))
);


--
-- Name: lancamentos_fatura; Type: TABLE; Schema: cartoes; Owner: -
--

CREATE TABLE cartoes.lancamentos_fatura (
    id uuid NOT NULL,
    fatura_id uuid NOT NULL,
    compra_id uuid NOT NULL,
    estabelecimento character varying(150) NOT NULL,
    descricao character varying(200) NOT NULL,
    valor numeric(18,2) NOT NULL,
    data_compra date NOT NULL,
    lancado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_lancamentos_fatura_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: cobrancas; Owner: -
--

CREATE TABLE cobrancas."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: cobrancas; Type: TABLE; Schema: cobrancas; Owner: -
--

CREATE TABLE cobrancas.cobrancas (
    id uuid NOT NULL,
    lojista_usuario_id uuid NOT NULL,
    carteira_destino_id uuid NOT NULL,
    valor numeric(18,2) NOT NULL,
    descricao character varying(200) NOT NULL,
    status character varying(20) NOT NULL,
    pagador_usuario_id uuid,
    codigo_bandeira character(3),
    ultimos_digitos_cartao character(4),
    codigo_autorizacao character varying(6),
    paga_em timestamp with time zone,
    ultima_recusa_motivo character varying(30),
    ultima_recusa_em timestamp with time zone,
    criado_em timestamp with time zone NOT NULL,
    cancelada_em timestamp with time zone,
    codigo character(8) NOT NULL,
    CONSTRAINT ck_cobrancas_cancelada_coerente CHECK ((((status)::text = 'Cancelada'::text) = (cancelada_em IS NOT NULL))),
    CONSTRAINT ck_cobrancas_codigo CHECK ((codigo ~ '^[2-9A-HJKMNP-TV-Z]{8}$'::text)),
    CONSTRAINT ck_cobrancas_paga_coerente CHECK ((num_nonnulls(pagador_usuario_id, codigo_bandeira, ultimos_digitos_cartao, codigo_autorizacao, paga_em) =
CASE status
    WHEN 'Paga'::text THEN 5
    ELSE 0
END)),
    CONSTRAINT ck_cobrancas_recusa_coerente CHECK (((ultima_recusa_motivo IS NULL) = (ultima_recusa_em IS NULL))),
    CONSTRAINT ck_cobrancas_recusa_motivo CHECK (((ultima_recusa_motivo)::text = ANY ((ARRAY['CartaoNaoAutorizado'::character varying, 'FaturaVencida'::character varying, 'LimiteInsuficiente'::character varying])::text[]))),
    CONSTRAINT ck_cobrancas_status CHECK (((status)::text = ANY ((ARRAY['Pendente'::character varying, 'Paga'::character varying, 'Cancelada'::character varying])::text[]))),
    CONSTRAINT ck_cobrancas_ultimos_digitos CHECK ((ultimos_digitos_cartao ~ '^[0-9]{4}$'::text)),
    CONSTRAINT ck_cobrancas_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Name: recebiveis; Type: TABLE; Schema: cobrancas; Owner: -
--

CREATE TABLE cobrancas.recebiveis (
    id uuid NOT NULL,
    cobranca_id uuid NOT NULL,
    lojista_usuario_id uuid NOT NULL,
    carteira_id uuid NOT NULL,
    valor_bruto numeric(18,2) NOT NULL,
    taxa numeric(18,2) NOT NULL,
    valor_liquido numeric(18,2) NOT NULL,
    data_prevista date NOT NULL,
    situacao character varying(20) NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    recebido_em timestamp with time zone,
    chave_idempotencia uuid,
    CONSTRAINT ck_recebiveis_situacao CHECK (((situacao)::text = ANY ((ARRAY['Pendente'::character varying, 'Liquidado'::character varying, 'Antecipado'::character varying])::text[]))),
    CONSTRAINT ck_recebiveis_situacao_coerente CHECK (((((situacao)::text = 'Pendente'::text) = (recebido_em IS NULL)) AND (((situacao)::text = 'Antecipado'::text) = (chave_idempotencia IS NOT NULL)) AND (((situacao)::text = 'Antecipado'::text) OR (taxa = (0)::numeric)))),
    CONSTRAINT ck_recebiveis_valores CHECK (((valor_bruto > (0)::numeric) AND (taxa >= (0)::numeric) AND (valor_liquido > (0)::numeric) AND (valor_liquido = (valor_bruto - taxa))))
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: contas; Owner: -
--

CREATE TABLE contas."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: bancos; Type: TABLE; Schema: contas; Owner: -
--

CREATE TABLE contas.bancos (
    codigo character(3) NOT NULL,
    nome character varying(60) NOT NULL
);


--
-- Name: carteiras; Type: TABLE; Schema: contas; Owner: -
--

CREATE TABLE contas.carteiras (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    saldo numeric(18,2) NOT NULL,
    moeda character(3) DEFAULT 'BRL'::bpchar NOT NULL,
    atualizado_em timestamp with time zone NOT NULL,
    codigo_banco character(3) NOT NULL,
    agencia character(4) NOT NULL,
    numero_conta character(8) NOT NULL,
    digito_conta character(1) NOT NULL,
    tipo_conta_bancaria character varying(20) NOT NULL,
    CONSTRAINT ck_carteiras_codigo_banco CHECK ((codigo_banco = '001'::bpchar)),
    CONSTRAINT ck_carteiras_digito_conta CHECK ((digito_conta = contas.calcular_digito_conta((agencia)::text, (numero_conta)::text))),
    CONSTRAINT ck_carteiras_formato_conta CHECK (((agencia ~ '^[0-9]{4}$'::text) AND (numero_conta ~ '^[0-9]{8}$'::text) AND (digito_conta ~ '^[0-9]$'::text))),
    CONSTRAINT ck_carteiras_moeda CHECK ((moeda = 'BRL'::bpchar)),
    CONSTRAINT ck_carteiras_saldo_nao_negativo CHECK ((saldo >= (0)::numeric)),
    CONSTRAINT ck_carteiras_tipo_conta_bancaria CHECK (((tipo_conta_bancaria)::text = ANY ((ARRAY['conta_corrente'::character varying, 'conta_poupanca'::character varying])::text[])))
);


--
-- Name: contas_externas; Type: TABLE; Schema: contas; Owner: -
--

CREATE TABLE contas.contas_externas (
    id uuid NOT NULL,
    codigo_banco character(3) NOT NULL,
    agencia character(4) NOT NULL,
    numero_conta character(8) NOT NULL,
    digito_conta character(1) NOT NULL,
    tipo_conta_bancaria character varying(20) NOT NULL,
    titular_nome character varying(150) NOT NULL,
    titular_documento character varying(14) NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_contas_externas_codigo_banco CHECK ((codigo_banco <> '001'::bpchar)),
    CONSTRAINT ck_contas_externas_digito_conta CHECK ((digito_conta = contas.calcular_digito_conta((agencia)::text, (numero_conta)::text))),
    CONSTRAINT ck_contas_externas_formato_conta CHECK (((agencia ~ '^[0-9]{4}$'::text) AND (numero_conta ~ '^[0-9]{8}$'::text) AND (digito_conta ~ '^[0-9]$'::text))),
    CONSTRAINT ck_contas_externas_tipo_conta_bancaria CHECK (((tipo_conta_bancaria)::text = ANY ((ARRAY['conta_corrente'::character varying, 'conta_poupanca'::character varying])::text[]))),
    CONSTRAINT ck_contas_externas_titular_documento CHECK (((titular_documento)::text ~ '^([0-9]{11}|[0-9]{14})$'::text))
);


--
-- Name: lancamentos; Type: TABLE; Schema: contas; Owner: -
--

CREATE TABLE contas.lancamentos (
    id uuid NOT NULL,
    carteira_id uuid NOT NULL,
    tipo character varying(20) NOT NULL,
    direcao character varying(10) NOT NULL,
    valor numeric(18,2) NOT NULL,
    descricao character varying(200),
    criado_em timestamp with time zone NOT NULL,
    origem_id uuid,
    tipo_origem character varying(20),
    CONSTRAINT ck_lancamentos_direcao CHECK (((direcao)::text = ANY ((ARRAY['Entrada'::character varying, 'Saida'::character varying])::text[]))),
    CONSTRAINT ck_lancamentos_origem CHECK (((((tipo)::text = 'Abertura'::text) = (origem_id IS NULL)) AND ((tipo_origem IS NULL) = (origem_id IS NULL)) AND (((tipo)::text = 'Transferencia'::text) = (NOT ((tipo_origem)::text IS DISTINCT FROM 'Transferencia'::text))) AND (((tipo)::text = 'PagamentoFatura'::text) = (NOT ((tipo_origem)::text IS DISTINCT FROM 'Fatura'::text))) AND (((tipo)::text = ANY ((ARRAY['LiquidacaoRecebivel'::character varying, 'AntecipacaoRecebivel'::character varying])::text[])) = (NOT ((tipo_origem)::text IS DISTINCT FROM 'Recebivel'::text))))),
    CONSTRAINT ck_lancamentos_tipo CHECK (((tipo)::text = ANY ((ARRAY['Abertura'::character varying, 'Transferencia'::character varying, 'PagamentoFatura'::character varying, 'LiquidacaoRecebivel'::character varying, 'AntecipacaoRecebivel'::character varying])::text[]))),
    CONSTRAINT ck_lancamentos_tipo_origem CHECK (((tipo_origem IS NULL) OR ((tipo_origem)::text = ANY ((ARRAY['Transferencia'::character varying, 'Fatura'::character varying, 'Recebivel'::character varying])::text[])))),
    CONSTRAINT ck_lancamentos_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Name: seq_numero_conta_one_bank; Type: SEQUENCE; Schema: contas; Owner: -
--

CREATE SEQUENCE contas.seq_numero_conta_one_bank
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    MAXVALUE 99999999
    CACHE 1;


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: identidade; Owner: -
--

CREATE TABLE identidade."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: credenciais_renovacao; Type: TABLE; Schema: identidade; Owner: -
--

CREATE TABLE identidade.credenciais_renovacao (
    id uuid NOT NULL,
    sessao_id uuid NOT NULL,
    hash bytea NOT NULL,
    emitida_em timestamp with time zone NOT NULL,
    expira_em timestamp with time zone NOT NULL,
    rotacionada_em timestamp with time zone,
    substituta_id uuid,
    CONSTRAINT ck_credenciais_renovacao_hash CHECK ((octet_length(hash) = 32))
);


--
-- Name: sessoes; Type: TABLE; Schema: identidade; Owner: -
--

CREATE TABLE identidade.sessoes (
    id uuid NOT NULL,
    usuario_id uuid NOT NULL,
    iniciada_em timestamp with time zone NOT NULL,
    ultima_renovacao_em timestamp with time zone NOT NULL,
    expira_em timestamp with time zone NOT NULL,
    revogada_em timestamp with time zone,
    motivo_revogacao character varying(20),
    CONSTRAINT ck_sessoes_revogacao CHECK (((revogada_em IS NULL) = (motivo_revogacao IS NULL)))
);


--
-- Name: usuarios; Type: TABLE; Schema: identidade; Owner: -
--

CREATE TABLE identidade.usuarios (
    id uuid NOT NULL,
    nome_completo character varying(150) NOT NULL,
    email character varying(150) NOT NULL,
    documento character varying(14) NOT NULL,
    tipo_conta character varying(20) NOT NULL,
    senha_hash text NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_usuarios_tipo_conta CHECK (((tipo_conta)::text = ANY ((ARRAY['PessoaFisica'::character varying, 'PessoaJuridica'::character varying])::text[])))
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: notificacoes; Owner: -
--

CREATE TABLE notificacoes."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: notificacoes_auditoria; Type: TABLE; Schema: notificacoes; Owner: -
--

CREATE TABLE notificacoes.notificacoes_auditoria (
    id uuid NOT NULL,
    evento_id uuid NOT NULL,
    usuario_destino_id uuid NOT NULL,
    tipo character varying(30) NOT NULL,
    canal character varying(30) NOT NULL,
    mensagem character varying(500) NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_notificacoes_auditoria_canal CHECK (((canal)::text = 'simulado'::text)),
    CONSTRAINT ck_notificacoes_auditoria_tipo CHECK (((tipo)::text = ANY ((ARRAY['comprovante_envio'::character varying, 'aviso_credito'::character varying, 'comprovante_cobranca'::character varying, 'cobranca_paga'::character varying])::text[])))
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: eventos_processados; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.eventos_processados (
    evento_id uuid NOT NULL,
    nome_consumidor character varying(100) NOT NULL,
    processado_em timestamp with time zone NOT NULL
);


--
-- Name: outbox_eventos; Type: TABLE; Schema: public; Owner: -
--

CREATE TABLE public.outbox_eventos (
    id uuid NOT NULL,
    tipo character varying(100) NOT NULL,
    versao integer NOT NULL,
    payload jsonb NOT NULL,
    ocorrido_em timestamp with time zone NOT NULL,
    publicado_em timestamp with time zone,
    trace_parent character varying(55),
    trace_state character varying(512)
);


--
-- Name: __EFMigrationsHistory; Type: TABLE; Schema: transferencias; Owner: -
--

CREATE TABLE transferencias."__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL
);


--
-- Name: transferencias; Type: TABLE; Schema: transferencias; Owner: -
--

CREATE TABLE transferencias.transferencias (
    id uuid NOT NULL,
    chave_idempotencia uuid NOT NULL,
    carteira_origem_id uuid NOT NULL,
    carteira_destino_id uuid NOT NULL,
    valor numeric(18,2) NOT NULL,
    descricao character varying(200),
    status character varying(20) NOT NULL,
    criado_em timestamp with time zone NOT NULL,
    CONSTRAINT ck_transferencias_origem_diferente_destino CHECK ((carteira_origem_id <> carteira_destino_id)),
    CONSTRAINT ck_transferencias_status CHECK (((status)::text = 'Concluida'::text)),
    CONSTRAINT ck_transferencias_valor_positivo CHECK ((valor > (0)::numeric))
);


--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: cartoes; Owner: -
--

INSERT INTO cartoes."__EFMigrationsHistory" VALUES ('20261129174617_LinhaDeBase', '10.0.15');
INSERT INTO cartoes."__EFMigrationsHistory" VALUES ('20261129175413_MoverParaSchemaCartoes', '10.0.15');


--
-- Data for Name: autorizacoes_cartao; Type: TABLE DATA; Schema: cartoes; Owner: -
--



--
-- Data for Name: bandeiras; Type: TABLE DATA; Schema: cartoes; Owner: -
--

INSERT INTO cartoes.bandeiras VALUES ('001', 'Visa');
INSERT INTO cartoes.bandeiras VALUES ('002', 'Mastercard');


--
-- Data for Name: cartoes; Type: TABLE DATA; Schema: cartoes; Owner: -
--



--
-- Data for Name: compras_cartao; Type: TABLE DATA; Schema: cartoes; Owner: -
--



--
-- Data for Name: faturas; Type: TABLE DATA; Schema: cartoes; Owner: -
--



--
-- Data for Name: lancamentos_fatura; Type: TABLE DATA; Schema: cartoes; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: cobrancas; Owner: -
--

INSERT INTO cobrancas."__EFMigrationsHistory" VALUES ('20261129185621_LinhaDeBase', '10.0.15');
INSERT INTO cobrancas."__EFMigrationsHistory" VALUES ('20261129190607_MoverParaSchemaCobrancas', '10.0.15');


--
-- Data for Name: cobrancas; Type: TABLE DATA; Schema: cobrancas; Owner: -
--



--
-- Data for Name: recebiveis; Type: TABLE DATA; Schema: cobrancas; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: contas; Owner: -
--

INSERT INTO contas."__EFMigrationsHistory" VALUES ('20261129033410_LinhaDeBase', '10.0.15');
INSERT INTO contas."__EFMigrationsHistory" VALUES ('20261129051451_MoverParaSchemaContas', '10.0.15');


--
-- Data for Name: bancos; Type: TABLE DATA; Schema: contas; Owner: -
--

INSERT INTO contas.bancos VALUES ('001', 'One Bank');
INSERT INTO contas.bancos VALUES ('002', 'Banco Aurora');
INSERT INTO contas.bancos VALUES ('003', 'Banco Horizonte');
INSERT INTO contas.bancos VALUES ('004', 'Banco Atlântico');
INSERT INTO contas.bancos VALUES ('005', 'Banco Cerrado');


--
-- Data for Name: carteiras; Type: TABLE DATA; Schema: contas; Owner: -
--



--
-- Data for Name: contas_externas; Type: TABLE DATA; Schema: contas; Owner: -
--



--
-- Data for Name: lancamentos; Type: TABLE DATA; Schema: contas; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: identidade; Owner: -
--

INSERT INTO identidade."__EFMigrationsHistory" VALUES ('20261128205743_LinhaDeBase', '10.0.15');
INSERT INTO identidade."__EFMigrationsHistory" VALUES ('20261128211622_MoverParaSchemaIdentidade', '10.0.15');


--
-- Data for Name: credenciais_renovacao; Type: TABLE DATA; Schema: identidade; Owner: -
--



--
-- Data for Name: sessoes; Type: TABLE DATA; Schema: identidade; Owner: -
--



--
-- Data for Name: usuarios; Type: TABLE DATA; Schema: identidade; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: notificacoes; Owner: -
--

INSERT INTO notificacoes."__EFMigrationsHistory" VALUES ('20261130115249_LinhaDeBase', '10.0.15');
INSERT INTO notificacoes."__EFMigrationsHistory" VALUES ('20261130115915_MoverParaSchemaNotificacoes', '10.0.15');


--
-- Data for Name: notificacoes_auditoria; Type: TABLE DATA; Schema: notificacoes; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: public; Owner: -
--

INSERT INTO public."__EFMigrationsHistory" VALUES ('20261117163212_CriarUsuariosECarteiras', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261117215730_CriarTransferenciasLancamentosEOutbox', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261119004640_AdicionarIndiceTransferenciasOrigemCriadoEm', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261121233759_AdicionarMensageria', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261123141050_AdicionarNotificacoesAuditoria', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261123185853_AdicionarDadosBancariosCarteira', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261124200922_AdicionarCartoesCobrancasERecebiveis', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261124220931_AdicionarCodigoCobranca', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261127150739_AdicionarSessoes', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261128205710_RemoverDependenciasDeIdentidade', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129030555_AdicionarOrigemAosLancamentos', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129031346_DeixarDeExigirColunasAntigasDeOrigem', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129031637_RemoverColunasAntigasDeOrigem', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129033350_RemoverDependenciasDeContas', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129144148_RemoverTransferenciasDoNucleo', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129173254_RemoverFksDeCartoesParaCobrancas', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129174600_RemoverCartoesDoNucleo', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261129185616_RemoverCobrancasDoNucleo', '10.0.15');
INSERT INTO public."__EFMigrationsHistory" VALUES ('20261130115244_RemoverNotificacoesDoNucleo', '10.0.15');


--
-- Data for Name: eventos_processados; Type: TABLE DATA; Schema: public; Owner: -
--



--
-- Data for Name: outbox_eventos; Type: TABLE DATA; Schema: public; Owner: -
--



--
-- Data for Name: __EFMigrationsHistory; Type: TABLE DATA; Schema: transferencias; Owner: -
--

INSERT INTO transferencias."__EFMigrationsHistory" VALUES ('20261129144200_LinhaDeBase', '10.0.15');
INSERT INTO transferencias."__EFMigrationsHistory" VALUES ('20261129144940_MoverParaSchemaTransferencias', '10.0.15');


--
-- Data for Name: transferencias; Type: TABLE DATA; Schema: transferencias; Owner: -
--



--
-- Name: seq_numero_conta_one_bank; Type: SEQUENCE SET; Schema: contas; Owner: -
--

SELECT pg_catalog.setval('contas.seq_numero_conta_one_bank', 1, false);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: autorizacoes_cartao pk_autorizacoes_cartao; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.autorizacoes_cartao
    ADD CONSTRAINT pk_autorizacoes_cartao PRIMARY KEY (id);


--
-- Name: bandeiras pk_bandeiras; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.bandeiras
    ADD CONSTRAINT pk_bandeiras PRIMARY KEY (codigo);


--
-- Name: cartoes pk_cartoes; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.cartoes
    ADD CONSTRAINT pk_cartoes PRIMARY KEY (id);


--
-- Name: compras_cartao pk_compras_cartao; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.compras_cartao
    ADD CONSTRAINT pk_compras_cartao PRIMARY KEY (id);


--
-- Name: faturas pk_faturas; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.faturas
    ADD CONSTRAINT pk_faturas PRIMARY KEY (id);


--
-- Name: lancamentos_fatura pk_lancamentos_fatura; Type: CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.lancamentos_fatura
    ADD CONSTRAINT pk_lancamentos_fatura PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: cobrancas; Owner: -
--

ALTER TABLE ONLY cobrancas."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: cobrancas pk_cobrancas; Type: CONSTRAINT; Schema: cobrancas; Owner: -
--

ALTER TABLE ONLY cobrancas.cobrancas
    ADD CONSTRAINT pk_cobrancas PRIMARY KEY (id);


--
-- Name: recebiveis pk_recebiveis; Type: CONSTRAINT; Schema: cobrancas; Owner: -
--

ALTER TABLE ONLY cobrancas.recebiveis
    ADD CONSTRAINT pk_recebiveis PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: bancos pk_bancos; Type: CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.bancos
    ADD CONSTRAINT pk_bancos PRIMARY KEY (codigo);


--
-- Name: carteiras pk_carteiras; Type: CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.carteiras
    ADD CONSTRAINT pk_carteiras PRIMARY KEY (id);


--
-- Name: contas_externas pk_contas_externas; Type: CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.contas_externas
    ADD CONSTRAINT pk_contas_externas PRIMARY KEY (id);


--
-- Name: lancamentos pk_lancamentos; Type: CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.lancamentos
    ADD CONSTRAINT pk_lancamentos PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: credenciais_renovacao pk_credenciais_renovacao; Type: CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade.credenciais_renovacao
    ADD CONSTRAINT pk_credenciais_renovacao PRIMARY KEY (id);


--
-- Name: sessoes pk_sessoes; Type: CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade.sessoes
    ADD CONSTRAINT pk_sessoes PRIMARY KEY (id);


--
-- Name: usuarios pk_usuarios; Type: CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade.usuarios
    ADD CONSTRAINT pk_usuarios PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: notificacoes; Owner: -
--

ALTER TABLE ONLY notificacoes."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: notificacoes_auditoria pk_notificacoes_auditoria; Type: CONSTRAINT; Schema: notificacoes; Owner: -
--

ALTER TABLE ONLY notificacoes.notificacoes_auditoria
    ADD CONSTRAINT pk_notificacoes_auditoria PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: eventos_processados pk_eventos_processados; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.eventos_processados
    ADD CONSTRAINT pk_eventos_processados PRIMARY KEY (evento_id, nome_consumidor);


--
-- Name: outbox_eventos pk_outbox_eventos; Type: CONSTRAINT; Schema: public; Owner: -
--

ALTER TABLE ONLY public.outbox_eventos
    ADD CONSTRAINT pk_outbox_eventos PRIMARY KEY (id);


--
-- Name: __EFMigrationsHistory PK___EFMigrationsHistory; Type: CONSTRAINT; Schema: transferencias; Owner: -
--

ALTER TABLE ONLY transferencias."__EFMigrationsHistory"
    ADD CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId");


--
-- Name: transferencias pk_transferencias; Type: CONSTRAINT; Schema: transferencias; Owner: -
--

ALTER TABLE ONLY transferencias.transferencias
    ADD CONSTRAINT pk_transferencias PRIMARY KEY (id);


--
-- Name: ix_autorizacoes_cartao_cartao_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_autorizacoes_cartao_cartao_id ON cartoes.autorizacoes_cartao USING btree (cartao_id);


--
-- Name: ix_autorizacoes_cartao_codigo_bandeira; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_autorizacoes_cartao_codigo_bandeira ON cartoes.autorizacoes_cartao USING btree (codigo_bandeira);


--
-- Name: ix_cartoes_codigo_bandeira; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_cartoes_codigo_bandeira ON cartoes.cartoes USING btree (codigo_bandeira);


--
-- Name: ix_compras_cartao_cartao_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_compras_cartao_cartao_id ON cartoes.compras_cartao USING btree (cartao_id);


--
-- Name: ix_compras_cartao_fatura_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_compras_cartao_fatura_id ON cartoes.compras_cartao USING btree (fatura_id);


--
-- Name: ix_faturas_em_aberto; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_faturas_em_aberto ON cartoes.faturas USING btree (cartao_id, vencimento) WHERE ((liberada_em IS NOT NULL) AND (paga_em IS NULL));


--
-- Name: ix_faturas_nao_liberadas; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_faturas_nao_liberadas ON cartoes.faturas USING btree (fechamento) WHERE (liberada_em IS NULL);


--
-- Name: ix_lancamentos_fatura_fatura_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE INDEX ix_lancamentos_fatura_fatura_id ON cartoes.lancamentos_fatura USING btree (fatura_id);


--
-- Name: ux_autorizacoes_cartao_chave; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_autorizacoes_cartao_chave ON cartoes.autorizacoes_cartao USING btree (pagador_usuario_id, chave_idempotencia) WHERE ((resultado)::text = 'Aprovada'::text);


--
-- Name: ux_autorizacoes_cartao_cobranca_aprovada; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_autorizacoes_cartao_cobranca_aprovada ON cartoes.autorizacoes_cartao USING btree (cobranca_id) WHERE ((resultado)::text = 'Aprovada'::text);


--
-- Name: ux_cartoes_impressao_digital; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_cartoes_impressao_digital ON cartoes.cartoes USING btree (impressao_digital);


--
-- Name: ux_cartoes_usuario_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_cartoes_usuario_id ON cartoes.cartoes USING btree (usuario_id);


--
-- Name: ux_compras_cartao_autorizacao_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_compras_cartao_autorizacao_id ON cartoes.compras_cartao USING btree (autorizacao_id);


--
-- Name: ux_compras_cartao_cobranca_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_compras_cartao_cobranca_id ON cartoes.compras_cartao USING btree (cobranca_id);


--
-- Name: ux_faturas_cartao_competencia; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_faturas_cartao_competencia ON cartoes.faturas USING btree (cartao_id, competencia);


--
-- Name: ux_faturas_chave; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_faturas_chave ON cartoes.faturas USING btree (cartao_id, chave_idempotencia) WHERE (chave_idempotencia IS NOT NULL);


--
-- Name: ux_lancamentos_fatura_compra_id; Type: INDEX; Schema: cartoes; Owner: -
--

CREATE UNIQUE INDEX ux_lancamentos_fatura_compra_id ON cartoes.lancamentos_fatura USING btree (compra_id);


--
-- Name: ix_cobrancas_carteira_destino_id; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_cobrancas_carteira_destino_id ON cobrancas.cobrancas USING btree (carteira_destino_id);


--
-- Name: ix_cobrancas_codigo_bandeira; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_cobrancas_codigo_bandeira ON cobrancas.cobrancas USING btree (codigo_bandeira);


--
-- Name: ix_cobrancas_lojista; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_cobrancas_lojista ON cobrancas.cobrancas USING btree (lojista_usuario_id, criado_em DESC, id DESC);


--
-- Name: ix_cobrancas_pagador_usuario_id; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_cobrancas_pagador_usuario_id ON cobrancas.cobrancas USING btree (pagador_usuario_id);


--
-- Name: ix_recebiveis_carteira_id; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_recebiveis_carteira_id ON cobrancas.recebiveis USING btree (carteira_id);


--
-- Name: ix_recebiveis_devidos; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_recebiveis_devidos ON cobrancas.recebiveis USING btree (data_prevista) WHERE ((situacao)::text = 'Pendente'::text);


--
-- Name: ix_recebiveis_lojista; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE INDEX ix_recebiveis_lojista ON cobrancas.recebiveis USING btree (lojista_usuario_id, criado_em DESC, id DESC);


--
-- Name: ux_cobrancas_codigo; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE UNIQUE INDEX ux_cobrancas_codigo ON cobrancas.cobrancas USING btree (codigo);


--
-- Name: ux_recebiveis_chave; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE UNIQUE INDEX ux_recebiveis_chave ON cobrancas.recebiveis USING btree (lojista_usuario_id, chave_idempotencia) WHERE (chave_idempotencia IS NOT NULL);


--
-- Name: ux_recebiveis_cobranca_id; Type: INDEX; Schema: cobrancas; Owner: -
--

CREATE UNIQUE INDEX ux_recebiveis_cobranca_id ON cobrancas.recebiveis USING btree (cobranca_id);


--
-- Name: ix_lancamentos_extrato; Type: INDEX; Schema: contas; Owner: -
--

CREATE INDEX ix_lancamentos_extrato ON contas.lancamentos USING btree (carteira_id, criado_em DESC, id DESC);


--
-- Name: ux_carteiras_conta_bancaria; Type: INDEX; Schema: contas; Owner: -
--

CREATE UNIQUE INDEX ux_carteiras_conta_bancaria ON contas.carteiras USING btree (codigo_banco, agencia, numero_conta);


--
-- Name: ux_carteiras_usuario_id; Type: INDEX; Schema: contas; Owner: -
--

CREATE UNIQUE INDEX ux_carteiras_usuario_id ON contas.carteiras USING btree (usuario_id);


--
-- Name: ux_contas_externas_conta_bancaria; Type: INDEX; Schema: contas; Owner: -
--

CREATE UNIQUE INDEX ux_contas_externas_conta_bancaria ON contas.contas_externas USING btree (codigo_banco, agencia, numero_conta);


--
-- Name: ux_lancamentos_abertura_por_carteira; Type: INDEX; Schema: contas; Owner: -
--

CREATE UNIQUE INDEX ux_lancamentos_abertura_por_carteira ON contas.lancamentos USING btree (carteira_id) WHERE ((tipo)::text = 'Abertura'::text);


--
-- Name: ux_lancamentos_origem; Type: INDEX; Schema: contas; Owner: -
--

CREATE UNIQUE INDEX ux_lancamentos_origem ON contas.lancamentos USING btree (tipo_origem, origem_id, direcao) WHERE (origem_id IS NOT NULL);


--
-- Name: ix_sessoes_expira_em; Type: INDEX; Schema: identidade; Owner: -
--

CREATE INDEX ix_sessoes_expira_em ON identidade.sessoes USING btree (expira_em);


--
-- Name: ix_sessoes_revogada_em; Type: INDEX; Schema: identidade; Owner: -
--

CREATE INDEX ix_sessoes_revogada_em ON identidade.sessoes USING btree (revogada_em) WHERE (revogada_em IS NOT NULL);


--
-- Name: ix_sessoes_usuario_id; Type: INDEX; Schema: identidade; Owner: -
--

CREATE INDEX ix_sessoes_usuario_id ON identidade.sessoes USING btree (usuario_id);


--
-- Name: ux_credenciais_renovacao_ativa; Type: INDEX; Schema: identidade; Owner: -
--

CREATE UNIQUE INDEX ux_credenciais_renovacao_ativa ON identidade.credenciais_renovacao USING btree (sessao_id) WHERE (rotacionada_em IS NULL);


--
-- Name: ux_credenciais_renovacao_hash; Type: INDEX; Schema: identidade; Owner: -
--

CREATE UNIQUE INDEX ux_credenciais_renovacao_hash ON identidade.credenciais_renovacao USING btree (hash);


--
-- Name: ux_usuarios_documento; Type: INDEX; Schema: identidade; Owner: -
--

CREATE UNIQUE INDEX ux_usuarios_documento ON identidade.usuarios USING btree (documento);


--
-- Name: ux_usuarios_email; Type: INDEX; Schema: identidade; Owner: -
--

CREATE UNIQUE INDEX ux_usuarios_email ON identidade.usuarios USING btree (email);


--
-- Name: ix_notificacoes_auditoria_usuario_destino_id; Type: INDEX; Schema: notificacoes; Owner: -
--

CREATE INDEX ix_notificacoes_auditoria_usuario_destino_id ON notificacoes.notificacoes_auditoria USING btree (usuario_destino_id);


--
-- Name: ux_notificacoes_auditoria_evento_tipo; Type: INDEX; Schema: notificacoes; Owner: -
--

CREATE UNIQUE INDEX ux_notificacoes_auditoria_evento_tipo ON notificacoes.notificacoes_auditoria USING btree (evento_id, tipo);


--
-- Name: ix_outbox_eventos_pendentes; Type: INDEX; Schema: public; Owner: -
--

CREATE INDEX ix_outbox_eventos_pendentes ON public.outbox_eventos USING btree (ocorrido_em) WHERE (publicado_em IS NULL);


--
-- Name: ix_transferencias_carteira_destino_id; Type: INDEX; Schema: transferencias; Owner: -
--

CREATE INDEX ix_transferencias_carteira_destino_id ON transferencias.transferencias USING btree (carteira_destino_id);


--
-- Name: ix_transferencias_origem_criado_em; Type: INDEX; Schema: transferencias; Owner: -
--

CREATE INDEX ix_transferencias_origem_criado_em ON transferencias.transferencias USING btree (carteira_origem_id, criado_em);


--
-- Name: ux_transferencias_origem_chave; Type: INDEX; Schema: transferencias; Owner: -
--

CREATE UNIQUE INDEX ux_transferencias_origem_chave ON transferencias.transferencias USING btree (carteira_origem_id, chave_idempotencia);


--
-- Name: autorizacoes_cartao tg_autorizacoes_cartao_imutavel; Type: TRIGGER; Schema: cartoes; Owner: -
--

CREATE TRIGGER tg_autorizacoes_cartao_imutavel BEFORE DELETE OR UPDATE ON cartoes.autorizacoes_cartao FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();


--
-- Name: compras_cartao tg_compras_cartao_imutavel; Type: TRIGGER; Schema: cartoes; Owner: -
--

CREATE TRIGGER tg_compras_cartao_imutavel BEFORE DELETE OR UPDATE ON cartoes.compras_cartao FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();


--
-- Name: lancamentos_fatura tg_lancamentos_fatura_imutavel; Type: TRIGGER; Schema: cartoes; Owner: -
--

CREATE TRIGGER tg_lancamentos_fatura_imutavel BEFORE DELETE OR UPDATE ON cartoes.lancamentos_fatura FOR EACH ROW EXECUTE FUNCTION cartoes.impedir_alteracao_de_registro_de_cartao();


--
-- Name: lancamentos tg_lancamentos_imutavel; Type: TRIGGER; Schema: contas; Owner: -
--

CREATE TRIGGER tg_lancamentos_imutavel BEFORE DELETE OR UPDATE ON contas.lancamentos FOR EACH ROW EXECUTE FUNCTION contas.impedir_alteracao_de_lancamento();


--
-- Name: transferencias tg_transferencias_imutavel; Type: TRIGGER; Schema: transferencias; Owner: -
--

CREATE TRIGGER tg_transferencias_imutavel BEFORE DELETE OR UPDATE ON transferencias.transferencias FOR EACH ROW EXECUTE FUNCTION transferencias.impedir_alteracao_de_transferencia();


--
-- Name: autorizacoes_cartao fk_autorizacoes_cartao_bandeiras; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.autorizacoes_cartao
    ADD CONSTRAINT fk_autorizacoes_cartao_bandeiras FOREIGN KEY (codigo_bandeira) REFERENCES cartoes.bandeiras(codigo) ON DELETE RESTRICT;


--
-- Name: autorizacoes_cartao fk_autorizacoes_cartao_cartoes; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.autorizacoes_cartao
    ADD CONSTRAINT fk_autorizacoes_cartao_cartoes FOREIGN KEY (cartao_id) REFERENCES cartoes.cartoes(id) ON DELETE RESTRICT;


--
-- Name: cartoes fk_cartoes_bandeiras; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.cartoes
    ADD CONSTRAINT fk_cartoes_bandeiras FOREIGN KEY (codigo_bandeira) REFERENCES cartoes.bandeiras(codigo) ON DELETE RESTRICT;


--
-- Name: compras_cartao fk_compras_cartao_autorizacoes; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.compras_cartao
    ADD CONSTRAINT fk_compras_cartao_autorizacoes FOREIGN KEY (autorizacao_id) REFERENCES cartoes.autorizacoes_cartao(id) ON DELETE RESTRICT;


--
-- Name: compras_cartao fk_compras_cartao_cartoes; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.compras_cartao
    ADD CONSTRAINT fk_compras_cartao_cartoes FOREIGN KEY (cartao_id) REFERENCES cartoes.cartoes(id) ON DELETE RESTRICT;


--
-- Name: compras_cartao fk_compras_cartao_faturas; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.compras_cartao
    ADD CONSTRAINT fk_compras_cartao_faturas FOREIGN KEY (fatura_id) REFERENCES cartoes.faturas(id) ON DELETE RESTRICT;


--
-- Name: faturas fk_faturas_cartoes; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.faturas
    ADD CONSTRAINT fk_faturas_cartoes FOREIGN KEY (cartao_id) REFERENCES cartoes.cartoes(id) ON DELETE RESTRICT;


--
-- Name: lancamentos_fatura fk_lancamentos_fatura_compras; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.lancamentos_fatura
    ADD CONSTRAINT fk_lancamentos_fatura_compras FOREIGN KEY (compra_id) REFERENCES cartoes.compras_cartao(id) ON DELETE RESTRICT;


--
-- Name: lancamentos_fatura fk_lancamentos_fatura_faturas; Type: FK CONSTRAINT; Schema: cartoes; Owner: -
--

ALTER TABLE ONLY cartoes.lancamentos_fatura
    ADD CONSTRAINT fk_lancamentos_fatura_faturas FOREIGN KEY (fatura_id) REFERENCES cartoes.faturas(id) ON DELETE RESTRICT;


--
-- Name: recebiveis fk_recebiveis_cobrancas; Type: FK CONSTRAINT; Schema: cobrancas; Owner: -
--

ALTER TABLE ONLY cobrancas.recebiveis
    ADD CONSTRAINT fk_recebiveis_cobrancas FOREIGN KEY (cobranca_id) REFERENCES cobrancas.cobrancas(id) ON DELETE RESTRICT;


--
-- Name: carteiras fk_carteiras_bancos_codigo_banco; Type: FK CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.carteiras
    ADD CONSTRAINT fk_carteiras_bancos_codigo_banco FOREIGN KEY (codigo_banco) REFERENCES contas.bancos(codigo) ON DELETE RESTRICT;


--
-- Name: contas_externas fk_contas_externas_bancos_codigo_banco; Type: FK CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.contas_externas
    ADD CONSTRAINT fk_contas_externas_bancos_codigo_banco FOREIGN KEY (codigo_banco) REFERENCES contas.bancos(codigo) ON DELETE RESTRICT;


--
-- Name: lancamentos fk_lancamentos_carteiras; Type: FK CONSTRAINT; Schema: contas; Owner: -
--

ALTER TABLE ONLY contas.lancamentos
    ADD CONSTRAINT fk_lancamentos_carteiras FOREIGN KEY (carteira_id) REFERENCES contas.carteiras(id) ON DELETE RESTRICT;


--
-- Name: credenciais_renovacao fk_credenciais_renovacao_sessoes; Type: FK CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade.credenciais_renovacao
    ADD CONSTRAINT fk_credenciais_renovacao_sessoes FOREIGN KEY (sessao_id) REFERENCES identidade.sessoes(id) ON DELETE CASCADE;


--
-- Name: sessoes fk_sessoes_usuarios; Type: FK CONSTRAINT; Schema: identidade; Owner: -
--

ALTER TABLE ONLY identidade.sessoes
    ADD CONSTRAINT fk_sessoes_usuarios FOREIGN KEY (usuario_id) REFERENCES identidade.usuarios(id) ON DELETE CASCADE;


--
-- PostgreSQL database dump complete
--


