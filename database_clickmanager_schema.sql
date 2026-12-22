-- =============================================================================
--  CLICK MANAGER — SCRIPT COMPLETO DO BANCO DE DADOS
--  Projeto Integrado Multidisciplinar IV — UNIP Sorocaba — 2026
--  SGBD: PostgreSQL 16
--
--  Ordem de execução:
--    1. Tipos enumerados          6. Funções de apoio
--    2. Tabelas                   7. Procedimentos armazenados
--    3. Restrições de integridade 8. Gatilhos
--    4. Índices                   9. Visões
--    5. Tabela de auditoria      10. Carga inicial de demonstração
-- =============================================================================

-- Execute como superusuário apenas a criação do banco:
--   CREATE DATABASE clickmanager WITH ENCODING 'UTF8' LC_COLLATE 'pt_BR.UTF-8';
--   \c clickmanager

SET client_min_messages TO WARNING;

CREATE EXTENSION IF NOT EXISTS "pgcrypto";   -- gen_random_uuid()
CREATE EXTENSION IF NOT EXISTS "citext";     -- texto insensível a maiúsculas

-- =============================================================================
-- 1. TIPOS ENUMERADOS
-- =============================================================================

DROP TYPE IF EXISTS status_ensaio    CASCADE;
DROP TYPE IF EXISTS status_contrato  CASCADE;
DROP TYPE IF EXISTS status_pagamento CASCADE;
DROP TYPE IF EXISTS metodo_pagamento CASCADE;
DROP TYPE IF EXISTS status_cliente   CASCADE;
DROP TYPE IF EXISTS plano_assinatura CASCADE;

CREATE TYPE status_ensaio    AS ENUM ('agendado', 'confirmado', 'realizado',
                                      'entregue', 'cancelado');
CREATE TYPE status_contrato  AS ENUM ('pendente', 'assinado', 'cancelado');
CREATE TYPE status_pagamento AS ENUM ('pendente', 'parcial', 'pago', 'estornado');
CREATE TYPE metodo_pagamento AS ENUM ('pix', 'cartao_credito', 'cartao_debito',
                                      'dinheiro', 'transferencia', 'boleto');
CREATE TYPE status_cliente   AS ENUM ('ativo', 'inativo', 'arquivado');
CREATE TYPE plano_assinatura AS ENUM ('essencial', 'profissional', 'estudio');

-- =============================================================================
-- 2. TABELAS
-- =============================================================================

DROP TABLE IF EXISTS auditoria_eventos  CASCADE;
DROP TABLE IF EXISTS imagens_galeria    CASCADE;
DROP TABLE IF EXISTS imagens_portfolio  CASCADE;
DROP TABLE IF EXISTS pagamentos         CASCADE;
DROP TABLE IF EXISTS contratos          CASCADE;
DROP TABLE IF EXISTS ensaios            CASCADE;
DROP TABLE IF EXISTS disponibilidades   CASCADE;
DROP TABLE IF EXISTS clientes           CASCADE;
DROP TABLE IF EXISTS leads              CASCADE;
DROP TABLE IF EXISTS fotografos         CASCADE;

