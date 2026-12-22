-- =============================================================================
-- DADOS DE DEMONSTRAÇÃO — NUNCA EXECUTE EM PRODUÇÃO
-- As contas criadas aqui têm senha pública. Exige banco vazio, já criado por
-- database_clickmanager_schema.sql e pelas migrações da pasta database/.
-- =============================================================================

\set ON_ERROR_STOP on

BEGIN;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM fotografos) THEN
        RAISE EXCEPTION 'O banco já tem fotógrafos cadastrados: carga de demonstração recusada';
    END IF;
END;
$$;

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

COMMIT;
