-- ============================================================================
-- Migração 002 — expurgo da auditoria na exclusão de conta (LGPD)
--
-- A trilha de auditoria guarda a linha inteira de ensaios, contratos e
-- pagamentos. Quando o fotógrafo exclui a conta, essas cópias também precisam
-- sair. Resta só o registro de que a conta existiu e foi excluída, sem dados.
--
-- Aplicar depois de 001_painel_web.sql:
--   psql -d clickmanager -f database/002_expurgo_auditoria.sql
-- Idempotente. Atenção: também apaga, sem volta, os rastros de contas que já
-- haviam sido excluídas antes desta migração.
-- ============================================================================

BEGIN;

CREATE OR REPLACE FUNCTION fn_expurgar_auditoria_fotografo(p_fotografo_id BIGINT)
RETURNS VOID
LANGUAGE sql
AS $$
    -- Os ensaios vêm da própria trilha, e não da tabela: assim entram também
    -- os que foram excluídos um a um antes da conta.
    WITH ensaios_da_conta AS (
        SELECT DISTINCT registro_id
          FROM auditoria_eventos
         WHERE tabela = 'ensaios'
           AND (COALESCE(dados_depois, dados_antes) ->> 'fotografo_id')::BIGINT = p_fotografo_id
    )
    DELETE FROM auditoria_eventos a
     USING ensaios_da_conta e
     WHERE (a.tabela = 'ensaios' AND a.registro_id = e.registro_id)
        OR (a.tabela IN ('contratos', 'pagamentos')
            AND (COALESCE(a.dados_depois, a.dados_antes) ->> 'ensaio_id')::BIGINT = e.registro_id);
$$;

CREATE OR REPLACE FUNCTION fn_auditar_exclusao_conta()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $$
BEGIN
    PERFORM fn_expurgar_auditoria_fotografo(OLD.id);

    INSERT INTO auditoria_eventos (tabela, registro_id, operacao)
    VALUES ('fotografos', OLD.id, 'DELETE');

    RETURN NULL;
END;
$$;

-- No banco, e não na API: vale também para exclusão feita por outro caminho.
DROP TRIGGER IF EXISTS tg_fotografos_expurgo_auditoria ON fotografos;
CREATE TRIGGER tg_fotografos_expurgo_auditoria
    AFTER DELETE ON fotografos
    FOR EACH ROW EXECUTE FUNCTION fn_auditar_exclusao_conta();

-- Contas excluídas antes desta migração.
SELECT fn_expurgar_auditoria_fotografo(orfao.id)
  FROM (SELECT DISTINCT (COALESCE(dados_depois, dados_antes) ->> 'fotografo_id')::BIGINT AS id
          FROM auditoria_eventos
         WHERE tabela = 'ensaios') AS orfao
 WHERE NOT EXISTS (SELECT 1 FROM fotografos f WHERE f.id = orfao.id);

COMMIT;
