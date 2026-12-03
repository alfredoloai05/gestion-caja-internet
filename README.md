# Gestión de caja de servicios de internet

Aplicación de la prueba técnica con Angular 21, ASP.NET Core 10, Dapper y PostgreSQL 17. El administrador mantiene usuarios, aprueba altas y consulta indicadores. El gestor asigna cajeros y turnos. El cajero opera la caja y atiende los trámites del cliente. El cliente puede recuperar su acceso y consultar sus turnos atendidos del día.

**Arquitectura.** El navegador carga Angular desde Nginx, que reenvía las solicitudes `/api` a ASP.NET Core. La API aplica las reglas del negocio, guarda los datos en PostgreSQL mediante Dapper y envía enlaces de recuperación al buzón local Mailpit.

## Instalación y primer acceso

### 1. Generar las credenciales en tu equipo

Con el repositorio clonado, abre PowerShell en la carpeta que contiene `compose.yaml`. Necesitas Python 3.10 o posterior. Ejecuta este comando una vez por instalación:

```powershell
python scripts/configurar.py
```

Si Windows reconoce `py` como lanzador de Python, usa `py -3 scripts/configurar.py`. El script crea un archivo `.env` en la raíz del proyecto. Allí guarda el usuario inicial `admincaja1` y una contraseña aleatoria para esa instalación. Si el archivo ya existe, el script conserva sus valores. Cada evaluador genera sus propias credenciales al ejecutar este paso. Git ignora `.env`.

### 2. Levantar la aplicación

Inicia Docker Desktop con el motor Linux y ejecuta desde la misma carpeta:

```powershell
docker compose config --quiet
docker compose up --build -d
docker compose ps
(Invoke-RestMethod 'http://localhost:4200/api/health').status
```

Compose lee el `.env` que generaste en el paso 1. En el primer arranque, la API aplica las seis migraciones y crea el administrador, la caja principal y los catálogos. Comprueba que los cuatro servicios estén en ejecución, que PostgreSQL figure como `healthy` y que la consulta de salud devuelva `ok`. Si la API aún está iniciando, espera unos segundos y repite la última línea.

### 3. Entrar como administrador

