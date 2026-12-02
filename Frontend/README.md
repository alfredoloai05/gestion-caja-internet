# Frontend · Mesa de caja

Aplicación Angular 21 para administrar turnos, clientes y servicios de internet. Requiere Node 24 y npm para el desarrollo local. La compilación de producción se sirve con Nginx.

## Arranque

Desde la raíz del repositorio, configura las credenciales y levanta el entorno completo.

```bash
python scripts/configurar.py
docker compose up --build -d
```

Abre [la aplicación](http://localhost:4200). Para trabajar con recarga automática, ejecuta los siguientes comandos con la API disponible en el puerto 8080 y el puerto 4200 libre.

```bash
cd Frontend
npm ci
npm start
```

Si el frontend Docker ya ocupa el puerto 4200, puedes detener solo ese servicio con `docker compose stop web`, o usar `npm start -- --port 4300`. El enlace que se envía en el correo de recuperación usa la URL configurada en `Smtp__PublicUrl`.

```bash
npm run build
```

La compilación genera los archivos en `dist/caja/browser` y comprueba los tipos en clases y plantillas. En desarrollo, `proxy.conf.json` reenvía las peticiones a la API. En Docker, `nginx.conf` resuelve el servicio `api:8080`. Nginx también facilita la recarga directa de una ruta de Angular.

## Mapa de la aplicación

| Ruta | Acceso | Archivo para empezar |
| --- | --- | --- |
| `/login`, `/forgot-password`, `/reset-password` | Público | `src/app/access/access.module.ts` |
| `/welcome` | Todos los roles | `src/app/overview/welcome.module.ts` |
| `/dashboard` | Administrador | `src/app/overview/dashboard.module.ts` |
| `/users` | Administrador y gestor | `src/app/users/users.module.ts` |
| `/assignments` | Administrador para cajas, gestor para asignaciones | `src/app/operations/assignments.component.ts` |
| `/cash` | Cajero | `src/app/operations/cash.component.ts` |
| `/clients` | Cajero | `src/app/operations/clients.component.ts` |

`src/main.ts` arranca Angular, registra el interceptor y recupera la sesión con `GET /api/auth/me` al recargar la pestaña. `app.routes.ts` relaciona cada ruta con su módulo. El guard `roleGuard` de `core/auth.ts` decide qué pantalla puede abrirse y la API vuelve a verificar el rol en cada operación.

La respuesta del login contiene el usuario, sus opciones de menú y el token. `shell.component.html` dibuja la barra lateral a partir de esas opciones y se adapta a un menú desplegable en móvil. Las entradas provienen de la tabla `role_menu`. El token se guarda en `sessionStorage` por pestaña, se transmite únicamente a rutas relativas que comienzan con `/api/` y se revoca en el servidor al cerrar sesión.

`core/api.interceptor.ts` agrega la cabecera de autorización, lleva la cuenta de solicitudes pendientes y comunica fallos a `core/feedback.ts`. El contador permite mostrar el progreso mientras quede alguna petición activa. El diseño usa Bootstrap 5 como base y la hoja `src/styles.css` para los estilos compartidos. Operaciones mantiene sus reglas específicas en `operations/operations.css`.

## Cargas masivas

Guarda la hoja como CSV UTF-8 y conserva como texto los números de identificación y teléfono. La aplicación admite coma o punto y coma, comillas dobles y celdas entrecomilladas con saltos de línea. Las pantallas muestran los encabezados que espera cada importador. Usuarios permite descargar una plantilla. El navegador convierte las filas a JSON y la API valida y guarda el lote en una transacción.

## Comprobación del flujo

1. Ingresa como administrador y abre Indicadores. En las herramientas de desarrollo, filtra la pestaña Red por `dashboard` y cambia el período. Las fechas viajan en la consulta y la API recalcula los indicadores de actividad.
2. Crea un gestor e ingresa con él en otra sesión de navegador. Registra un cajero. El gestor lo verá pendiente y el administrador podrá aprobarlo en Usuarios.
3. Como gestor, asigna el cajero a una caja y crea un turno para contratación. Como cajero, abre la caja, registra un cliente y atiende el turno.
