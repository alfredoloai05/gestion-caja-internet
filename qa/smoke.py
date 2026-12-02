#!/usr/bin/env python3

import argparse
import json
import os
import re
import secrets
import sys
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta
from getpass import getpass
from threading import Barrier
from time import monotonic, sleep
from urllib.error import HTTPError
from urllib.parse import parse_qs, quote, urlparse
from urllib.request import Request, urlopen


class Failed(Exception):
    pass


def verify(condition, explanation):
    if not condition:
        raise Failed(explanation)


def request_json(method, url, body=None, token=None):
    headers = {"Accept": "application/json"}
    content = None
    if body is not None:
        headers["Content-Type"] = "application/json"
        content = json.dumps(body).encode()
    if token:
        headers["Authorization"] = "Bearer " + token
    request = Request(url, data=content, headers=headers, method=method)
    try:
        response = urlopen(request, timeout=20)
    except HTTPError as exc:
        response = exc
    with response:
        raw = response.read().decode()
        try:
            return response.status, json.loads(raw) if raw else None
        except ValueError:
            return response.status, None


class Demo:
    def __init__(self, url, mailpit):
        self.url = url.rstrip("/")
        self.mailpit = mailpit.rstrip("/") if mailpit else None
        self.run_id = str(secrets.randbelow(9_000_000_000) + 1_000_000_000)
        self.password = "Demo9-" + secrets.token_hex(8)
        self.sessions = {}

    def call(self, method, path, actor=None, body=None, statuses=(200, 201, 204)):
        status, result = request_json(method, self.url + path, body, self.sessions.get(actor))
        if status not in statuses:
            msg = (result.get("message") or result.get("detail") or "") if isinstance(result, dict) else ""
            raise Failed(
                f"{method} {path.split('?')[0]} como {actor or 'anónimo'}: HTTP {status}, se esperaba {statuses}. {msg}"
            )
        return result

    def login(self, key, username, password, role):
        session = self.call(
            "POST", "/auth/login", body={"username": username, "password": password}, statuses=(200,)
        )
        verify(session["user"]["role"] == role, f"Rol inesperado en sesión {key}")
        verify(len(session["token"].split(".")) == 5, "El token emitido no tiene el formato compacto JWE")
        verify(bool(session["menu"]), f"El rol {role} no recibió menú")
        self.sessions[key] = session["token"]
        return session["user"]["id"]

    def user(self, prefix, role, suffix):
        return {
            "username": prefix + self.run_id,
            "password": self.password,
            "role": role,
            "identification": self.run_id + suffix,
            "email": f"{prefix}{self.run_id}@example.test",
        }

    def client(self, suffix):
        return {
            "firstName": "Ana",
            "lastName": "Prueba",
            "identification": self.run_id + suffix,
            "email": f"cliente{self.run_id}{suffix}@example.test",
            "phone": "0990123456",
            "address": "Avenida Universitaria y Mercadillo",
            "addressReference": "Al lado de la biblioteca municipal",
            "active": True,
        }

    def recover(self, customer):
        self.call(
            "POST", "/auth/forgot-password", body={"username": customer["email"]}, statuses=(200, 202, 204)
        )
        deadline = monotonic() + 25
        message = None
        while monotonic() < deadline:
            status, results = request_json(
                "GET", self.mailpit + "/api/v1/search?query=" + quote("to:" + customer["email"])
            )
            verify(status == 200, f"Mailpit respondió HTTP {status}")
            if results["messages"]:
                msg_id = results["messages"][0]["ID"]
                status, message = request_json("GET", self.mailpit + "/api/v1/message/" + quote(msg_id))
                verify(status == 200, "Mailpit no devolvió el cuerpo del correo")
                break
            sleep(0.3)
        verify(message is not None, "No llegó el correo de recuperación a Mailpit")
        message_text = message.get("Text") or ""
        match = re.search(r"https?://[^\s<>\"]+", message_text)
        verify(match, "El correo de recuperación no contiene la URL")
        query = parse_qs(urlparse(match.group(0)).query)
        verify(query.get("token"), "La URL de recuperación carece de token")
        password = "Cambio9-" + secrets.token_hex(7)
        data = {"token": query["token"][0], "password": password}
        self.call("POST", "/auth/reset-password", body=data)
        self.call("POST", "/auth/reset-password", body=data, statuses=(400, 401, 409))
        name = re.search(r"Tu nombre de usuario es ([A-Za-z0-9]+)", message_text)
        verify(name, "El correo no indica el usuario generado para el cliente")
        return name.group(1), password


