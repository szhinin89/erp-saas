# Visión objetivo — ZH Technologies

Mapa descriptivo y no normativo del ERP vigente y su evolución prevista. No acredita
implementaciones, aceptaciones ni autorización de desarrollo. Los contratos permanecen en
el [índice canónico](README.md); el estado por fase y los requisitos de producción se
consultan en [STATUS](../../STATUS.md#integración-zh-platform).

```mermaid
flowchart TB
  subgraph ERP[ERP vigente — independiente en Standalone]
    Web[Web ERP]
    API[API y casos de uso ERP]
    Core[Servicios Core y motores existentes]
    DB[(Base de datos transaccional ERP)]
    Events[Eventos y Outbox]
    Web --> API --> Core --> DB
    Core --> Events
    Integration[API de integración y proyección técnica local SaaS]
    Integration --> API
  end
  subgraph Platform[Platform — producto separado, integración F0–F6]
    Commercial[Planes, suscripciones y obligaciones comerciales]
    PDB[(Base de datos propia de Platform)]
    Commercial --> PDB
  end
  Commercial -->|API autorizada, sin acceso directo a BD ERP| Integration
  subgraph Future[Futuro — sin implementación ni autorización implícita]
    Mobile[Aplicación móvil]
    Chat[Interfaz chat]
    Intelligence[Inteligencia ERP]
    Assistant[Asistente IA]
    Analyst[Analista IA]
    Automation[Automatización IA]
    Projection[Proyecciones y modelos de lectura]
    Warehouse[(Almacén analítico)]
    Models[Modelos avanzados]
    Chat --> Assistant
    Assistant --> Intelligence
    Analyst --> Intelligence
    Automation --> Intelligence
    Projection --> Warehouse --> Models
    Warehouse --> Analyst
    Models --> Intelligence
  end
  Mobile -.->|Casos de uso autorizados| API
  Intelligence -.->|Comandos y consultas autorizados| API
  Events -.-> Projection
```

Las flechas discontinuas representan conexiones futuras. La inteligencia ERP agrupa
la visión de asistencia, análisis y automatización; no es un motor de negocio paralelo.
La separación de IA, sus proyecciones y el acceso analítico se rigen por
[AI Foundation](ai-foundation.md). El almacén analítico y los modelos avanzados son futuros;
no se representa acceso de IA a las tablas transaccionales ni escritura directa en ellas.

La frontera de Platform sigue el [contrato F0](../platform/erp-platform-integration-architecture.md)
y las [decisiones aprobadas](../platform/platform-v1-approved-decisions.md): Platform consume
las API ERP, conserva su autoridad comercial y reutiliza los motores ERP para las
operaciones fiscales y financieras autorizadas. ERP Standalone opera sin Platform;
la modalidad SaaS aplica la proyección técnica local sin dependencia de una consulta
remota para cada operación. No hay bases, credenciales ni motores de negocio compartidos.

F0 está aprobado; F1–F4 están publicados, con los límites y aceptaciones pendientes
registrados en STATUS. F5 está implementada y versionada con verificación, auditoría,
aceptación y CI pendientes según su subfase; F6, validación integral, está pendiente
y sin autorización. El diagrama no declara Platform íntegramente aceptada ni convierte
la visión móvil, chat o IA en entregas de F0–F6. La topología de alojamiento no queda fijada.

Las aceptaciones ERP V1 y Core permanecen en las
[fuentes oficiales existentes](../../STATUS.md#evidencia-de-aceptación-v1), con su alcance
y límites; el cierre funcional no habilita producción.