-- ---------------------------------------------------------------- fotografos
CREATE TABLE fotografos (
    id                    BIGINT GENERATED ALWAYS AS IDENTITY,
    nome                  VARCHAR(150)      NOT NULL,
    email                 CITEXT            NOT NULL,
    senha_hash            VARCHAR(255)      NOT NULL,
    telefone              VARCHAR(20),
    instagram             VARCHAR(100),
    bio                   TEXT,
    plano_ativo           plano_assinatura  NOT NULL DEFAULT 'essencial',
    expiracao_galeria_dias INTEGER          NOT NULL DEFAULT 30,
    token_reset_hash      VARCHAR(255),
    token_reset_expira_em TIMESTAMPTZ,
    criado_em             TIMESTAMPTZ       NOT NULL DEFAULT NOW(),
    atualizado_em         TIMESTAMPTZ       NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_fotografos            PRIMARY KEY (id),
    CONSTRAINT uq_fotografos_email      UNIQUE (email),
    CONSTRAINT ck_fotografos_email      CHECK (email ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$'),
    CONSTRAINT ck_fotografos_nome       CHECK (LENGTH(TRIM(nome)) >= 3),
    CONSTRAINT ck_fotografos_expiracao  CHECK (expiracao_galeria_dias BETWEEN 1 AND 365)
);

COMMENT ON TABLE  fotografos IS 'Usuário principal da plataforma; raiz do isolamento de dados.';
COMMENT ON COLUMN fotografos.senha_hash IS 'Resumo criptográfico BCrypt. Nunca armazenar senha em texto claro.';
COMMENT ON COLUMN fotografos.token_reset_hash IS 'Resumo do token de redefinição; o token em claro só existe no e-mail enviado.';

-- ------------------------------------------------------------------ clientes
CREATE TABLE clientes (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    fotografo_id  BIGINT          NOT NULL,
    nome          VARCHAR(150)    NOT NULL,
    email         CITEXT,
    telefone      VARCHAR(20),
    tipo_ensaio   VARCHAR(40),
    status        status_cliente  NOT NULL DEFAULT 'ativo',
    observacoes   TEXT,
    criado_em     TIMESTAMPTZ     NOT NULL DEFAULT NOW(),
    atualizado_em TIMESTAMPTZ     NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_clientes          PRIMARY KEY (id),
    CONSTRAINT fk_clientes_fotografo FOREIGN KEY (fotografo_id)
        REFERENCES fotografos (id) ON DELETE CASCADE,
    CONSTRAINT ck_clientes_nome     CHECK (LENGTH(TRIM(nome)) >= 2),
    CONSTRAINT uq_clientes_email_por_fotografo UNIQUE (fotografo_id, email)
);

COMMENT ON CONSTRAINT uq_clientes_email_por_fotografo ON clientes IS
    'O mesmo e-mail pode existir para fotógrafos diferentes, mas não duas vezes para o mesmo.';

-- ----------------------------------------------------------- disponibilidades
CREATE TABLE disponibilidades (
    id           BIGINT GENERATED ALWAYS AS IDENTITY,
    fotografo_id BIGINT    NOT NULL,
    dia_semana   SMALLINT  NOT NULL,
    hora_inicio  TIME      NOT NULL,
    hora_fim     TIME      NOT NULL,
    ativo        BOOLEAN   NOT NULL DEFAULT TRUE,

    CONSTRAINT pk_disponibilidades           PRIMARY KEY (id),
    CONSTRAINT fk_disponibilidades_fotografo FOREIGN KEY (fotografo_id)
        REFERENCES fotografos (id) ON DELETE CASCADE,
    CONSTRAINT ck_disponibilidades_dia       CHECK (dia_semana BETWEEN 0 AND 6),
    CONSTRAINT ck_disponibilidades_intervalo CHECK (hora_fim > hora_inicio)
);

-- ------------------------------------------------------------------- ensaios
CREATE TABLE ensaios (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    fotografo_id  BIGINT         NOT NULL,
    cliente_id    BIGINT         NOT NULL,
    titulo        VARCHAR(150)   NOT NULL,
    data_hora     TIMESTAMPTZ    NOT NULL,
    duracao_min   INTEGER        NOT NULL DEFAULT 120,
    local         VARCHAR(200),
    valor         NUMERIC(10,2)  NOT NULL,
    status        status_ensaio  NOT NULL DEFAULT 'agendado',
    observacoes   TEXT,
    motivo_cancel TEXT,
    criado_em     TIMESTAMPTZ    NOT NULL DEFAULT NOW(),
    atualizado_em TIMESTAMPTZ    NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_ensaios            PRIMARY KEY (id),
    CONSTRAINT fk_ensaios_fotografo  FOREIGN KEY (fotografo_id)
        REFERENCES fotografos (id) ON DELETE CASCADE,
    CONSTRAINT fk_ensaios_cliente    FOREIGN KEY (cliente_id)
        REFERENCES clientes (id) ON DELETE RESTRICT,
    CONSTRAINT ck_ensaios_valor      CHECK (valor >= 0),
    CONSTRAINT ck_ensaios_duracao    CHECK (duracao_min BETWEEN 15 AND 1440),
    CONSTRAINT ck_ensaios_cancelamento CHECK (
        status <> 'cancelado' OR motivo_cancel IS NOT NULL)
);

COMMENT ON CONSTRAINT ck_ensaios_cancelamento ON ensaios IS
    'Regra de negócio RN-05: todo cancelamento exige justificativa registrada.';
COMMENT ON CONSTRAINT fk_ensaios_cliente ON ensaios IS
    'RESTRICT impede apagar um cliente que possua histórico de ensaios.';

-- ----------------------------------------------------------------- contratos
CREATE TABLE contratos (
    id              BIGINT GENERATED ALWAYS AS IDENTITY,
    ensaio_id       BIGINT           NOT NULL,
    numero          VARCHAR(20)      NOT NULL,
    conteudo        TEXT,
    status          status_contrato  NOT NULL DEFAULT 'pendente',
    data_assinatura TIMESTAMPTZ,
    criado_em       TIMESTAMPTZ      NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_contratos          PRIMARY KEY (id),
    CONSTRAINT fk_contratos_ensaio   FOREIGN KEY (ensaio_id)
        REFERENCES ensaios (id) ON DELETE CASCADE,
    CONSTRAINT uq_contratos_numero   UNIQUE (numero),
    CONSTRAINT uq_contratos_ensaio   UNIQUE (ensaio_id),
    CONSTRAINT ck_contratos_assinatura CHECK (
        (status = 'assinado' AND data_assinatura IS NOT NULL) OR
        (status <> 'assinado' AND data_assinatura IS NULL))
);

COMMENT ON CONSTRAINT uq_contratos_ensaio ON contratos IS
    'Cardinalidade 1:1 — cada ensaio gera exatamente um contrato.';

-- ---------------------------------------------------------------- pagamentos
CREATE TABLE pagamentos (
    id             BIGINT GENERATED ALWAYS AS IDENTITY,
    ensaio_id      BIGINT            NOT NULL,
    valor          NUMERIC(10,2)     NOT NULL,
    metodo         metodo_pagamento  NOT NULL,
    status         status_pagamento  NOT NULL DEFAULT 'pendente',
    data_pagamento DATE,
    chave_idem     UUID              NOT NULL DEFAULT gen_random_uuid(),
    observacoes    TEXT,
    criado_em      TIMESTAMPTZ       NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_pagamentos        PRIMARY KEY (id),
    CONSTRAINT fk_pagamentos_ensaio FOREIGN KEY (ensaio_id)
        REFERENCES ensaios (id) ON DELETE CASCADE,
    CONSTRAINT uq_pagamentos_idem   UNIQUE (chave_idem),
    CONSTRAINT ck_pagamentos_valor  CHECK (valor > 0),
    CONSTRAINT ck_pagamentos_data   CHECK (
        (status = 'pago' AND data_pagamento IS NOT NULL) OR status <> 'pago')
);

COMMENT ON COLUMN pagamentos.chave_idem IS
    'Chave de idempotência enviada pelo aplicativo móvel; impede lançamento duplicado em reenvio da fila.';

-- ----------------------------------------------------------- imagens_galeria
CREATE TABLE imagens_galeria (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    ensaio_id     BIGINT        NOT NULL,
    nome_arquivo  VARCHAR(255)  NOT NULL,
    url           VARCHAR(500)  NOT NULL,
    ordem         INTEGER       NOT NULL DEFAULT 0,
    tamanho_bytes BIGINT,
    texto_alt     VARCHAR(300),
    criado_em     TIMESTAMPTZ   NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_imagens_galeria        PRIMARY KEY (id),
    CONSTRAINT fk_imagens_galeria_ensaio FOREIGN KEY (ensaio_id)
        REFERENCES ensaios (id) ON DELETE CASCADE,
    CONSTRAINT ck_imagens_galeria_ordem  CHECK (ordem >= 0),
    CONSTRAINT ck_imagens_galeria_tam    CHECK (tamanho_bytes IS NULL OR tamanho_bytes > 0)
);

COMMENT ON COLUMN imagens_galeria.texto_alt IS
    'Texto alternativo para leitores de tela — requisito de acessibilidade da Etapa 3.';

-- --------------------------------------------------------- imagens_portfolio
CREATE TABLE imagens_portfolio (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    fotografo_id  BIGINT        NOT NULL,
    nome_arquivo  VARCHAR(255)  NOT NULL,
    url           VARCHAR(500)  NOT NULL,
    ordem         INTEGER       NOT NULL DEFAULT 0,
    tamanho_bytes BIGINT,
    texto_alt     VARCHAR(300),
    criado_em     TIMESTAMPTZ   NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_imagens_portfolio           PRIMARY KEY (id),
    CONSTRAINT fk_imagens_portfolio_fotografo FOREIGN KEY (fotografo_id)
        REFERENCES fotografos (id) ON DELETE CASCADE,
    CONSTRAINT ck_imagens_portfolio_ordem     CHECK (ordem >= 0)
);

-- --------------------------------------------------------------------- leads
CREATE TABLE leads (
    id        BIGINT GENERATED ALWAYS AS IDENTITY,
    nome      VARCHAR(150)  NOT NULL,
    email     CITEXT        NOT NULL,
    telefone  VARCHAR(20),
    plano     plano_assinatura,
    mensagem  TEXT,
    convertido BOOLEAN      NOT NULL DEFAULT FALSE,
    criado_em TIMESTAMPTZ   NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_leads       PRIMARY KEY (id),
    CONSTRAINT ck_leads_email CHECK (email ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$')
);

COMMENT ON TABLE leads IS
    'Entidade isolada: alimenta a página pública de captação e não possui chave estrangeira.';

-- =============================================================================
-- 3. TABELA DE AUDITORIA
-- =============================================================================

CREATE TABLE auditoria_eventos (
    id            BIGINT GENERATED ALWAYS AS IDENTITY,
    tabela        VARCHAR(60)  NOT NULL,
    registro_id   BIGINT       NOT NULL,
    operacao      VARCHAR(10)  NOT NULL,
    usuario_banco VARCHAR(100) NOT NULL DEFAULT CURRENT_USER,
    dados_antes   JSONB,
    dados_depois  JSONB,
    ocorrido_em   TIMESTAMPTZ  NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_auditoria_eventos PRIMARY KEY (id),
    CONSTRAINT ck_auditoria_operacao CHECK (operacao IN ('INSERT', 'UPDATE', 'DELETE'))
);

COMMENT ON TABLE auditoria_eventos IS
    'Trilha de auditoria preenchida por gatilho. Nenhuma aplicação escreve diretamente nesta tabela.';

-- =============================================================================
-- 4. ÍNDICES
-- =============================================================================

-- Isolamento por fotógrafo: toda consulta filtra por esta coluna
CREATE INDEX ix_clientes_fotografo        ON clientes (fotografo_id);
CREATE INDEX ix_ensaios_fotografo         ON ensaios (fotografo_id);
CREATE INDEX ix_disponibilidades_fotografo ON disponibilidades (fotografo_id);
CREATE INDEX ix_imagens_portfolio_fotografo ON imagens_portfolio (fotografo_id);

-- Consultas de agenda: fotógrafo + janela de datas
CREATE INDEX ix_ensaios_agenda  ON ensaios (fotografo_id, data_hora)
    WHERE status <> 'cancelado';

-- Painel financeiro
CREATE INDEX ix_pagamentos_ensaio ON pagamentos (ensaio_id);
CREATE INDEX ix_pagamentos_status ON pagamentos (status, data_pagamento);

-- Galeria e contratos
CREATE INDEX ix_imagens_galeria_ensaio ON imagens_galeria (ensaio_id, ordem);
CREATE INDEX ix_contratos_status       ON contratos (status);

-- Auditoria: consulta por registro afetado
CREATE INDEX ix_auditoria_registro ON auditoria_eventos (tabela, registro_id, ocorrido_em DESC);

-- Busca textual por nome de cliente
CREATE INDEX ix_clientes_nome_busca ON clientes USING gin (to_tsvector('portuguese', nome));

-- =============================================================================
-- 5. FUNÇÕES DE APOIO
-- =============================================================================

-- ------------------------------------------------ atualiza carimbo de tempo
CREATE OR REPLACE FUNCTION fn_atualizar_timestamp()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.atualizado_em := NOW();
    RETURN NEW;
END;
$$;

COMMENT ON FUNCTION fn_atualizar_timestamp() IS
    'Mantém a coluna atualizado_em sem depender da aplicação, servindo também à sincronização do aplicativo móvel.';

-- ------------------------------------------- total já pago em um dado ensaio
CREATE OR REPLACE FUNCTION fn_total_pago(p_ensaio_id BIGINT)
RETURNS NUMERIC(10,2)
LANGUAGE plpgsql
STABLE
AS $$
DECLARE
    v_total NUMERIC(10,2);
BEGIN
    SELECT COALESCE(SUM(valor), 0)
      INTO v_total
      FROM pagamentos
     WHERE ensaio_id = p_ensaio_id
       AND status = 'pago';

    RETURN v_total;
END;
$$;

-- --------------------------------- situação financeira consolidada do ensaio
CREATE OR REPLACE FUNCTION fn_situacao_financeira(p_ensaio_id BIGINT)
RETURNS status_pagamento
LANGUAGE plpgsql
STABLE
AS $$
DECLARE
    v_valor NUMERIC(10,2);
    v_pago  NUMERIC(10,2);
BEGIN
    SELECT valor INTO v_valor FROM ensaios WHERE id = p_ensaio_id;

    IF v_valor IS NULL THEN
        RAISE EXCEPTION 'Ensaio % não encontrado', p_ensaio_id
            USING ERRCODE = 'no_data_found';
    END IF;

    v_pago := fn_total_pago(p_ensaio_id);

    IF v_pago = 0 THEN
        RETURN 'pendente';
    ELSIF v_pago < v_valor THEN
        RETURN 'parcial';
    ELSE
        RETURN 'pago';
    END IF;
END;
$$;

COMMENT ON FUNCTION fn_situacao_financeira(BIGINT) IS
    'Implementa a regra RN-01 no próprio banco, garantindo o mesmo resultado para a API web e o aplicativo móvel.';

-- ----------------------------- gera o próximo número sequencial de contrato
CREATE OR REPLACE FUNCTION fn_proximo_numero_contrato()
RETURNS VARCHAR(20)
LANGUAGE plpgsql
AS $$
DECLARE
    v_seq BIGINT;
BEGIN
    SELECT COALESCE(MAX(CAST(SUBSTRING(numero FROM 4) AS BIGINT)), 0) + 1
      INTO v_seq
      FROM contratos
     WHERE numero ~ '^CTR[0-9]+$';

    RETURN 'CTR' || LPAD(v_seq::TEXT, 5, '0');
END;
$$;

-- =============================================================================
-- 6. PROCEDIMENTOS ARMAZENADOS
-- =============================================================================

-- --------------------------------------------------------------------------
-- PROCEDIMENTO 1 — Agendar ensaio com verificação de conflito
--   Cria o ensaio e o contrato associado em uma única transação, recusando
--   o agendamento se houver sobreposição com outro ensaio do mesmo fotógrafo.
-- --------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_agendar_ensaio(
    IN  p_fotografo_id BIGINT,
    IN  p_cliente_id   BIGINT,
    IN  p_titulo       VARCHAR(150),
    IN  p_data_hora    TIMESTAMPTZ,
    IN  p_duracao_min  INTEGER,
    IN  p_local        VARCHAR(200),
    IN  p_valor        NUMERIC(10,2),
    OUT p_ensaio_id    BIGINT,
    OUT p_numero_contrato VARCHAR(20)
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_conflitos INTEGER;
    v_fim       TIMESTAMPTZ;
BEGIN
    -- O cliente precisa pertencer ao fotógrafo que está agendando
    IF NOT EXISTS (SELECT 1 FROM clientes
                    WHERE id = p_cliente_id AND fotografo_id = p_fotografo_id) THEN
        RAISE EXCEPTION 'Cliente % não pertence ao fotógrafo %', p_cliente_id, p_fotografo_id
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    v_fim := p_data_hora + (p_duracao_min || ' minutes')::INTERVAL;

    -- Sobreposição de horário com ensaio já agendado
    SELECT COUNT(*)
      INTO v_conflitos
      FROM ensaios
     WHERE fotografo_id = p_fotografo_id
       AND status NOT IN ('cancelado')
       AND (p_data_hora, v_fim) OVERLAPS
           (data_hora, data_hora + (duracao_min || ' minutes')::INTERVAL);

    IF v_conflitos > 0 THEN
        RAISE EXCEPTION 'Conflito de agenda: já existe ensaio no intervalo informado'
            USING ERRCODE = 'unique_violation';
    END IF;

    INSERT INTO ensaios (fotografo_id, cliente_id, titulo, data_hora,
                         duracao_min, local, valor)
    VALUES (p_fotografo_id, p_cliente_id, p_titulo, p_data_hora,
            p_duracao_min, p_local, p_valor)
    RETURNING id INTO p_ensaio_id;

    p_numero_contrato := fn_proximo_numero_contrato();

    INSERT INTO contratos (ensaio_id, numero, status)
    VALUES (p_ensaio_id, p_numero_contrato, 'pendente');
END;
$$;

COMMENT ON PROCEDURE sp_agendar_ensaio IS
    'Atende aos requisitos RF-07 e RF-08: ensaio e contrato nascem juntos, em transação atômica.';

-- --------------------------------------------------------------------------
-- PROCEDIMENTO 2 — Registrar pagamento de forma idempotente
--   Se a chave de idempotência já existir, o procedimento não insere nada:
--   é o que permite ao aplicativo móvel reenviar a fila sem risco de duplicar.
-- --------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_registrar_pagamento(
    IN  p_ensaio_id    BIGINT,
    IN  p_fotografo_id BIGINT,
    IN  p_valor        NUMERIC(10,2),
    IN  p_metodo       metodo_pagamento,
    IN  p_chave_idem   UUID,
    OUT p_pagamento_id BIGINT,
    OUT p_situacao     status_pagamento
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_dono BIGINT;
BEGIN
    -- Reenvio da mesma operação: devolve o registro existente
    SELECT id INTO p_pagamento_id
      FROM pagamentos
     WHERE chave_idem = p_chave_idem;

    IF p_pagamento_id IS NOT NULL THEN
        p_situacao := fn_situacao_financeira(p_ensaio_id);
        RETURN;
    END IF;

    SELECT fotografo_id INTO v_dono FROM ensaios WHERE id = p_ensaio_id;

    IF v_dono IS NULL THEN
        RAISE EXCEPTION 'Ensaio % não encontrado', p_ensaio_id
            USING ERRCODE = 'no_data_found';
    END IF;

    IF v_dono <> p_fotografo_id THEN
        RAISE EXCEPTION 'Ensaio % não pertence ao fotógrafo %', p_ensaio_id, p_fotografo_id
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    INSERT INTO pagamentos (ensaio_id, valor, metodo, status,
                            data_pagamento, chave_idem)
    VALUES (p_ensaio_id, p_valor, p_metodo, 'pago', CURRENT_DATE, p_chave_idem)
    RETURNING id INTO p_pagamento_id;

    p_situacao := fn_situacao_financeira(p_ensaio_id);
END;
$$;

-- --------------------------------------------------------------------------
-- PROCEDIMENTO 3 — Cancelar ensaio aplicando a regra de prazo
--   Cancelamento com menos de 24 horas de antecedência exige justificativa.
-- --------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_cancelar_ensaio(
    IN p_ensaio_id    BIGINT,
    IN p_fotografo_id BIGINT,
    IN p_motivo       TEXT
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_data   TIMESTAMPTZ;
    v_dono   BIGINT;
    v_status status_ensaio;
BEGIN
    SELECT data_hora, fotografo_id, status
      INTO v_data, v_dono, v_status
      FROM ensaios
     WHERE id = p_ensaio_id;

    IF v_data IS NULL THEN
        RAISE EXCEPTION 'Ensaio % não encontrado', p_ensaio_id
            USING ERRCODE = 'no_data_found';
    END IF;

    IF v_dono <> p_fotografo_id THEN
        RAISE EXCEPTION 'Operação não permitida para este fotógrafo'
            USING ERRCODE = 'insufficient_privilege';
    END IF;

    IF v_status = 'realizado' OR v_status = 'entregue' THEN
        RAISE EXCEPTION 'Ensaio já realizado não pode ser cancelado'
            USING ERRCODE = 'check_violation';
    END IF;

    IF (v_data - NOW()) < INTERVAL '24 hours'
       AND (p_motivo IS NULL OR LENGTH(TRIM(p_motivo)) < 10) THEN
        RAISE EXCEPTION 'Cancelamento com menos de 24 horas exige justificativa de ao menos 10 caracteres'
            USING ERRCODE = 'check_violation';
    END IF;

    UPDATE ensaios
       SET status        = 'cancelado',
           motivo_cancel = COALESCE(NULLIF(TRIM(p_motivo), ''), 'Cancelado pelo fotógrafo')
     WHERE id = p_ensaio_id;

    UPDATE contratos
       SET status = 'cancelado'
     WHERE ensaio_id = p_ensaio_id
       AND status = 'pendente';
END;
$$;

-- --------------------------------------------------------------------------
-- PROCEDIMENTO 4 — Resumo financeiro mensal do fotógrafo
-- --------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_resumo_financeiro(
    IN  p_fotografo_id BIGINT,
    IN  p_ano          INTEGER,
    IN  p_mes          INTEGER,
    OUT p_recebido     NUMERIC(10,2),
    OUT p_a_receber    NUMERIC(10,2),
    OUT p_qtd_ensaios  INTEGER,
    OUT p_ticket_medio NUMERIC(10,2)
)
LANGUAGE plpgsql
AS $$
BEGIN
    IF p_mes NOT BETWEEN 1 AND 12 THEN
        RAISE EXCEPTION 'Mês inválido: %', p_mes USING ERRCODE = 'check_violation';
    END IF;

    SELECT COALESCE(SUM(p.valor), 0)
      INTO p_recebido
      FROM pagamentos p
      JOIN ensaios e ON e.id = p.ensaio_id
     WHERE e.fotografo_id = p_fotografo_id
       AND p.status = 'pago'
       AND EXTRACT(YEAR  FROM p.data_pagamento) = p_ano
       AND EXTRACT(MONTH FROM p.data_pagamento) = p_mes;

    SELECT COALESCE(SUM(e.valor - fn_total_pago(e.id)), 0)
      INTO p_a_receber
      FROM ensaios e
     WHERE e.fotografo_id = p_fotografo_id
       AND e.status NOT IN ('cancelado')
       AND EXTRACT(YEAR  FROM e.data_hora) = p_ano
       AND EXTRACT(MONTH FROM e.data_hora) = p_mes;

    SELECT COUNT(*)
      INTO p_qtd_ensaios
      FROM ensaios e
     WHERE e.fotografo_id = p_fotografo_id
       AND e.status NOT IN ('cancelado')
       AND EXTRACT(YEAR  FROM e.data_hora) = p_ano
       AND EXTRACT(MONTH FROM e.data_hora) = p_mes;

    p_ticket_medio := CASE WHEN p_qtd_ensaios > 0
                           THEN ROUND(p_recebido / p_qtd_ensaios, 2)
                           ELSE 0 END;
END;
$$;

-- --------------------------------------------------------------------------
-- PROCEDIMENTO 5 — Expurgo de galerias vencidas
--   Executado por tarefa agendada; remove o vínculo das imagens cuja janela
--   de acesso do cliente já encerrou, conforme a regra RN-03.
-- --------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE sp_expurgar_galerias_vencidas(
    OUT p_removidas INTEGER
)
LANGUAGE plpgsql
AS $$
BEGIN
    WITH vencidas AS (
        DELETE FROM imagens_galeria ig
        USING ensaios e, fotografos f
        WHERE ig.ensaio_id = e.id
          AND e.fotografo_id = f.id
          AND e.status = 'entregue'
          AND ig.criado_em < NOW() - (f.expiracao_galeria_dias || ' days')::INTERVAL
        RETURNING ig.id
    )
    SELECT COUNT(*) INTO p_removidas FROM vencidas;
END;
$$;

-- =============================================================================
-- 7. GATILHOS
-- =============================================================================

-- --------------------------------- GATILHO 1: carimbo de tempo de alteração
CREATE TRIGGER tg_fotografos_timestamp
    BEFORE UPDATE ON fotografos
    FOR EACH ROW EXECUTE FUNCTION fn_atualizar_timestamp();

CREATE TRIGGER tg_clientes_timestamp
    BEFORE UPDATE ON clientes
    FOR EACH ROW EXECUTE FUNCTION fn_atualizar_timestamp();

CREATE TRIGGER tg_ensaios_timestamp
    BEFORE UPDATE ON ensaios
    FOR EACH ROW EXECUTE FUNCTION fn_atualizar_timestamp();

-- ------------------- GATILHO 2: numeração automática do contrato na inserção
CREATE OR REPLACE FUNCTION fn_numerar_contrato()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF NEW.numero IS NULL OR TRIM(NEW.numero) = '' THEN
        NEW.numero := fn_proximo_numero_contrato();
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER tg_contratos_numeracao
    BEFORE INSERT ON contratos
    FOR EACH ROW EXECUTE FUNCTION fn_numerar_contrato();

-- ------------- GATILHO 3: avanço automático do estado do ensaio ao quitar
CREATE OR REPLACE FUNCTION fn_atualizar_status_ensaio()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
DECLARE
    v_situacao status_pagamento;
    v_status   status_ensaio;
BEGIN
    v_situacao := fn_situacao_financeira(NEW.ensaio_id);

    SELECT status INTO v_status FROM ensaios WHERE id = NEW.ensaio_id;

    -- Quitação integral confirma o ensaio ainda não realizado
    IF v_situacao = 'pago' AND v_status = 'agendado' THEN
        UPDATE ensaios SET status = 'confirmado' WHERE id = NEW.ensaio_id;
    END IF;

    RETURN NULL;
END;
$$;

CREATE TRIGGER tg_pagamentos_status_ensaio
    AFTER INSERT OR UPDATE OF status, valor ON pagamentos
    FOR EACH ROW EXECUTE FUNCTION fn_atualizar_status_ensaio();

COMMENT ON FUNCTION fn_atualizar_status_ensaio() IS
    'Regra RN-01 reimplementada como gatilho: o estado do ensaio acompanha o financeiro sem intervenção da aplicação.';

-- -------------------- GATILHO 4: bloqueio de alteração de contrato assinado
CREATE OR REPLACE FUNCTION fn_proteger_contrato_assinado()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF OLD.status = 'assinado' AND NEW.conteudo IS DISTINCT FROM OLD.conteudo THEN
        RAISE EXCEPTION 'O conteúdo de um contrato assinado não pode ser alterado'
            USING ERRCODE = 'check_violation';
    END IF;

    IF OLD.status = 'assinado' AND NEW.status = 'pendente' THEN
        RAISE EXCEPTION 'Um contrato assinado não retorna ao estado pendente'
            USING ERRCODE = 'check_violation';
    END IF;

    RETURN NEW;
END;
$$;

CREATE TRIGGER tg_contratos_protecao
    BEFORE UPDATE ON contratos
    FOR EACH ROW EXECUTE FUNCTION fn_proteger_contrato_assinado();

-- ------------------------------------ GATILHO 5: trilha de auditoria geral
CREATE OR REPLACE FUNCTION fn_auditar()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        INSERT INTO auditoria_eventos (tabela, registro_id, operacao, dados_depois)
        VALUES (TG_TABLE_NAME, NEW.id, TG_OP, to_jsonb(NEW));
        RETURN NEW;

    ELSIF TG_OP = 'UPDATE' THEN
        INSERT INTO auditoria_eventos (tabela, registro_id, operacao,
                                       dados_antes, dados_depois)
        VALUES (TG_TABLE_NAME, NEW.id, TG_OP, to_jsonb(OLD), to_jsonb(NEW));
        RETURN NEW;

    ELSE
        INSERT INTO auditoria_eventos (tabela, registro_id, operacao, dados_antes)
        VALUES (TG_TABLE_NAME, OLD.id, TG_OP, to_jsonb(OLD));
        RETURN OLD;
    END IF;
END;
$$;

CREATE TRIGGER tg_auditoria_ensaios
    AFTER INSERT OR UPDATE OR DELETE ON ensaios
    FOR EACH ROW EXECUTE FUNCTION fn_auditar();

CREATE TRIGGER tg_auditoria_pagamentos
    AFTER INSERT OR UPDATE OR DELETE ON pagamentos
    FOR EACH ROW EXECUTE FUNCTION fn_auditar();

CREATE TRIGGER tg_auditoria_contratos
    AFTER INSERT OR UPDATE OR DELETE ON contratos
    FOR EACH ROW EXECUTE FUNCTION fn_auditar();

-- --------------- GATILHO 6: impedir sobreposição de faixas de disponibilidade
CREATE OR REPLACE FUNCTION fn_validar_disponibilidade()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
DECLARE
    v_conflitos INTEGER;
BEGIN
    SELECT COUNT(*)
      INTO v_conflitos
      FROM disponibilidades
     WHERE fotografo_id = NEW.fotografo_id
       AND dia_semana   = NEW.dia_semana
       AND id IS DISTINCT FROM NEW.id
       AND (NEW.hora_inicio, NEW.hora_fim) OVERLAPS (hora_inicio, hora_fim);

    IF v_conflitos > 0 THEN
        RAISE EXCEPTION 'Faixa de horário sobrepõe outra já cadastrada para este dia'
            USING ERRCODE = 'unique_violation';
    END IF;

    RETURN NEW;
END;
$$;

CREATE TRIGGER tg_disponibilidades_validacao
    BEFORE INSERT OR UPDATE ON disponibilidades
    FOR EACH ROW EXECUTE FUNCTION fn_validar_disponibilidade();

-- =============================================================================
-- 8. VISÕES
-- =============================================================================

CREATE OR REPLACE VIEW vw_agenda_fotografo AS
SELECT e.id              AS ensaio_id,
       e.fotografo_id,
       e.titulo,
       e.data_hora,
       e.duracao_min,
       e.local,
       e.valor,
       e.status,
       c.nome            AS cliente_nome,
       c.telefone        AS cliente_telefone,
       ct.numero         AS contrato_numero,
       ct.status         AS contrato_status,
       fn_total_pago(e.id)          AS total_pago,
       fn_situacao_financeira(e.id) AS situacao_financeira,
       e.atualizado_em
  FROM ensaios   e
  JOIN clientes  c  ON c.id = e.cliente_id
  LEFT JOIN contratos ct ON ct.ensaio_id = e.id;

COMMENT ON VIEW vw_agenda_fotografo IS
    'Consulta consolidada usada pela tela de agenda do painel web e pela sincronização do aplicativo móvel.';

CREATE OR REPLACE VIEW vw_painel_indicadores AS
SELECT f.id AS fotografo_id,
       (SELECT COUNT(*) FROM ensaios e
         WHERE e.fotografo_id = f.id
           AND e.data_hora >= NOW()
           AND e.status NOT IN ('cancelado'))              AS proximos_ensaios,
       (SELECT COUNT(*) FROM clientes c
         WHERE c.fotografo_id = f.id AND c.status = 'ativo') AS clientes_ativos,
       (SELECT COALESCE(SUM(p.valor), 0)
          FROM pagamentos p JOIN ensaios e ON e.id = p.ensaio_id
         WHERE e.fotografo_id = f.id AND p.status = 'pago')  AS total_recebido,
       (SELECT COUNT(*) FROM contratos ct
          JOIN ensaios e ON e.id = ct.ensaio_id
         WHERE e.fotografo_id = f.id AND ct.status = 'pendente') AS contratos_pendentes
  FROM fotografos f;

-- =============================================================================
-- 9. CARGA INICIAL DE DEMONSTRAÇÃO
-- =============================================================================

-- Senha de demonstração de todas as contas: clickmanager2026
INSERT INTO fotografos (nome, email, senha_hash, telefone, instagram, bio, plano_ativo)
VALUES
 ('Henrique Rodrigues', 'henrique@clickmanager.com.br',
  '$2a$11$3nlS1/EHv4pP88UjnwkH2O2KWbp/v5hIv98YFZXSwn.4bYX4mx34C',
  '(15) 99876-5432', '@henrique.foto',
  'Fotografia de gestante, newborn e família na região de Sorocaba.', 'profissional'),
 ('Mariana Castro', 'mariana@clickmanager.com.br',
  '$2a$11$3nlS1/EHv4pP88UjnwkH2O2KWbp/v5hIv98YFZXSwn.4bYX4mx34C',
  '(15) 98123-4567', '@maricastro.studio',
  'Casamentos e ensaios de formatura.', 'estudio');

INSERT INTO clientes (fotografo_id, nome, email, telefone, tipo_ensaio, status)
VALUES
 (1, 'Mariana Ribeiro',  'mariana.ribeiro@email.com', '(15) 99111-2233', 'Gestante',  'ativo'),
 (1, 'Joana Lima',       'joana.lima@email.com',      '(15) 99222-3344', 'Casamento', 'ativo'),
 (1, 'Paulo Alves',      'paulo.alves@email.com',     '(15) 99333-4455', 'Newborn',   'ativo'),
 (1, 'Camila Souza',     'camila.souza@email.com',    '(15) 99444-5566', 'Formatura', 'inativo'),
 (2, 'Rafael Monteiro',  'rafael.monteiro@email.com', '(15) 99555-6677', 'Casamento', 'ativo');

INSERT INTO disponibilidades (fotografo_id, dia_semana, hora_inicio, hora_fim, ativo)
VALUES
 (1, 1, '09:00', '12:00', TRUE), (1, 1, '14:00', '18:00', TRUE),
 (1, 2, '09:00', '12:00', TRUE), (1, 3, '09:00', '12:00', TRUE),
 (1, 4, '14:00', '18:00', TRUE), (1, 5, '09:00', '17:00', TRUE),
 (1, 6, '08:00', '13:00', TRUE), (1, 0, '08:00', '12:00', FALSE);

-- Agendamentos criados pelo procedimento, exercitando a verificação de conflito
DO $$
DECLARE
    v_ensaio   BIGINT;
    v_contrato VARCHAR(20);
    v_pagto    BIGINT;
    v_sit      status_pagamento;
BEGIN
    CALL sp_agendar_ensaio(1, 1, 'Ensaio gestante — Mariana',
        NOW() + INTERVAL '2 days', 120, 'Parque da Água Branca',
        980.00, v_ensaio, v_contrato);
    CALL sp_registrar_pagamento(v_ensaio, 1, 490.00, 'pix',
        gen_random_uuid(), v_pagto, v_sit);

    CALL sp_agendar_ensaio(1, 2, 'Casamento Lima',
        NOW() + INTERVAL '9 days', 480, 'Espaço Jardim',
        4200.00, v_ensaio, v_contrato);
    CALL sp_registrar_pagamento(v_ensaio, 1, 4200.00, 'transferencia',
        gen_random_uuid(), v_pagto, v_sit);

    CALL sp_agendar_ensaio(1, 3, 'Newborn Alves',
        NOW() + INTERVAL '14 days', 180, 'Estúdio',
        1150.00, v_ensaio, v_contrato);

    CALL sp_agendar_ensaio(2, 5, 'Casamento Monteiro',
        NOW() + INTERVAL '21 days', 600, 'Fazenda Vista Alegre',
        6800.00, v_ensaio, v_contrato);
END;
$$;

INSERT INTO leads (nome, email, telefone, plano, mensagem)
VALUES
 ('Fernanda Proença', 'fernanda@email.com', '(15) 99777-8899', 'essencial',
  'Gostaria de saber se o sistema controla pagamento parcelado.'),
 ('Lucas Teixeira',   'lucas@email.com',    '(15) 99666-7788', 'profissional',
  'Preciso de um app para usar durante os ensaios.');

-- =============================================================================
-- 10. VERIFICAÇÃO DO SCRIPT
-- =============================================================================

DO $$
DECLARE
    v_tabelas      INTEGER;
    v_procedimentos INTEGER;
    v_gatilhos     INTEGER;
BEGIN
    SELECT COUNT(*) INTO v_tabelas
      FROM information_schema.tables
     WHERE table_schema = 'public' AND table_type = 'BASE TABLE';

    SELECT COUNT(*) INTO v_procedimentos
      FROM information_schema.routines
     WHERE routine_schema = 'public';

    SELECT COUNT(*) INTO v_gatilhos
      FROM information_schema.triggers
     WHERE trigger_schema = 'public';

    RAISE NOTICE 'Tabelas criadas ............ %', v_tabelas;
    RAISE NOTICE 'Rotinas criadas ........... %', v_procedimentos;
    RAISE NOTICE 'Gatilhos registrados ...... %', v_gatilhos;
END;
$$;

-- Consultas de conferência:
--   SELECT * FROM vw_agenda_fotografo WHERE fotografo_id = 1 ORDER BY data_hora;
--   SELECT * FROM vw_painel_indicadores WHERE fotografo_id = 1;
--   SELECT tabela, operacao, ocorrido_em FROM auditoria_eventos ORDER BY id DESC LIMIT 10;
--   CALL sp_resumo_financeiro(1, EXTRACT(YEAR FROM NOW())::INT,
--                                EXTRACT(MONTH FROM NOW())::INT, NULL, NULL, NULL, NULL);

-- =============================================================================
-- FIM DO SCRIPT
-- =============================================================================