def ticket(demo, box, cashier, kind):
    data = {"boxId": box, "cashierId": cashier, "type": kind}
    result = demo.call("POST", "/tickets", "manager", data)
    ticket_id = result["id"]
    detail = demo.call("GET", f"/tickets/{ticket_id}", "cashier")
    verify(
        bool(re.fullmatch(kind + r"[0-9]{4}", detail["code"])), "Prefijo o correlativo de turno incorrecto"
    )
    return ticket_id


def start(demo, box, cashier, kind):
    turn_id = ticket(demo, box, cashier, kind)
    demo.call("POST", f"/tickets/{turn_id}/start", "cashier")
    return turn_id


def exclusive_access(demo, box):
    barrier = Barrier(2)

    def open_at_once(actor):
        barrier.wait(timeout=10)
        code, _ = request_json("POST", demo.url + f"/boxes/{box}/open", token=demo.sessions[actor])
        return actor, code

    with ThreadPoolExecutor(max_workers=2) as pool:
        results = dict(pool.map(open_at_once, ("cashier", "reserve")))
    verify(
        sorted(results.values()) == [204, 409],
        f"Dos peticiones simultáneas de apertura debían producir 204 y 409, recibidas {results}",
    )
    if results["reserve"] == 204:
        demo.call("POST", f"/boxes/{box}/close", "reserve")
        demo.call("POST", f"/boxes/{box}/open", "cashier")


