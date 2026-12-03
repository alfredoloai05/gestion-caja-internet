ALTER TABLE app_users
    ADD COLUMN failed_login_count integer NOT NULL DEFAULT 0 CHECK (failed_login_count BETWEEN 0 AND 5),
    ADD COLUMN login_locked_until timestamptz,
    ADD CONSTRAINT app_users_login_lock_consistency CHECK ((failed_login_count = 5) = (login_locked_until IS NOT NULL));

ALTER TABLE role_menu ADD COLUMN active boolean NOT NULL DEFAULT true;

INSERT INTO role_menu (role, label, path, position) VALUES ('ADMIN', 'Menú por rol', '/menu', 5)
ON CONFLICT (role, path) DO UPDATE SET active = true;
