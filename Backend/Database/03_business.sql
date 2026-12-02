-- La cuenta conserva el documento y correo cifrados y el estado; el perfil enlaza a ella.
CREATE TABLE IF NOT EXISTS clients (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id integer NOT NULL UNIQUE REFERENCES app_users(id),
    first_name text NOT NULL,
    last_name text NOT NULL,
    phone text NOT NULL CHECK (phone ~ '^09[0-9]{8,}$'),
    address text NOT NULL CHECK (char_length(address) BETWEEN 20 AND 100),
    address_reference text NOT NULL CHECK (char_length(address_reference) BETWEEN 20 AND 100)
);

CREATE TABLE IF NOT EXISTS services (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE,
    description text NOT NULL,
    equipment text NOT NULL,
    speed_mbps integer NOT NULL CHECK (speed_mbps > 0),
    price numeric(12,2) NOT NULL CHECK (price > 0),
    active boolean NOT NULL DEFAULT true
);

CREATE TABLE IF NOT EXISTS payment_methods (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE,
    active boolean NOT NULL DEFAULT true
);

CREATE TABLE IF NOT EXISTS contracts (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    client_id integer NOT NULL REFERENCES clients(id),
    service_id integer NOT NULL REFERENCES services(id),
    payment_method_id integer NOT NULL REFERENCES payment_methods(id),
    start_date date NOT NULL,
    end_date date NOT NULL CHECK (end_date >= start_date),
    status varchar(3) NOT NULL CHECK (status IN ('VIG','SUS','REN','CAN')),
    previous_contract_id integer UNIQUE REFERENCES contracts(id),
    turn_id integer NOT NULL UNIQUE REFERENCES ops_tickets(id)
);
CREATE INDEX IF NOT EXISTS contracts_client_idx ON contracts(client_id,id);

CREATE TABLE IF NOT EXISTS payments (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    contract_id integer NOT NULL REFERENCES contracts(id),
    amount numeric(12,2) NOT NULL CHECK (amount > 0),
    paid_at timestamptz NOT NULL DEFAULT now(),
    turn_id integer NOT NULL UNIQUE REFERENCES ops_tickets(id)
);
CREATE INDEX IF NOT EXISTS payments_contract_idx ON payments(contract_id,id);

INSERT INTO services(name,description,equipment,speed_mbps,price)
VALUES ('Fibra 100','Internet residencial de 100 Mbps','ONT Wi-Fi',100,19.90),
       ('Fibra 300','Internet residencial de 300 Mbps','ONT Wi-Fi doble banda',300,29.90),
       ('Fibra 600','Internet residencial de 600 Mbps','ONT Wi-Fi 6',600,39.90)
ON CONFLICT (name) DO NOTHING;

INSERT INTO payment_methods(name) VALUES ('Efectivo'),('Transferencia'),('Tarjeta')
ON CONFLICT (name) DO NOTHING;
