# Backend · Mesa de caja

La API usa ASP.NET Core 10, Dapper y PostgreSQL 17. La aplicación arranca en `Program.cs`, registra autenticación, auditoría y grupos de rutas, aplica el esquema y crea el administrador inicial si aún no existe. Puedes ejecutar toda la aplicación con los comandos del [README de la raíz](../README.md).

## Localizar un cambio

| Responsabilidad | Archivo o directorio | Punto de entrada |
|---|---|---|
| Autenticación y autorización | `Identity/IdentityModule.cs` | `AddIdentityServices` y `MapIdentity` |
| Ingreso, menú, recuperación y cierre | `Application/Identity/AccountAccess.cs` | `LoginAsync`, `ForgotAsync`, `ResetAsync`, `LogoutAsync` |
| Alta de usuarios y aprobación | `Application/Identity/UserDirectory.cs` | `CreateStaffAsync` y `ChangeStatusAsync` |
| Cifrado y búsqueda exacta | `Infrastructure/Identity/Privacy.cs` | `Encrypt`, `BlindIndex`, `Issue` |
| Caja y turno | `Application/Operations/` | `OperationsService` y `OperationsAccess` |
| Reglas de atención y contrato | `Domain/` | `TicketRules`, `BusinessRules`, `ServiceContract` |
| Clientes, catálogos, contratos y pagos | `Application/Business/` | `Clients`, `Catalogs`, `Contracts` y `Payments` |
| Indicadores | `Application/Operations/IndicatorService.cs` | `Welcome` y `Dashboard` |
| Migraciones, errores y auditoría | `Hosting/` | `DbSchema.ApplyAsync`, `ApiErrors` y `ApiAudit` |

## Qué sucede al tramitar un contrato

Los endpoints traducen HTTP y verifican el rol y el permiso activo. Los casos de uso coordinan reglas de dominio y puertos de persistencia. PostgreSQL, Dapper, la criptografía y el correo se implementan en `Infrastructure/`.

Para tramitar un contrato, la unidad de trabajo comprueba la sesión de caja, el cajero asignado, el tipo de turno y su estado. En la misma conexión y transacción, el repositorio bloquea el contrato y guarda los cambios que valida `ServiceContract`. Un único commit de base de datos confirma el negocio y la atención. Un error revierte ambos.

El cobro pertenece al contrato. En `Application/Business/Payments.cs` se consulta, corrige o anula un comprobante. El importe original permanece en `payments` y cada ajuste queda registrado en `payment_adjustments` con el actor y la sesión. La sustitución conserva el cliente, la forma de pago y la fecha final, y genera una referencia al contrato anterior. La cancelación cambia el estado a CAN y fija la fecha de fin al día operativo.

## Identidad y datos

- El administrador inicial sale de la configuración `Bootstrap__*`. Un gestor puede proponer gestores y cajeros. La cuenta propuesta queda PENDING hasta ser aprobada.
- La contraseña se transforma con `PasswordHasher` de ASP.NET Core Identity y luego se cifra el verificador. Identificación y correo se cifran con AES-GCM. Sus índices HMAC permiten buscar por igualdad y exigir unicidad.
- El JWT se firma y se cifra en formato JWE. Incluye identificador de usuario, rol y sesión. La API valida criptografía, expiración y estado de la sesión en la base por petición. El token dura una hora. Los enlaces de recuperación duran veinte minutos y se consumen una sola vez.
- Cinco fallos consecutivos bloquean el login durante quince minutos y revocan las sesiones. Un acceso correcto antes del umbral o una recuperación correcta limpia el contador. El estado administrativo y el limitador de solicitudes conservan sus funciones.
- El middleware de autenticación valida la sesión y los endpoints protegidos consultan `role_menu.active` para la ruta de la funcionalidad. Al retirar **Indicadores**, `GET /api/dashboard` responde `403` con el token anterior. Al reactivar la opción, el mismo token vuelve a funcionar mientras su sesión sea válida.
- Serilog escribe JSON en la salida del proceso. Las operaciones de escritura registran ruta, método, actor, resultado y referencia de petición. Los fallos de acceso generan alertas. Las trazas operativas evitan incluir cuerpos, tokens, correos y contraseñas.

## SQL y evolución

Los scripts de [Database](Database/) se incrustan en el ensamblado. `schema_history` registra el checksum de cada script aplicado. Para cambiar un esquema instalado añade un script con el siguiente número. El arranque utiliza un bloqueo transaccional para serializar la aplicación de migraciones.

La función exigida se llama `ops_next_ticket_code` y está completa en [02_operations.sql](Database/02_operations.sql). Se invoca en la creación de turnos y en el cambio de tipo. La clave por fecha y tipo, la actualización atómica del contador y la unicidad del código diario evitan la duplicación.

## Desarrollo y depuración

```sh
dotnet restore Backend/Caja.Api.csproj
dotnet publish Backend/Caja.Api.csproj -c Release
dotnet test Backend.Tests/Caja.Api.Tests.csproj -c Release
docker compose up -d --build
docker compose logs -f api
```

Para depurar directamente desde el IDE, apunta `ConnectionStrings__Caja` a tu PostgreSQL local, configura las variables de la tabla y usa `dotnet run --project Backend --urls http://localhost:8080`. Compose expone la base de datos solo en su propia red; una API ejecutada en el host necesita una conexión accesible desde el host.

| Variable | Contenido |
|---|---|
| `ConnectionStrings__Caja` | Host, puerto, base de datos, usuario y contraseña del servidor PostgreSQL |
| `Security__MasterKey` | 32 bytes aleatorios en Base64; el instalador la crea en `.env` |
| `Bootstrap__Username/Password/Email/Identification` | Valores iniciales del administrador, leídos cuando aún no existe |
| `Smtp__Host/Port/From/PublicUrl` | Servidor de correo, remitente y URL pública del frontend |
| `Smtp__Username/Password/EnableSsl` | Autenticación y TLS para un SMTP que los requiera |

Los nombres agrupados con barra representan variables independientes. Por ejemplo, `Smtp__Host` y `Smtp__Port`. La receta de Compose conecta Mailpit por SMTP dentro de la red de desarrollo.

Para experimentar con el contrato HTTP, abre [Swagger](http://localhost:8080/swagger). Ejecuta el login, copia solo el campo `token`, pulsa **Authorize** y pega su valor. Compara los resultados con la [colección de Postman](../Postman/Caja.postman_collection.json).
