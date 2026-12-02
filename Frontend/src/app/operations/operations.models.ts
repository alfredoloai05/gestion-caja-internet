export interface Box {
  id: number;
  name: string;
  active: boolean;
  cashierIds: number[];
  operatorId: number | null;
  ownedBySession: boolean;
}

export interface Cashier {
  id: number;
  username: string;
  status: string;
  role: string;
}

export const attentionTypes = {
  AC: 'Contratación de internet',
  PS: 'Pago de servicio',
  CS: 'Cambio de servicio',
  FP: 'Cambio de forma de pago',
  CC: 'Cancelación de contrato',
} as const;
export type AttentionType = keyof typeof attentionTypes;

export interface Ticket {
  id: number;
  code: string;
  type: AttentionType;
  boxId: number;
  managerId: number;
  cashierId: number;
  status: 'PENDIENTE' | 'EN_ATENCION' | 'ATENDIDO' | 'CANCELADO';
  createdAt: string;
  attendedAt: string | null;
}

export const ticketStates: Record<Ticket['status'], string> = {
  PENDIENTE: 'Pendiente',
  EN_ATENCION: 'En atención',
  ATENDIDO: 'Atendido',
  CANCELADO: 'Cancelado',
};

export interface Client {
  id: number;
  firstName: string;
  lastName: string;
  identification: string;
  email: string;
  phone: string;
  address: string;
  addressReference: string;
  active: boolean;
}

export interface InternetService {
  id: number;
  name: string;
  description: string;
  speedMbps: number;
  equipment: string;
  price: number;
  active: boolean;
}

export interface PaymentMethod {
  id: number;
  name: string;
  active: boolean;
}

export interface Contract {
  id: number;
  clientId: number;
  serviceId: number;
  paymentMethodId: number;
  startDate: string;
  endDate: string;
  status: 'VIG' | 'REN' | 'SUS' | 'CAN';
  previousContractId: number | null;
}

const businessDateFormat = new Intl.DateTimeFormat('sv-SE', {
  timeZone: 'America/Guayaquil', year: 'numeric', month: '2-digit', day: '2-digit',
});

export function businessToday(): string { return businessDateFormat.format(new Date()); }

export function activeContract(contract: Contract): boolean {
  return (contract.status === 'VIG' || contract.status === 'REN') && contract.endDate.slice(0, 10) >= businessToday();
}
