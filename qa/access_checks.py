from concurrent.futures import ThreadPoolExecutor
from threading import Barrier

from smoke import Demo, request_json, verify


def check_access(api, mailpit, admin_name, admin_password, sql):
    demo = Demo(api, mailpit)
    demo.login("admin", admin_name, admin_password, "ADMIN")
    account = demo.user("acceso", "CAJERO", "31")
    actor = int(demo.call("POST", "/users", "admin", account)["id"])

    def login_response(username, password):
        status, body = request_json("POST", f"{api}/auth/login", {
            "username": username, "password": password,
        })
        return status, body.get("message") if isinstance(body, dict) else None

    wrong = "Fallo8-" + demo.run_id
    unknown = login_response("ausente" + demo.run_id, wrong)
    verify(unknown[0] == 401 and bool(unknown[1]), "La cuenta inexistente debe producir un error genérico")
    for _ in range(4):
        verify(login_response(account["username"], wrong) == unknown, "El error de login distingue cuentas")
    demo.login("cashier", account["username"], demo.password, "CAJERO")
    verify(sql(f"SELECT failed_login_count FROM app_users WHERE id={actor}") == "0",
           "El login válido no reinició el contador")
    verify(login_response(account["username"], wrong) == unknown, "El fallo posterior no devolvió el error genérico")
    demo.login("cashier", account["username"], demo.password, "CAJERO")

    def trigger_concurrent_lock():
        barrier = Barrier(5)

        def fail_at_once(_):
            barrier.wait(timeout=10)
            return login_response(account["username"], wrong)

        with ThreadPoolExecutor(max_workers=5) as pool:
            outcomes = list(pool.map(fail_at_once, range(5)))
        verify(all(outcome == unknown for outcome in outcomes), "Los fallos concurrentes cambiaron la respuesta pública")
        verify(sql(f"""
            SELECT failed_login_count=5 AND status='ACTIVE'
                   AND login_locked_until BETWEEN clock_timestamp()+interval '14 minutes'
                                             AND clock_timestamp()+interval '15 minutes'
            FROM app_users WHERE id={actor}
        """) == "t", "No se persistió un bloqueo de quince minutos separado del estado administrativo")
        verify(login_response(account["username"], demo.password) == unknown,
               "El bloqueo dejó entrar con la contraseña correcta")
        demo.call("GET", "/auth/me", "cashier", statuses=(401,))

    trigger_concurrent_lock()
    sql(f"UPDATE app_users SET login_locked_until=clock_timestamp()-interval '1 second' WHERE id={actor}")
    demo.login("cashier", account["username"], demo.password, "CAJERO")
    verify(sql(f"SELECT failed_login_count=0 AND login_locked_until IS NULL FROM app_users WHERE id={actor}") == "t",
           "El acceso tras la expiración no limpió el bloqueo")

    trigger_concurrent_lock()
    username, new_password = demo.recover(account)
    demo.login("recovered", username, new_password, "CAJERO")
    verify(login_response(username, demo.password) == unknown, "La contraseña anterior siguió funcionando")

    entry = next(row for row in demo.call("GET", "/admin/menu", "admin")
                 if row["role"] == "ADMIN" and row["path"] == "/dashboard")
    demo.call("GET", "/dashboard", "admin", statuses=(200,))
    try:
        demo.call("PUT", "/admin/menu/ADMIN", "admin", {**entry, "active": False})
        demo.call("GET", "/dashboard", "admin", statuses=(403,))
        profile = demo.call("GET", "/auth/me", "admin")
        verify("/dashboard" not in profile["permissions"], "El perfil sigue anunciando Indicadores")
        demo.call("GET", "/admin/menu", "admin")
    finally:
        demo.call("PUT", "/admin/menu/ADMIN", "admin", entry)
    demo.call("GET", "/dashboard", "admin", statuses=(200,))
    print("OK bloqueo concurrente, expiración, recuperación, revocación y permiso dinámico con el mismo token", flush=True)
