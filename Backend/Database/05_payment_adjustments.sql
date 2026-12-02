-- El comprobante conserva el importe original. Cada corrección o anulación añade un movimiento.
CREATE TABLE IF NOT EXISTS payment_adjustments (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    payment_id integer NOT NULL REFERENCES payments(id),
    action text NOT NULL CHECK (action IN ('CORRECCION','ANULACION')),
    amount numeric(12,2) NOT NULL CHECK (amount > 0),
    actor_id integer NOT NULL REFERENCES app_users(id),
    session_id uuid NOT NULL REFERENCES auth_sessions(id),
    changed_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS payment_adjustments_history ON payment_adjustments(payment_id,id DESC);
CREATE UNIQUE INDEX IF NOT EXISTS payment_single_void ON payment_adjustments(payment_id) WHERE action='ANULACION';
