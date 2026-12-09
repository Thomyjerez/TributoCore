- TributoCore - Objetos Nativos de PostgreSQL (Triggers, Vistas y Procedures)
- Ejecutar sobre TributoCoreDb luego de correr: dotnet ef database update

- 1. FUNCIÓN Y TRIGGER DE AUDITORÍA AUTOMÁTICA
CREATE OR REPLACE FUNCTION fn_auditar_obligacion()
RETURNS TRIGGER AS $$ BEGIN IF OLD."Estado" IS DISTINCT FROM NEW."Estado" OR OLD."InteresAcumulado" IS DISTINCT FROM NEW."InteresAcumulado" THEN  INSERT INTO "AuditoriasObligaciones" ( "ObligacionId", "EstadoAnterior", "EstadoNuevo", "InteresAnterior", "InteresNuevo", "FechaCambio" ) VALUES ( OLD."Id", OLD."Estado", NEW."Estado", OLD."InteresAcumulado", NEW."InteresAcumulado", NOW() AT TIME ZONE 'UTC' ); END IF; RETURN NEW; END; $$ LANGUAGE plpgsql;

DROP TRIGGER IF EXISTS trg_auditoria_obligacion ON "ObligacionesTributarias";

CREATE TRIGGER trg_auditoria_obligacion
AFTER UPDATE ON "ObligacionesTributarias"
FOR EACH ROW
EXECUTE FUNCTION fn_auditar_obligacion();

- 2. VISTA DE ESTADO DE CUENTA CONSOLIDADO POR CONTRIBUYENTE
CREATE OR REPLACE VIEW vw_estado_cuenta AS
SELECT 
    c."Id" AS "ContribuyenteId",
    c."Cuit",
    c."RazonSocial",
    COUNT(o."Id") FILTER (WHERE o."Estado" = 'PENDIENTE') AS "ObligacionesPendientes",
    COALESCE(SUM(o."CapitalOriginal") FILTER (WHERE o."Estado" = 'PENDIENTE'), 0) AS "CapitalAdeudado",
    COALESCE(SUM(o."InteresAcumulado") FILTER (WHERE o."Estado" = 'PENDIENTE'), 0) AS "InteresesAdeudados",
    COALESCE(SUM(o."CapitalOriginal" + o."InteresAcumulado") FILTER (WHERE o."Estado" = 'PENDIENTE'), 0) AS "DeudaTotal"
FROM "Contribuyentes" c
LEFT JOIN "ObligacionesTributarias" o ON c."Id" = o."ContribuyenteId"
GROUP BY c."Id", c."Cuit", c."RazonSocial";

- 3. PROCEDIMIENTO ALMACENADO DE CÁLCULO MASIVO DE MORA
CREATE OR REPLACE PROCEDURE sp_actualizar_intereses_mora(p_tasa_diaria NUMERIC)
LANGUAGE plpgsql
AS $$ BEGIN UPDATE "ObligacionesTributarias" SET "InteresAcumulado" = ROUND( "CapitalOriginal" * (p_tasa_diaria / 100.0) * GREATEST(EXTRACT(DAY FROM (NOW() AT TIME ZONE 'UTC' - "FechaVencimiento")), 0), 2 ) WHERE "Estado" = 'PENDIENTE' AND "FechaVencimiento" < (NOW() AT TIME ZONE 'UTC'); END; $$;