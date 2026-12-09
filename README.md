# TributoCore · Plataforma de Recaudación y Gestión Tributaria

Sistema full-stack diseñado para modelar los circuitos operativos y financieros de un organismo recaudador provincial (estilo Dirección General de Rentas). Implementa liquidación de declaraciones juradas de Ingresos Brutos (IIBB), cálculo masivo de intereses resarcitorios, emisión de Volantes Electrónicos de Pago (VEP) exportables en XML, conciliación batch de rendiciones bancarias y un portal web con autenticación mediante Clave Fiscal.

---

## Arquitectura y Stack Tecnológico

La solución sigue una arquitectura multicapa con separación de responsabilidades entre dominio, acceso a datos, exposición REST, pruebas automatizadas y cliente web:

* **Backend:** .NET 8 Web API (C#)
* **Persistencia Híbrida:**
  * **Entity Framework Core 8:** Operaciones transaccionales del dominio, migraciones y mapeo de precisión decimal (`DECIMAL(18,2)`).
  * **Dapper:** Consultas de lectura optimizadas sobre vistas SQL y ejecución de procedimientos almacenados.
* **Base de Datos:** PostgreSQL (Triggers de auditoría, Vistas consolidadas y Stored Procedures en PL/pgSQL).
* **Seguridad:** Autenticación stateless mediante **JWT**, hashing criptográfico con **PBKDF2 + Salt** y autorización basada en roles (`CONTRIBUYENTE` / `INSPECTOR`) con aislamiento de datos por CUIT.
* **Interoperabilidad:** Serialización de Volantes Electrónicos de Pago a **XML** (`XmlSerializer`) para integración con redes bancarias.
* **Frontend:** React + TypeScript + Vite + Tailwind CSS.
* **Testing:** xUnit + SQLite In-Memory para pruebas de integración sobre reglas financieras, transacciones ACID e idempotencia.

---

## Decisiones Técnicas Destacadas

1. **Precisión Financiera Estricta:** Todos los importes tributarios utilizan `DECIMAL(18,2)` en base de datos y `decimal` con redondeo bancario/tributario (`MidpointRounding.AwayFromZero`) en C#, evitando errores de punto flotante.
2. **Auditoría Inmutable a Nivel Motor:** Un trigger `AFTER UPDATE` (`trg_auditoria_obligacion`) en PostgreSQL intercepta cualquier cambio de estado o interés sobre las obligaciones y registra valores anteriores, nuevos y timestamp UTC en `AuditoriasObligaciones`.
3. **Conciliación Batch ACID e Idempotente:** El procesamiento de archivos CSV/TXT de entidades recaudadoras se ejecuta dentro de una transacción explícita (`BeginTransactionAsync`) y valida la unicidad del código de lote (`CodigoLoteRendicion`) para impedir imputaciones duplicadas ante reintentos.
4. **Aislamiento de Datos por Claim:** Los usuarios con rol `CONTRIBUYENTE` solo pueden consultar estado de cuenta, liquidar DDJJ o emitir VEP sobre el CUIT embebido en su token JWT; las operaciones masivas y auditorías están restringidas al rol `INSPECTOR`.

---

## Estructura del Proyecto

```text
TributoCore/
├── TributoCore.Domain/          # Entidades del dominio tributario
├── TributoCore.Infrastructure/  # DbContext, Migraciones y Servicios (EF Core + Dapper)
├── TributoCore.API/             # Controladores REST, configuración JWT, CORS y Swagger
├── TributoCore.Tests/           # Suite de pruebas automatizadas con xUnit y SQLite
├── tributocore-web/             # Portal web con Clave Fiscal (React + TypeScript + Tailwind)
├── database/                    # Scripts SQL (Triggers, Vistas y Stored Procedures)
└── samples/                     # Archivos CSV de ejemplo para conciliación batch