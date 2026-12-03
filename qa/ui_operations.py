
import datetime
import json
import os
import secrets
import urllib.request

from playwright.sync_api import expect, sync_playwright


BASE = os.getenv("QA_BASE_URL", "http://localhost:4200").rstrip("/")


def api(path, payload=None, token=None, method=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = "Bearer " + token
    data = json.dumps(payload).encode() if payload is not None else None
    request = urllib.request.Request(BASE + "/api" + path, data, headers, method=method)
    with urllib.request.urlopen(request, timeout=15) as response:
        return json.load(response)


def create_fixtures():
    admin = api("/auth/login", {"username": os.environ["QA_ADMIN_USER"], "password": os.environ["QA_ADMIN_PASSWORD"]})
    suffix = str(secrets.randbelow(10 ** 8)).zfill(8)
    password = "Demo1" + secrets.token_hex(6)
    names = {}
    for index, role in enumerate(("GESTOR", "CAJERO"), 1):
        name = role.lower() + suffix
        api("/users", {"username": name, "password": password, "role": role,
                       "identification": "8" + str(index) + suffix, "email": name + "@example.test"}, admin["token"])
        names[role] = name
    box = "Caja UI " + suffix
    api("/boxes", {"name": box}, admin["token"])
    return names, password, box, "83" + suffix


def login(page, user, password):
    page.goto(BASE + "/login")
    page.locator("#username").fill(user)
    page.locator("#password").fill(password)
    page.get_by_role("button", name="Ingresar").click()
    page.wait_for_url("**/welcome")


def check_menu(browser):
    username = os.environ["QA_ADMIN_USER"]
    password = os.environ["QA_ADMIN_PASSWORD"]
    page = browser.new_page()
    login(page, username, password)
    token = api("/auth/login", {"username": username, "password": password})["token"]
    entry = next(item for item in api("/admin/menu", token=token)
                 if item["role"] == "ADMIN" and item["path"] == "/dashboard")
    heading = page.get_by_role("heading", name="Panel de indicadores")
    page.goto(BASE + "/dashboard")
    expect(heading).to_be_visible()
    try:
        api("/admin/menu/ADMIN", {**entry, "active": False}, token, "PUT")
        page.reload()
        page.wait_for_url("**/welcome")
        expect(page.get_by_role("link", name=entry["label"], exact=True)).to_have_count(0)
        page.goto(BASE + "/dashboard")
        page.wait_for_url("**/welcome")
    finally:
        api("/admin/menu/ADMIN", entry, token, "PUT")
    page.goto(BASE + "/dashboard")
    expect(heading).to_be_visible()
    page.close()
    print("OK menú actualizado en la misma sesión, URL directa y recarga")


def run():
    names, password, box, document = create_fixtures()
    with sync_playwright() as pw:
        executable = os.getenv("CHROMIUM_BIN")
        browser = pw.chromium.launch(executable_path=executable)
        manager = browser.new_page()
        cashier = browser.new_page()
        errors = []
        for page in (manager, cashier):
            page.on("pageerror", lambda err: errors.append(str(err)))
            page.on("dialog", lambda dialog: dialog.accept())
            page.set_default_timeout(12000)

        login(manager, names["GESTOR"], password)
        manager.goto(BASE + "/assignments")
        team = manager.locator("section").filter(has=manager.get_by_role("heading", name="Cajeros por caja"))
        team.get_by_role("combobox").select_option(label=box)
        team.get_by_role("checkbox", name=names["CAJERO"]).check()
        team.get_by_role("button", name="Guardar asignación").click()
        expect(manager.get_by_text("Asignación guardada.", exact=True)).to_be_visible()
        form = manager.locator("section").filter(has=manager.get_by_role("heading", name="Nuevo turno"))
        form.locator('[formcontrolname="boxId"]').select_option(label=box)
        form.locator('[formcontrolname="cashierId"]').select_option(label=names["CAJERO"])
        attention = {"AC": "Contratación de internet", "PS": "Pago de servicio", "CS": "Cambio de servicio",
                     "FP": "Cambio de forma de pago", "CC": "Cancelación de contrato"}
        for label in attention.values():
            form.locator('[formcontrolname="type"]').select_option(label=label)
            with manager.expect_response(lambda response: response.url.endswith("/api/tickets") and response.request.method == "POST") as result:
                form.get_by_role("button", name="Asignar turno").click()
            assert result.value.ok, result.value.status
            expect(manager.get_by_role("row").filter(has_text=label).filter(has_text=box)).to_have_count(1)
        print("OK gestor asigna un cajero y cinco turnos por tipo")

        login(cashier, names["CAJERO"], password)
        cashier.goto(BASE + "/cash")
        my_box = cashier.get_by_role("row").filter(has_text=box)
        my_box.get_by_role("button", name="Abrir caja").click()
        expect(my_box.get_by_text("Abierta por ti")).to_be_visible()

        def start(kind):
            queue = cashier.locator("section").filter(has=cashier.get_by_role("heading", name="Turnos pendientes"))
            queue.get_by_role("row").filter(has_text=attention[kind]).get_by_role("button", name="Iniciar atención").click()
            expect(cashier.get_by_role("heading", level=2).filter(has_text=attention[kind])).to_be_visible()

        def lookup():
            cashier.get_by_label("Identificación del cliente").fill(document)
            cashier.get_by_role("button", name="Buscar cliente").click()

        def finish():
            cashier.get_by_role("button", name="Registrar y finalizar turno").click()
            expect(cashier.get_by_text("Operación registrada.", exact=False)).to_be_visible()
            expect(cashier.get_by_label("Identificación del cliente")).to_have_count(0)

        start("AC")
        lookup()
        cashier.get_by_role("link", name="Registrar cliente").click()
        expect(cashier.get_by_role("heading", name="Registrar cliente")).to_be_visible()
        client = cashier.locator("section").filter(has=cashier.get_by_role("heading", name="Registrar cliente"))
        expect(client.locator('[formcontrolname="identification"]')).to_have_value(document)
        fields = {"firstName": "Persona", "lastName": "Prueba", "email": "prueba" + document + "@example.test",
                  "phone": "0999999999", "address": "Calle de prueba y avenida central",
                  "addressReference": "Frente a la entrada de la plaza central"}
        for field, value in fields.items():
            client.locator('[formcontrolname="' + field + '"]').fill(value)
        client.get_by_role("button", name="Registrar cliente").click()
        cashier.get_by_role("link", name="Continuar en caja").click()
        expect(cashier.get_by_role("heading", name="Persona Prueba")).to_be_visible()
        cashier.locator('[formcontrolname="serviceId"]').select_option(index=1)
        cashier.locator('[formcontrolname="paymentMethodId"]').select_option(index=1)
        cashier.get_by_label("Fecha final del contrato").fill((datetime.date.today() + datetime.timedelta(days=360)).isoformat())
        finish()

        for kind in ("PS", "CS", "FP", "CC"):
            start(kind)
            lookup()
            expect(cashier.get_by_role("heading", name="Persona Prueba")).to_be_visible()
            if kind == "PS":
                cashier.get_by_label("Importe del pago").fill("19.90")
            if kind == "CS":
                cashier.locator('[formcontrolname="serviceId"]').select_option(index=1)
            if kind == "FP":
                cashier.locator('[formcontrolname="paymentMethodId"]').select_option(index=1)
            if kind == "CC":
                cashier.get_by_role("button", name="Cancelar contrato y finalizar turno").click()
                expect(cashier.get_by_label("Identificación del cliente")).to_have_count(0)
            else:
                finish()
        cashier.goto(BASE + "/clients")
        imported = "84" + document[2:]
        file_text = ("firstName,lastName,identification,email,phone,address,addressReference\n"
                     f'Andrea,Importada,{imported},csv{imported}@example.test,0998765432,'
                     '"Calle primera, a veinte metros del parque","Junto al ingreso principal de la plaza"')
        cashier.get_by_text("Importar clientes desde CSV", exact=True).click()
        cashier.locator('input[type="file"]').set_input_files({
            "name": "clientes.csv", "mimeType": "text/csv", "buffer": file_text.encode("utf-8")})
        cashier.get_by_role("button", name="Importar clientes").click()
        row = cashier.get_by_role("row").filter(has_text=imported)
        expect(row).to_be_visible()
        row.get_by_role("button", name="Editar").click()
        cashier.locator('[formcontrolname="lastName"]').fill("Actualizada")
        cashier.get_by_role("button", name="Guardar cambios").click()
        expect(row).to_contain_text("Andrea Actualizada")
        row.get_by_role("button", name="Desactivar").click()
        expect(row).to_contain_text("Inactivo")
        print("OK cajero importa CSV con un campo entrecomillado, modifica cliente y cambia estado")
        cashier.goto(BASE + "/cash")
        my_box.get_by_role("button", name="Cerrar caja").click()
        expect(my_box.get_by_text("Disponible")).to_be_visible()
        cashier.goto(BASE + "/dashboard")
        cashier.wait_for_url("**/welcome")
        assert not errors, errors
        check_menu(browser)
        browser.close()
        print("OK cajero registra cliente, contrata, cobra, sustituye servicio, cambia pago, cancela y cierra caja")
        print("OK el guard redirige al cajero que intenta abrir el dashboard de administrador")


if __name__ == "__main__":
    run()
