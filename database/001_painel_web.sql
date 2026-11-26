-- ============================================================================
-- Migração 001 — recursos usados pelo painel web
--
-- Aplicar sobre um banco criado por database_clickmanager_schema.sql:
--   psql -d clickmanager -f database/001_painel_web.sql
-- Idempotente: pode ser executada mais de uma vez sem efeito colateral.
-- ============================================================================

BEGIN;

-- Identidade visual do perfil e do portfólio público.
ALTER TABLE fotografos
    ADD COLUMN IF NOT EXISTS foto_url      VARCHAR(500),
    ADD COLUMN IF NOT EXISTS banner_preset VARCHAR(20) NOT NULL DEFAULT 'flores',
    ADD COLUMN IF NOT EXISTS banner_url    VARCHAR(500);

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'ck_fotografos_banner_preset') THEN
        ALTER TABLE fotografos ADD CONSTRAINT ck_fotografos_banner_preset
            CHECK (banner_preset IN ('flores', 'ceu', 'vintage', 'estrelas', 'custom'));
    END IF;
END $$;

-- Link público da galeria: token aleatório de 256 bits, revogável a
-- qualquer momento e com prazo de validade. Fica em claro porque o painel
-- precisa exibir de novo o link vigente; quem tem o token vê só as fotos
-- daquele ensaio, nada mais.
ALTER TABLE ensaios
    ADD COLUMN IF NOT EXISTS galeria_token           VARCHAR(64),
    ADD COLUMN IF NOT EXISTS galeria_token_expira_em TIMESTAMPTZ;

CREATE UNIQUE INDEX IF NOT EXISTS uq_ensaios_galeria_token
    ON ensaios (galeria_token)
    WHERE galeria_token IS NOT NULL;

COMMIT;