def run(demo, admin_name, admin_password):
    demo.login("admin", admin_name, admin_password, "ADMIN")
    manager = demo.user("gestor", "GESTOR", "01")
    demo.call("POST", "/users", "admin", manager)
    demo.login("manager", manager["username"], demo.password, "GESTOR")
    cashier = demo.user("caja", "CAJERO", "02")
    requested = demo.call("POST", "/users", "manager", cashier)
    cashier_id = requested["id"]
    verify(requested["status"] == "PENDING", "Un alta de gestor requiere aprobación")
    demo.call(
        "POST",
        "/auth/login",
        body={"username": cashier["username"], "password": demo.password},
        statuses=(401, 403),
    )
    demo.call("POST", f"/users/{cashier_id}/approve", "manager", statuses=(403,))
    pending = demo.call("GET", "/welcome", "manager")["pendingUsers"]
    verify(
        any(user["id"] == cashier_id for user in pending), "El usuario pendiente no aparece en la bienvenida"
    )
    demo.call("POST", f"/users/{cashier_id}/approve", "admin")
    demo.login("cashier", cashier["username"], demo.password, "CAJERO")
    reserve = demo.user("suplen", "CAJERO", "03")
    reserve_id = demo.call("POST", "/users", "admin", reserve)["id"]
    demo.login("reserve", reserve["username"], demo.password, "CAJERO")
    demo.call("GET", "/dashboard", "cashier", statuses=(403,))
    print("✓ Registro, aprobación, sesión cifrada y permisos")

    box = demo.call("POST", "/boxes", "admin", {"name": "Caja de prueba " + demo.run_id})["id"]
    third = demo.user("cajero", "CAJERO", "04")
    third_id = demo.call("POST", "/users", "admin", third)["id"]
    demo.call(
        "PUT",
        f"/boxes/{box}/cashiers",
        "manager",
        {"cashierIds": [cashier_id, reserve_id, third_id]},
        statuses=(400, 409),
    )
    demo.call("PUT", f"/boxes/{box}/cashiers", "manager", {"cashierIds": [cashier_id, reserve_id]})
    assigned = demo.call("GET", f"/boxes/{box}", "manager")
    verify(
        set(assigned["cashierIds"]) == {cashier_id, reserve_id}, "La ficha de caja no refleja su asignación"
    )
    exclusive_access(demo, box)
    visible = {row["id"]: row for row in demo.call("GET", "/boxes", "cashier")}
    verify(
        visible[box]["operatorId"] == cashier_id and visible[box]["ownedBySession"],
        "El listado de cajas no refleja quién tiene la sesión",
    )
    other_view = demo.call("GET", f"/boxes/{box}", "reserve")
    verify(
        other_view["operatorId"] == cashier_id and not other_view["ownedBySession"],
        "El suplente no es el titular de la sesión activa",
    )
    demo.call("POST", "/clients", "reserve", demo.client("99"), statuses=(403, 409))
    print("✓ Límite de dos cajeros y apertura exclusiva bajo concurrencia")

    customer = demo.client("05")
    client = demo.call("POST", "/clients", "cashier", customer)
    demo.call("POST", "/clients", "cashier", customer, statuses=(400, 409))
    other = demo.client("06")
    demo.call(
        "POST", "/clients/import", "cashier", [other, {**demo.client("07"), "phone": "123"}], statuses=(400,)
    )
    found = demo.call("GET", "/clients?identification=" + other["identification"], "cashier")
    verify(found == [], "La importación inválida dejó filas parciales")
    demo.call("POST", "/clients/import", "cashier", [other, demo.client("07")])
    found = demo.call("GET", "/clients?identification=" + customer["identification"], "cashier")
    verify(
        [c["id"] for c in found] == [client["id"]],
        "La búsqueda por identificación no devuelve una coincidencia única",
    )
    if demo.mailpit:
        username, password = demo.recover(customer)
        demo.login("client", username, password, "CLIENTE")
        demo.call("GET", "/welcome", "client")
        demo.call("GET", "/clients", "client", statuses=(403,))
        print("✓ Recuperación real vía Mailpit, token de un solo uso y acceso CLIENTE")
    print("✓ Clientes, identificación única e importación atómica")

    services = demo.call("GET", "/services", "cashier")
    methods = demo.call("GET", "/payment-methods", "cashier")
    s1 = next(s for s in services if s.get("active", True))
    s2 = next(s for s in services if s.get("active", True) and s["speedMbps"] != s1["speedMbps"])
    m1, m2 = [m for m in methods if m.get("active", True)][:2]
    turn = start(demo, box, cashier_id, "AC")
    end_date = str(date.today() + timedelta(days=365))
    params = {
        "turnId": turn,
        "clientId": client["id"],
        "serviceId": s1["id"],
        "paymentMethodId": m1["id"],
        "endDate": end_date,
    }
    contract = demo.call("POST", "/contracts", "cashier", params)
    old_id = contract["id"]
    demo.call("POST", "/contracts", "cashier", params, statuses=(400, 409))
    turn = start(demo, box, cashier_id, "PS")
    demo.call(
        "POST", f"/contracts/{old_id}/payments", "cashier", {"turnId": turn, "amount": 0}, statuses=(400,)
    )
    demo.call("POST", f"/contracts/{old_id}/payments", "cashier", {"turnId": turn, "amount": 15.50})
    payments = demo.call("GET", f"/payments?contractId={old_id}", "cashier")
    verify(
        len(payments) == 1 and payments[0]["amount"] == 15.50, "El pago se duplicó o el importe es incorrecto"
    )

    receipt_url = f"/payments/{payments[0]['id']}"
    demo.call("POST", f"/boxes/{box}/close", "cashier")
    demo.call("POST", f"/boxes/{box}/open", "reserve")
    demo.call("PUT", receipt_url, "reserve", {"amount": 17}, statuses=(403,))
    demo.call("POST", f"/boxes/{box}/close", "reserve")
    demo.call("POST", f"/boxes/{box}/open", "cashier")
    corrected = demo.call("PUT", receipt_url, "cashier", {"amount": 17})
    verify(
        corrected["originalAmount"] == 15.5 and corrected["amount"] == 17,
        "La corrección perdió el importe original",
    )
    demo.call("DELETE", receipt_url, "cashier", statuses=(204,))
    voided = demo.call("GET", receipt_url, "cashier")
    verify(
        not voided["active"] and len(voided["history"]) >= 2,
        "La anulación del comprobante tiene que quedar en su historial",
    )

    turn = start(demo, box, cashier_id, "FP")
    demo.call(
        "PUT", f"/contracts/{old_id}/payment-method", "cashier", {"turnId": turn, "paymentMethodId": m2["id"]}
    )
    turn = start(demo, box, cashier_id, "CS")
    renewed = demo.call(
        "POST", f"/contracts/{old_id}/replace", "cashier", {"turnId": turn, "serviceId": s2["id"]}
    )
    current = renewed["id"]
    original = demo.call("GET", f"/contracts/{old_id}", "cashier")
    replaced = demo.call("GET", f"/contracts/{current}", "cashier")
    verify(
        original["status"] == "SUS" and replaced["status"] == "REN", "Estados incorrectos tras la sustitución"
    )
    verify(
        replaced["previousContractId"] == old_id
        and replaced["endDate"] == end_date
        and replaced["paymentMethodId"] == m2["id"],
        "La renovación no conservó el vínculo, la fecha fin o la forma de pago",
    )
    turn = start(demo, box, cashier_id, "CC")
    demo.call("DELETE", f"/contracts/{current}?turnId={turn}", "cashier")
    verify(
        demo.call("GET", f"/contracts/{current}", "cashier")["status"] == "CAN",
        "No cambió el estado del contrato a CAN",
    )
    actors = ["manager", "cashier"]
    if demo.mailpit:
        actors.append("client")
    for who in actors:
        verify(
            demo.call("GET", "/welcome", who)["attendedToday"] == 5,
            "El contador de " + who + " no refleja cinco turnos",
        )
    demo.call("GET", "/dashboard", "admin")
    print("✓ Cinco tipos de atención, historial de contratos, cobro único y métricas")

    demo.call("DELETE", f"/clients/{client['id']}", "cashier")
    demo.call("POST", f"/boxes/{box}/close", "cashier")
    demo.call("POST", f"/boxes/{box}/open", "reserve")
    demo.call("POST", f"/boxes/{box}/close", "reserve")
    demo.call("PATCH", f"/users/{reserve_id}/status", "admin", {"status": "BLOCKED"})
    demo.call("GET", "/auth/me", "reserve", statuses=(401, 403))
    demo.call("POST", "/auth/logout", "cashier")
    demo.call("GET", "/auth/me", "cashier", statuses=(401,))
    print("✓ Relevo, baja lógica y revocación de sesiones")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base-url", default="http://localhost:4200/api")
    parser.add_argument("--admin", default=os.getenv("QA_ADMIN_USER"))
    parser.add_argument(
        "--mailpit-url", help="Ej. http://localhost:8025; comprueba correo, recuperación y sesión CLIENTE"
    )
    args = parser.parse_args()
    username = args.admin or input("Usuario administrador: ")
    password = os.getenv("QA_ADMIN_PASSWORD") or getpass("Clave del administrador: ")
    demo = Demo(args.base_url, args.mailpit_url)
    print(f"Ejecución de demostración {demo.run_id}")
    try:
        run(demo, username, password)
    except (Failed, OSError, KeyError, StopIteration, ValueError) as exc:
        print(f"FALLÓ: {exc}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
