CREATE TABLE IF NOT EXISTS app_users (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    username text NOT NULL,
    role text NOT NULL CHECK (role IN ('ADMIN','GESTOR','CAJERO','CLIENTE')),
    status text NOT NULL CHECK (status IN ('ACTIVE','PENDING','BLOCKED','INACTIVE','DELETED')),
    password_hash_enc text NOT NULL,
    identification_enc text NOT NULL,
    identification_idx text NOT NULL UNIQUE,
    email_enc text NOT NULL,
    email_idx text NOT NULL UNIQUE,
    created_by integer REFERENCES app_users(id),
    approved_by integer REFERENCES app_users(id),
    approved_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS uq_app_users_username ON app_users(lower(username));
CREATE TABLE IF NOT EXISTS auth_sessions (
    id uuid PRIMARY KEY,
    user_id integer NOT NULL REFERENCES app_users(id),
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz
);
CREATE INDEX IF NOT EXISTS ix_auth_sessions_user ON auth_sessions(user_id);
CREATE TABLE IF NOT EXISTS password_resets (
    token_hash text PRIMARY KEY,
    user_id integer NOT NULL REFERENCES app_users(id),
    expires_at timestamptz NOT NULL,
    consumed_at timestamptz
);
CREATE INDEX IF NOT EXISTS ix_password_resets_user ON password_resets(user_id);
CREATE TABLE IF NOT EXISTS role_menu (
    role text NOT NULL,
    label text NOT NULL,
    path text NOT NULL,
    position integer NOT NULL,
    PRIMARY KEY(role,path)
);
INSERT INTO role_menu(role,label,path,position) VALUES
    ('ADMIN','Bienvenida','/welcome',1),
    ('ADMIN','Indicadores','/dashboard',2),
    ('ADMIN','Usuarios','/users',3),
    ('ADMIN','Cajas','/assignments',4),
    ('GESTOR','Bienvenida','/welcome',1),
    ('GESTOR','Usuarios','/users',2),
    ('GESTOR','Asignación de turnos','/assignments',3),
    ('CAJERO','Bienvenida','/welcome',1),
    ('CAJERO','Procesos de caja','/cash',2),
    ('CAJERO','Clientes','/clients',3),
    ('CLIENTE','Bienvenida','/welcome',1)
ON CONFLICT(role,path) DO UPDATE SET label=excluded.label,position=excluded.position;
