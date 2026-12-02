---
name: revision-de-entrega
description: Comprueba el flujo de la prueba de caja, desde la asignación hasta el contrato y su evidencia de entrega.
---
# Revisión de la prueba de caja

1. Contrasta el PDF con los roles, los cinco tipos de atención y las rutas de los módulos Angular. Sigue la sustitución desde `CashComponent.submit` hasta `ServiceContract.Renew` y las escrituras.
2. Compila backend y frontend. Inicia el esquema en una base PostgreSQL vacía. Consulta Swagger y verifica la salud de la API por el proxy de la web.
3. Ejecuta la colección de Postman con un administrador de demostración y el buzón Mailpit. Revisa el resultado de cada aserción, incluyendo los rechazos esperados.
4. Ejecuta `qa/smoke.py` con el buzón habilitado. Confirma que solo una de las aperturas simultáneas se acepta y que un pago rechazado se puede corregir en el mismo turno.
5. Repite en el navegador el flujo del gestor y del cajero. Abre una ruta protegida con el rol incorrecto y comprueba adónde vuelve la aplicación.
6. Verifica que el paquete tenga ambos README, SQL, colección Postman y guía. Excluye credenciales locales, dependencias y productos de compilación. Comprueba que el historial Git se pueda recuperar.
