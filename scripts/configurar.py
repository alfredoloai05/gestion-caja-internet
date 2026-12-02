"""Genera los secretos locales sin sobrescribir una configuración existente."""
import base64
import os
from pathlib import Path
import secrets

destino = Path(__file__).resolve().parents[1] / ".env"
valores = {
    "DB_PASSWORD": secrets.token_hex(24),
    "MASTER_KEY": base64.b64encode(secrets.token_bytes(32)).decode(),
    "ADMIN_USER": "admincaja1",
    "ADMIN_PASSWORD": "A1" + secrets.token_hex(11),
    "ADMIN_EMAIL": "admin@example.test",
    "ADMIN_IDENTIFICATION": "0990000001",
}
try:
    descriptor = os.open(destino, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
except FileExistsError:
    print("Ya tienes un archivo .env. Puedes consultar allí ADMIN_USER y ADMIN_PASSWORD.")
else:
    with os.fdopen(descriptor, "w", encoding="utf-8") as archivo:
        for nombre, valor in valores.items():
            archivo.write(f"{nombre}={valor}\n")
    print("Configuración creada. Abre .env para consultar ADMIN_USER y ADMIN_PASSWORD.")
