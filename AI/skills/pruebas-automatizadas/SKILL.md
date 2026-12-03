---
name: pruebas-automatizadas
description: Ejecuta e interpreta las pruebas con Smoke, Newman y Playwright del proyecto Gestión de caja de servicios de internet. Úsala al verificar una entrega o un cambio que afecte la API, PostgreSQL o los flujos de gestor y cajero.
---

# Pruebas automatizadas de caja

Trabaja desde la raíz sobre una instalación local de demostración. Las pruebas generan datos ficticios propios y algunos registros permanecen al terminar. Conserva el volumen y el `.env`. Antes de probar, confirma PostgreSQL `healthy` y el resultado `ok` en `http://localhost:4200/api/health`.

| Prueba | Qué comprueba |
|---|---|
| [Smoke](../../../qa/smoke.py) | Corre `python qa/smoke.py --mailpit-url http://localhost:8025`. Verifica recuperación de un solo uso, dos aperturas concurrentes con HTTP `204` y `409`, importación atómica y reintento de un cobro rechazado sobre el mismo turno. |
| [Colección Postman](../../../Postman/Caja.postman_collection.json) | Ejecuta todas las carpetas con Newman en una iteración. Inyecta `adminUsername` y `adminPassword` como valores de entorno en memoria. Para esta versión, espera 110 solicitudes, 131 aserciones y cero fallos. |
| [Playwright](../../../qa/ui_operations.py) | Corre `python qa/ui_operations.py` con Chromium. Verifica asignaciones y los cinco trámites en pantalla, importación CSV y redirección del cajero que intenta abrir el panel de administrador. |

Usa el prompt oculto del smoke o carga `QA_ADMIN_USER` y `QA_ADMIN_PASSWORD` en el entorno del proceso desde `.env`. Detecta Newman y Playwright antes de instalar herramientas. Si faltan, usa un directorio temporal fuera del repositorio.

El smoke reproduce la carrera. Newman comprueba el conflicto después de una apertura previa. Para explicar el cobro inválido, sigue [Contracts.cs](../../../Backend/Application/Business/Contracts.cs) hasta el puerto que ejecuta el trámite dentro de la transacción. El turno se actualiza en esa transacción y el importe se rechaza antes de insertar el pago. El reintento sobre el mismo turno demuestra la reversión del cambio de estado. La importación inválida comprueba que una fila válida anterior no queda guardada.

Usa [el ejecutor aislado](../../../qa/run_integration.py) para verificar las migraciones y los casos nuevos de bloqueo concurrente, recuperación y cambio de permisos con el mismo token.

Registra el primer fallo, la prueba que lo detectó y su resultado al repetirla. Incluye códigos de salida y conteos de Newman. Mantén fuera de los informes las claves, los tokens y los enlaces de recuperación.

## Consigna usada en la revisión local

> En la base local de demostración, ejecuta qa/smoke.py con Mailpit, la colección Postman/Caja.postman_collection.json con Newman y qa/ui_operations.py con Playwright/Chromium.
