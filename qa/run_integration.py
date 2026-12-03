"""Pruebas contra proyectos Compose descartables en puertos distintos a la instalación habitual."""

import base64
import os
from pathlib import Path
import secrets
import subprocess
import sys
from tempfile import TemporaryDirectory
from time import monotonic, sleep
from urllib.error import URLError
from zipfile import ZipFile

from access_checks import check_access
from smoke import Failed, request_json, verify


ROOT = Path(__file__).resolve().parents[1]
BASE = "http://127.0.0.1:14200"
DIRECT_API = "http://127.0.0.1:18080/api"
MAILPIT = "http://127.0.0.1:18025"
DELIVERY = "c39a11e07d94594c94daeb01671944f214adeeae"
MIGRATIONS = (
    "01_identity", "02_operations", "03_business", "04_ticket_clients",
    "05_payment_adjustments", "06_identity_access",
)


def run(args, environment=None, capture=False):
    result = subprocess.run(args, check=True, cwd=ROOT, env=environment,
                            text=True, capture_output=capture)
    return result.stdout.strip() if capture else None


def wait_health(api):
    deadline = monotonic() + 90
    while monotonic() < deadline:
        try:
            status, data = request_json("GET", api + "/health")
            if status == 200 and data == {"status": "ok"}:
                return
        except (URLError, TimeoutError, ConnectionError):
            pass
        sleep(1)
    raise Failed("La API de pruebas no quedó disponible")


class Stack:
    def __init__(self, label, empty_env):
        self.name = f"caja-mejoras-{label}-{secrets.token_hex(4)}"
        password = "A1" + secrets.token_hex(11)
        self.env = dict(os.environ, DB_PASSWORD=secrets.token_hex(24),
                        MASTER_KEY=base64.b64encode(secrets.token_bytes(32)).decode(),
                        ADMIN_USER="admincaja1", ADMIN_PASSWORD=password,
                        ADMIN_EMAIL="admin@example.test", ADMIN_IDENTIFICATION="0990000001",
                        QA_ADMIN_USER="admincaja1", QA_ADMIN_PASSWORD=password,
                        QA_BASE_URL=BASE, QA_MAILPIT_URL=MAILPIT,
                        QA_BACKEND_CONTEXT="./Backend", PYTHONIOENCODING="utf-8",
                        COMPOSE_PROJECT_NAME=self.name)
        self.command = ["docker", "compose", "--env-file", str(empty_env),
                        "-p", self.name, "-f", "compose.yaml", "-f", "qa/compose.test.yaml"]

    def compose(self, *args, capture=False):
        return run([*self.command, *args], self.env, capture)

    def sql(self, statement):
        return self.compose("exec", "-T", "db", "psql", "-XAtq", "-v", "ON_ERROR_STOP=1",
                            "-U", "caja", "-d", "caja", "-c", statement, capture=True)

    def assert_migrations(self, count):
        migrations = self.sql("SELECT name FROM schema_history ORDER BY name").splitlines()
        verify(migrations == [f"Caja.Database.{migration}.sql" for migration in MIGRATIONS[:count]],
               f"Secuencia de migraciones inesperada en {self.name}")

    def check_lifecycle(self):
        self.compose("config", "--quiet")
        self.compose("up", "--build", "-d")
        wait_health(BASE + "/api")
        self.assert_migrations(6)
        print("OK seis migraciones desde una base vacía", flush=True)
        check_access(DIRECT_API, MAILPIT, self.env["ADMIN_USER"], self.env["ADMIN_PASSWORD"], self.sql)
        run([sys.executable, "qa/smoke.py", "--base-url", BASE + "/api", "--mailpit-url", MAILPIT], self.env)
        collections = sorted((ROOT / "Postman").glob("*.postman_collection.json"))
        verify(bool(collections), "Falta al menos una colección Postman")
        for collection in collections:
            run(["node", "qa/run_newman.cjs", str(collection)], self.env)
        run([sys.executable, "qa/ui_operations.py"], self.env)

    def check_upgrade(self, original_context):
        self.env["QA_BACKEND_CONTEXT"] = str(original_context)
        self.compose("up", "--build", "-d", "api")
        wait_health(DIRECT_API)
        self.assert_migrations(5)
        self.sql("INSERT INTO ops_boxes(name) VALUES ('Caja previa QA')")
        self.env["QA_BACKEND_CONTEXT"] = "./Backend"
        self.compose("up", "--build", "-d", "api")
        wait_health(DIRECT_API)
        self.assert_migrations(6)
        verify(self.sql("SELECT count(*) FROM ops_boxes WHERE name='Caja previa QA'") == "1",
               "El registro anterior no sobrevivió a la actualización")
        check_access(DIRECT_API, MAILPIT, self.env["ADMIN_USER"], self.env["ADMIN_PASSWORD"], self.sql)
        print("OK actualización desde la entrega con los registros previos conservados", flush=True)

    def __enter__(self):
        return self

    def __exit__(self, kind, value, traceback):
        try:
            if kind:
                self.compose("ps", "-a")
        finally:
            self.env["QA_BACKEND_CONTEXT"] = "./Backend"
            self.compose("down")
            print(f"Volumen de la prueba conservado: {self.name}_caja_pg", flush=True)


def main():
    if not os.environ.get("QA_NEWMAN_DIR"):
        raise Failed("Define QA_NEWMAN_DIR con la carpeta temporal donde instalaste Newman")
    with TemporaryDirectory(prefix="caja-mejoras-", dir=os.environ.get("QA_TEMP_ROOT")) as directory:
        temp = Path(directory)
        empty_env = temp / "compose.env"
        empty_env.touch()
        archive = temp / "entrega.zip"
        run(["git", "archive", "--format=zip", "-o", str(archive), DELIVERY, "Backend"])
        with ZipFile(archive) as source:
            source.extractall(temp)
        with Stack("entrega", empty_env) as stack:
            stack.check_upgrade(temp / "Backend")
        with Stack("vacia", empty_env) as stack:
            stack.check_lifecycle()


if __name__ == "__main__":
    try:
        main()
    except (Failed, subprocess.CalledProcessError, OSError) as error:
        print(f"FALLÓ: {error}", file=sys.stderr)
        sys.exit(1)