Consulta `.env` en tu editor local. Abre [la aplicación](http://localhost:4200) e ingresa con los valores de `ADMIN_USER` y `ADMIN_PASSWORD`.

Conserva ese `.env` mientras uses el mismo volumen de PostgreSQL. Contiene también la clave de cifrado de los datos. Si ya cambiaste la contraseña en la aplicación, ingresa con la vigente. La API solo usa `ADMIN_PASSWORD` para crear la cuenta inicial cuando todavía no existe un administrador.

### Servicios locales

| Servicio | Dirección | Qué comprobar |
|---|---|---|
| Aplicación Angular | [localhost:4200](http://localhost:4200) | Login, bienvenida y menú según el rol |
| Swagger | [localhost:8080/swagger](http://localhost:8080/swagger) | Contrato de la API y botón **Authorize** para usar el token |
| Salud a través de Nginx | [localhost:4200/api/health](http://localhost:4200/api/health) | Respuesta JSON con `status` igual a `ok` |
| Correo de prueba | [localhost:8025](http://localhost:8025) | Enlaces de recuperación y primer acceso del cliente |

`docker compose logs -f api` muestra la auditoría JSON. `docker compose down` detiene y retira los contenedores conservando los datos del volumen. Para volver a arrancar, usa `docker compose up -d`.

## Primera demostración

Usa datos ficticios. Para las cuentas de prueba, elige nombres de 8 a 20 caracteres con letras y números, contraseñas de 8 a 30 caracteres con una mayúscula y un número, e identificaciones y correos distintos. La ficha del cliente admite una identificación de 10 a 13 dígitos y un teléfono de al menos 10 dígitos que empiece por `09`.

1. Entra como administrador y crea un gestor y un cajero titular en **Usuarios**. En otro perfil del navegador, entra como gestor y registra al cajero suplente. Vuelve al perfil de administrador y aprueba al suplente en **Usuarios**.
2. Como gestor, abre **Asignación de turnos**, selecciona **Caja principal**, marca los dos cajeros y pulsa **Guardar asignación**. Crea para el titular un turno **Contratación de internet** (`AC`).
3. En otra sesión, entra como cajero titular y abre la caja en **Procesos de caja**. El suplente verá **Abierta en otra sesión**. El smoke reproduce dos aperturas simultáneas y comprueba las respuestas HTTP `204` y `409`. Como titular, registra una ficha ficticia en **Clientes**.
4. En **Procesos de caja**, inicia el turno `AC`, busca al cliente por identificación y selecciona el plan, la forma de pago y la fecha final. Pulsa **Registrar y finalizar turno** y comprueba el estado **Atendido**. Con un token de cajero, puedes consultar el contrato en Swagger o Postman mediante `GET /api/contracts?clientId={id}`.
5. Como gestor, asigna un turno **Cambio de servicio** (`CS`). Como cajero, inícialo y elige el contrato y un plan de distinta velocidad. Consulta ambos contratos antes de ejecutar otro trámite. El original queda `SUS` y el nuevo `REN`. El nuevo referencia al anterior y conserva su fecha final.
6. Para probar el cuarto rol, abre **Olvidé mi contraseña** en una sesión independiente y usa el correo ficticio de la ficha. En Mailpit, abre el enlace, define la contraseña e ingresa con el nombre de usuario que indica el mensaje. Como administrador, abre **Indicadores** y usa el filtro de fechas para revisar los turnos de la demostración.

La [colección de Postman](Postman/Caja.postman_collection.json) completa el recorrido con cobro, corrección y anulación de un comprobante, cambio de forma de pago y cancelación de contrato.

## Estructura del proyecto

| Dónde | Qué encontrarás |
|---|---|
| [Backend](Backend/README.md) | ASP.NET Core 10, políticas de dominio, Dapper, PostgreSQL y seguridad |
| [Frontend](Frontend/README.md) | Angular, módulos por ruta, protección de pantallas e importación CSV |
| [Postman](Postman/Caja.postman_collection.json) | Colección importable de la API |
| [Migraciones SQL](Backend/Database/) | Esquema, datos iniciales y función de numeración de turnos |
| [Prueba funcional](qa/smoke.py) | Flujo por los cuatro roles, solicitudes simultáneas y rollback |
| [Prueba en navegador](qa/ui_operations.py) | Gestor y cajero operando el frontend con Chromium |
| [Uso de IA](AI/skills/) | Skills de revisión de entrega y pruebas automatizadas |

## Verificación reproducible

Usa una instalación de demostración. Las pruebas crean registros ficticios y Mailpit conserva los mensajes de recuperación generados durante la prueba. En PowerShell, desde la raíz:

```powershell
python qa/smoke.py --mailpit-url http://localhost:8025
```

Ingresa el usuario del paso 3 y su contraseña vigente cuando el script los solicite. La contraseña se escribe con entrada oculta.

El 1 de diciembre de 2026 se verificó en Windows con Docker Desktop y el motor Linux. Los cuatro servicios quedaron arriba, PostgreSQL reportó `healthy` y el proxy devolvió `{"status":"ok"}`.

| Prueba | Resultado observado |
|---|---|
| `qa/smoke.py` con Mailpit | Código `0`. Cuatro roles, recuperación con enlace de un solo uso, apertura simultánea, importación atómica y reintento de un cobro rechazado. |
| Colección Postman con Newman | Código `0`. **110 solicitudes, 131 aserciones y 0 fallos**. |
| `qa/ui_operations.py` con Playwright y Chromium | Código `0`. Asignación, cinco trámites, importación CSV y bloqueo de la ruta de indicadores para el cajero. |

Para repetir la colección en Postman, impórtala, configura `adminUsername` y `adminPassword` como valores locales con las credenciales de tu `.env` y ejecuta todas las carpetas en orden con una iteración.

### Pruebas de la revisión

Con el SDK .NET 10, Node 24, Python y Docker Desktop con motor Linux, ejecuta desde la raíz:

```powershell
dotnet publish Backend/Caja.Api.csproj -c Release
dotnet test Backend.Tests/Caja.Api.Tests.csproj -c Release
npm.cmd --prefix Frontend ci
npm.cmd --prefix Frontend test
npm.cmd --prefix Frontend run build
```

Para las pruebas de integración, instala Newman en un directorio temporal, prepara Playwright y utiliza el ejecutor de la revisión:

```powershell
$env:QA_NEWMAN_DIR = Join-Path ([IO.Path]::GetTempPath()) ('caja-newman-' + [guid]::NewGuid())
npm.cmd --prefix $env:QA_NEWMAN_DIR install --no-audit --no-fund newman@6.2.3
$cajaVenv = Join-Path ([IO.Path]::GetTempPath()) ('caja-python-' + [guid]::NewGuid())
python -m venv $cajaVenv
$cajaPython = Join-Path $cajaVenv 'Scripts/python.exe'
& $cajaPython -m pip install playwright==1.58.0
& $cajaPython -m playwright install chromium
& $cajaPython qa/run_integration.py
```

El ejecutor usa puertos dedicados (`14200`, `18080` y `18025`), credenciales generadas y un volumen por escenario. Prueba la actualización desde la entrega aprobada y el arranque en una base vacía. Ejecuta los controles de acceso, el smoke con Mailpit, todas las colecciones Newman y Chromium. Los volúmenes se conservan al detener los proyectos de prueba. El [workflow de GitHub Actions](.github/workflows/compose.yml) está configurado para ejecutar esta misma secuencia además de las compilaciones y pruebas unitarias.

El 2 de diciembre de 2026 pasaron las compilaciones de producción, 44 pruebas de .NET y 10 de Angular. Con PostgreSQL y Mailpit portátiles en Windows pasaron ambas rutas de migración, los controles de acceso, el smoke y Chromium. Newman ejecutó 110 solicitudes y 131 aserciones sin fallos. El arranque de la revisión en Docker Desktop quedó pendiente por un error de su almacén de imágenes. CI está configurado y queda pendiente de ejecución para estos cambios.

## Decisiones de diseño

- Se usa el patrón de diseño orientado al dominio en el ciclo de vida de contratos y en las reglas de turnos. La API es un monolito modular. Los cinco trámites tienen operaciones con nombres concretos y comparten el control transaccional de atención.
- Los números de turno se reinician por tipo y día de Ecuador continental. La función de PostgreSQL serializa el correlativo. El esquema permite dos cajeros asignados, y una única sesión operadora por caja.
- El archivo de carga es CSV UTF-8, una de las opciones del enunciado. En el navegador se analiza el archivo y en el servidor se comprueba y confirma el lote en una transacción.
- La cuenta cliente está vinculada a la ficha. Para el primer acceso usa el correo, sin distribuir contraseñas comunes.
- El esquema del enunciado es orientativo. La colección cubre las operaciones REST de las entidades de negocio y el acceso de usuarios. Las tablas auxiliares, como menús, sesiones y correlativos, se ejercitan a través de los flujos que las usan.
- El quinto fallo consecutivo bloquea el acceso a la cuenta durante quince minutos y revoca sus sesiones. La recuperación de contraseña limpia el bloqueo. Los permisos de cada pantalla se consultan en PostgreSQL y pueden administrarse desde **Menú por rol**.
