# AGENTS.md: saludconecta-api-gateway (API Gateway)

## Contexto del proyecto
SaludConecta es una capa de interoperabilidad clínica para la red del MINSA. Lee información de los sistemas de historia clínica (SIHCE) mediante HL7 FHIR en modo solo lectura y la presenta a profesionales autorizados (portal web) y a pacientes (app móvil). El paciente controla quién accede mediante consentimientos, y todo acceso queda auditado con evidencia verificable.

Es un proyecto académico (curso Arquitecturas Emergentes, UPC) que se desarrolla **como si fuera real**. El entregable es un **MVP demostrable**: las fuentes FHIR son servidores simulados y **todos los datos son ficticios**.

Arquitectura: 5 microservicios .NET (uno por bounded context), cada uno con su **propia base de datos PostgreSQL**, comunicados por REST (síncrono) y eventos en RabbitMQ con patrón Outbox (asíncrono), detrás de un API Gateway (YARP).

| Servicio | Responsabilidad |
|---|---|
| `saludconecta-iam-service` | Cuentas, sesiones, roles, establecimientos, emisión de JWT |
| `saludconecta-consent-service` | Solicitudes de acceso, consentimientos (event sourcing), acceso de emergencia, auditoría de accesos, cadena de hashes, anclaje blockchain, notificaciones |
| `saludconecta-integration-service` | Conectores FHIR, normalización, ODS por red, hash por recurso, documentos |
| `saludconecta-consultation-service` | Búsqueda de pacientes, resumen, historial, resultados y tendencias, documentos y referencias, asistente de IA, glosario |
| `saludconecta-alerts-service` | Reglas de inconsistencia, alertas priorizadas, revisión profesional |
| `saludconecta-api-gateway` | Enrutamiento, validación de JWT, rate limiting, CORS |
| `saludconecta-anchoring-contract` | Contrato Solidity de anclaje de hashes raíz (Hardhat) |
| `saludconecta-web-app` | Portal Clínico Web (Angular) para profesionales y administradores |
| `saludconecta-mobile-app` | App del paciente (Flutter, Android) |
| `saludconecta-contracts` | **Fuente de verdad compartida**: OpenAPI, eventos, features Gherkin, inventario de pantallas, datos semilla y entorno local (Docker Compose) |

Todos los repos se clonan lado a lado en una misma carpeta; los contratos están en `../saludconecta-contracts/`.

## Este servicio
Punto de entrada único de la web y la app (CON04). Construido con **YARP** sobre .NET 10. **No contiene lógica de negocio.**

## Responsabilidades
- Enrutar `/api/v1/*` al microservicio correspondiente según la tabla de rutas.
- **Bloquear** cualquier ruta `/internal/*` (404).
- Validar el JWT (JWKS de IAM) en todas las rutas, salvo las públicas: `POST /api/v1/patient-accounts`, `POST /api/v1/sessions`, `POST /api/v1/sessions/refresh` y `/.well-known/jwks.json`.
- Rate limiting por usuario y por IP. El login es más estricto: 10 intentos por minuto por IP.
- CORS solo para el origen del Portal Clínico Web.
- Generar o propagar `X-Correlation-Id` y agregar `X-Robots-Tag: noindex` a todas las respuestas.
- Health checks de los destinos y exposición de `/health`.
- HTTPS obligatorio (TLS 1.2+) fuera del entorno local.

## Tabla de rutas
| Prefijo | Destino |
|---|---|
| `/api/v1/patient-accounts`, `/api/v1/sessions`, `/api/v1/me` (exacto), `/api/v1/me/contact`, `/api/v1/professional-accounts`, `/api/v1/establishments`, `/.well-known/jwks.json` | IAM (:5101) |
| `/api/v1/access-requests`, `/api/v1/patients/{id}/authorization-status`, `/api/v1/me/access-requests`, `/api/v1/me/consents`, `/api/v1/consents`, `/api/v1/emergency-accesses`, `/api/v1/me/access-records`, `/api/v1/me/consent-events`, `/api/v1/notifications`, `/api/v1/me/devices` | Consent (:5102) |
| `/api/v1/integration-runs`, `/api/v1/patients/{id}/integration-status` | Integration (:5103) |
| `/api/v1/patients/search`, `/api/v1/patients/{id}/summary`, `/history`, `/observations`, `/documents`, `/references`, `/clinical-records`, `/api/v1/clinical-assistant`, `/api/v1/glossary` | Consultation (:5104) |

Las direcciones de los clusters se sobrescriben por entorno (`ReverseProxy__Clusters__<cluster>__Destinations__d1__Address`; ver `../saludconecta-contracts/local-env/docker-compose.yml`). Ojo: `/api/v1/patients/{id}/…` se reparte entre cuatro servicios según el sufijo; ordena las rutas de la más específica a la más general y cúbrelo con tests.
| `/api/v1/patients/{id}/alerts`, `/api/v1/alerts` | Alerts (:5105) |

Las rutas se configuran en `appsettings.json` (sección `ReverseProxy`), no en el código. Ojo con el orden: `/api/v1/me` exacto va a IAM, pero `/api/v1/me/consents` va a Consent.

