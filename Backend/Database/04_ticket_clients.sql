-- Un trámite completado pertenece al cliente del contrato, incluso en cambios y cancelaciones.
CREATE TABLE IF NOT EXISTS ticket_clients (
    turn_id integer PRIMARY KEY REFERENCES ops_tickets(id),
    client_id integer NOT NULL REFERENCES clients(id)
);
CREATE INDEX IF NOT EXISTS ticket_clients_client_idx ON ticket_clients(client_id,turn_id);

INSERT INTO ticket_clients(turn_id,client_id)
SELECT turn_id,client_id FROM contracts
UNION ALL
SELECT p.turn_id,c.client_id FROM payments p JOIN contracts c ON c.id=p.contract_id
ON CONFLICT (turn_id) DO NOTHING;