## Tests
Tests de integración con `WebApplicationFactory` que verifiquen:
- que cada prefijo llega al destino correcto (con destinos falsos);
- que `/internal` se bloquea;
- que un JWT inválido recibe 401.

## Documentos de referencia
- `../saludconecta-contracts/openapi/*.yaml`: todas las rutas públicas que se enrutan.
- `../saludconecta-contracts/local-env/`: variables y puertos.

## Stack
- C# / **.NET 10 (LTS)**, ASP.NET Core Web API con controllers.
- **YARP** (`Yarp.ReverseProxy`), autenticación JWT Bearer y rate limiting de ASP.NET Core.
- Tests: **xUnit + Moq** (unitarias) y `WebApplicationFactory` (integración).
- Errores en formato **ProblemDetails (RFC 9457)**.
- Logging estructurado con `ILogger` y `correlationId` (cabecera `X-Correlation-Id`, propagada en llamadas y eventos).

## Comandos
```bash
dotnet restore && dotnet build && dotnet test
dotnet run --project src/SaludConecta.Gateway   # http://localhost:8080
```
Incluye un `Dockerfile` (puerto 8080) para el perfil `apps` de local-env.

## Autenticación y autorización (contrato común)
- JWT firmado con **RS256** por IAM. Los servicios lo validan con las claves de `GET <IAM_BASE_URL>/.well-known/jwks.json` (issuer `saludconecta-iam`, audience `saludconecta-api`).
- Claims: `sub` (accountId), `role` (`PATIENT` | `PROFESSIONAL` | `ADMIN`), `establishmentId` (solo profesionales y administradores), `patientId` (solo pacientes), `sid` (sessionId).
- Access token de 10 min y refresh token de 8 h (rotativo).
- El Gateway valida el JWT, pero **cada servicio lo vuelve a validar** (defensa en profundidad).
- Rol `PATIENT`: solo puede consultar recursos con su propio `patientId` (titularidad).
- Rol `PROFESSIONAL`: requiere un consentimiento vigente o un acceso de emergencia vigente sobre el paciente (lo decide C&T).
- Rol `ADMIN`: gestiona el personal y revisa los accesos de emergencia; **no** ve datos clínicos.
- Llamadas internas (`/internal/v1/*`): token de servicio (client credentials emitido por IAM, claim `role=SERVICE`). El Gateway nunca expone `/internal`.

## Reglas que nunca se rompen
1. **Ningún dato clínico se entrega sin autorización y auditoría confirmadas.** Antes de responder con información clínica se llama a `POST /internal/v1/authorizations/check` y a `POST /internal/v1/access-records` (Consent & Traceability). Si la auditoría falla, la consulta se rechaza. Una sesión válida **no** reemplaza esta verificación.
2. **"No disponible" no significa ausencia clínica.** Si una fuente no respondió o no hay datos, se informa "Información no disponible", nunca "Sin alergias" o similar. La cobertura parcial se marca como `PARTIAL`.
3. **Los registros de origen nunca se modifican.** SaludConecta solo lee FHIR; las observaciones y revisiones se guardan aparte.
4. **El asistente de IA no diagnostica ni recomienda tratamientos.** Solo localiza datos autorizados y explica términos del glosario.
5. **Los datos clínicos nunca se escriben en logs**, eventos ni mensajes de error. En los logs solo van identificadores y el `correlationId`.
6. **Ningún servicio accede a la base de datos de otro.** Solo se usan sus APIs o eventos.
7. **Solo datos ficticios.** No se suben secretos, credenciales ni datos reales al repositorio.

## Git y flujo de trabajo
- **GitFlow**: `main`, `develop`, `feature/<id>-<descripcion>` (ej. `feature/US008-consent-grant`), `release/<semver>`, `hotfix/<descripcion>`. Las ramas feature se crean desde `develop`.
- **Conventional Commits** en inglés: `feat(consent): add revoke endpoint`. No se aceptan mensajes como "cambios" o "update".
- Toda integración a `develop` o `main` es por pull request, con build y tests en verde en GitHub Actions.

## Definición de terminado
- [ ] Cumple los escenarios de la US/TS en `../saludconecta-contracts/features/`.
- [ ] Respeta exactamente `../saludconecta-contracts/openapi/` y `events/events.md` (nombres, tipos, códigos HTTP).
- [ ] Tiene tests de enrutamiento y seguridad.
- [ ] No hay datos clínicos en logs ni secretos en el código.
- [ ] `dotnet build` y `dotnet test` pasan sin advertencias nuevas.

## Lo que el agente NO debe hacer
- **Editar `../saludconecta-contracts/`.** Si el contrato no alcanza o tiene un error, detente y descríbelo; el equipo lo cambia allí.
- Implementar rutas, campos o eventos que no estén en el contrato.
- Acceder a la base de datos de otro servicio o duplicar sus reglas de negocio.
- Agregar dependencias con licencia comercial o no revisada.
- Inventar campos que no existen en el contrato o en el informe. Ante una duda de negocio, **preguntar** en vez de suponer.
- Desactivar validaciones de seguridad, auditoría o integridad para que un test pase.
